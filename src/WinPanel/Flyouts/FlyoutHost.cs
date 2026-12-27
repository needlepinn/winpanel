using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using WinPanel.Appearance;
using WinPanel.Docking;
using WinPanel.Services;

namespace WinPanel.Flyouts;

public enum FlyoutAlignment { Left, Center, Right }

/// <summary>A flyout that doesn't always close when another window gets the focus.</summary>
public interface IStaysOpen
{
    bool StaysOpenFor(IntPtr window);
}

/// <summary>A flyout that has something to undo before Esc closes it.</summary>
public interface IHandlesEscape
{
    /// <summary>Returns false when there is nothing left to undo.</summary>
    bool OnEscape();
}

/// <summary>
/// Shows one flyout at a time under the bar. Each flyout is a real window that takes focus,
/// because a WPF Popup owned by a window that never activates misses clicks elsewhere.
/// </summary>
public sealed class FlyoutHost(Window bar, PanelSettings settings)
{
    private const double ShadowMargin = 16, Gap = 6, EdgeGap = 6;

    private double Radius => Math.Clamp(settings.PopupRoundness, 0, 40);

    private Window? _open;
    private Window? _closing;
    private FrameworkElement? _anchor;

    public void Toggle(FrameworkElement anchor, FlyoutAlignment alignment, Func<FrameworkElement> create)
    {
        if (IsOpenFor(anchor))
        {
            Close();
            return;
        }

        double left = anchor.TranslatePoint(default, bar).X;
        Show(create(), anchor, width => alignment switch
        {
            FlyoutAlignment.Left => left,
            FlyoutAlignment.Center => left + (anchor.ActualWidth - width) / 2,
            _ => left + anchor.ActualWidth - width,
        });
    }

    /// <summary>Opens or closes a flyout in the middle of the display.</summary>
    /// <param name="owner">Tells it from the flyouts of other buttons.</param>
    /// <param name="top">How far it is below the top of the display.</param>
    public void ToggleInMiddle(FrameworkElement owner, double top, Func<FrameworkElement> create)
    {
        if (IsOpenFor(owner)) Close();
        else Show(create(), owner, width => (bar.ActualWidth - width) / 2, top: top);
    }

    public bool IsOpenFor(FrameworkElement owner) => _open is not null && _anchor == owner;

    public void ShowAt(double x, Func<FrameworkElement> create)
    {
        Show(create(), null, _ => x);
    }

    /// <summary>Closes the flyout for a click on an empty part of the bar. Buttons decide for themselves.</summary>
    public void CloseUnlessOnButton(DependencyObject? clicked)
    {
        for (var node = clicked; node is not null; node = VisualTreeHelper.GetParent(node))
            if (node is ButtonBase) return;
        Close();
    }

    public void Close()
    {
        var window = _open;
        _open = null;
        _anchor = null;
        PlayClose(window);
        if (window is not null) Closed?.Invoke();
    }

    private void PlayClose(Window? window)
    {
        if (window is null) return;
        _closing = window;
        window.Closed += (_, _) => { if (_closing == window) _closing = null; };
        FlyoutAnimation.PlayClose(window, (FrameworkElement)window.Content);
    }

    /// <summary>Opens a flyout above something, such as an icon in the dock.</summary>
    /// <param name="x">Where its middle goes, if there is room.</param>
    /// <param name="bottom">Where it ends.</param>
    public void ShowAbove(double x, double bottom, Func<FrameworkElement> create) =>
        Show(create(), null, width => x - width / 2, bottom);

    public bool IsOpen => _open is not null;

    /// <summary>Raised after a flyout closed and no other one took its place.</summary>
    public event Action? Closed;

    private void Show(FrameworkElement content, FrameworkElement? anchor, Func<double, double> cardLeft, double? bottom = null, double? top = null)
    {
        var style = settings.Style.OrOpaque();
        bool usesGlass = style.UsesGlass(settings);
        // Windows draws the rounded corners and the shadow of its own materials.
        bool isMaterial = style.IsWindowsMaterial() && !usesGlass;
        double margin = isMaterial ? 0 : ShadowMargin;
        double size = Math.Clamp(settings.PopupSize, 50, 200) / 100;
        content.LayoutTransform = new ScaleTransform(size, size);
        var card = CreateCard(style, content, margin);
        var window = new Window
        {
            Title = "WinPanel menu",
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = !isMaterial,
            Background = Brushes.Transparent,
            ShowInTaskbar = false,
            Topmost = true,
            SizeToContent = SizeToContent.WidthAndHeight,
            UseLayoutRounding = true,
            Foreground = (Brush)bar.FindResource("TextBrush"),
            FontFamily = (FontFamily)bar.FindResource("TextFont"),
            FontSize = 13,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Owner = bar, // keeps it out of Alt+Tab
            Content = card,
        };

        card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        if (top is not null && !isMaterial)
        {
            // Sizing the window again on every frame while the list grows makes typed letters wait.
            // The part below the card lets clicks through.
            window.SizeToContent = SizeToContent.Manual;
            window.Width = card.DesiredSize.Width;
            window.Height = Tallest + 2 * margin;
            card.VerticalAlignment = VerticalAlignment.Top;
        }
        double cardWidth = card.DesiredSize.Width - 2 * margin;
        double maxLeft = bar.ActualWidth - cardWidth - EdgeGap;
        double left = Math.Max(EdgeGap, Math.Min(cardLeft(cardWidth), maxLeft));
        double cardHeight = card.DesiredSize.Height - 2 * margin;
        double cardTop = bottom is { } end ? end - cardHeight : top ?? bar.ActualHeight + Gap;

        // Window.Left and Top are scaled by whichever monitor Windows first puts the window on,
        // so with mixed scaling the flyout would land in the wrong place. Use pixels instead.
        WindowMaterial? material = null;
        window.SourceInitialized += (_, _) =>
        {
            if (isMaterial)
            {
                material = new WindowMaterial(window);
                material.Set(style, settings.PopupRoundness);
            }
            MoveUnderBar(window, left - margin, cardTop - margin);
        };
        if (usesGlass) AddGlass(window, card, style, left, cardTop, cardWidth, bottom is null ? null : cardHeight);
        if (!isMaterial) FlyoutAnimation.PlayOpen(window, card, upward: bottom is not null);

        // Check a moment later: swapping flyouts moves focus around before it settles on the new one.
        window.Deactivated += (_, _) => window.Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (_open != window || window.IsActive) return;
            if (content is IStaysOpen || FullscreenWatcher.IsSnippingTool(GetForegroundWindow())) CloseLater(window, content as IStaysOpen);
            else Close();
        });
        window.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && content is IHandlesEscape flyout && flyout.OnEscape()) e.Handled = true;
            else if (e.Key == Key.Escape) Close();
            // Nothing has the focus at first, so the arrow keys need a place to start.
            else if (e.Key is Key.Down or Key.Up && Keyboard.FocusedElement == window)
                e.Handled = content.MoveFocus(new TraversalRequest(
                    e.Key == Key.Down ? FocusNavigationDirection.First : FocusNavigationDirection.Last));
        };

        var previous = _open;
        _open = window;
        _anchor = anchor;
        window.Show();
        material?.KeepMaterialAlive();
        PlayClose(previous); // Windows may pass focus to the bar here, so activate last
        window.Activate();
        if (GetForegroundWindow() == new WindowInteropHelper(window).Handle) return;
        // After a shortcut, releasing its keys can make another app the one with the latest input. Only that one may take the focus.
        WindowsKeys.PressNothing();
        window.Activate();
    }

    // No event tells when the focus moves on between the windows of other apps.
    private void CloseLater(Window window, IStaysOpen? flyout)
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) => Check();
        timer.Start();
        Check();

        void Check()
        {
            IntPtr focused = GetForegroundWindow();
            bool isDone = _open != window || window.IsActive;
            if (!isDone && (focused == IntPtr.Zero || FullscreenWatcher.IsSnippingTool(focused) || flyout?.StaysOpenFor(focused) == true)) return;
            timer.Stop();
            if (!isDone) Close();
        }
    }

    private Border CreateCard(PanelStyle style, FrameworkElement content, double margin)
    {
        var card = new Border { Margin = new Thickness(margin), Child = content };
        if (style.UsesGlass(settings))
        {
            content.Margin = new Thickness(9);
            card.Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = 0.35 };
        }
        else if (style.IsWindowsMaterial())
        {
            card.Padding = new Thickness(9);
            card.Background = style.BarBrush(settings);
        }
        else
        {
            card.Padding = new Thickness(8);
            card.CornerRadius = new CornerRadius(Radius);
            card.BorderThickness = new Thickness(1);
            card.Background = (Brush)bar.FindResource("CardBrush");
            card.BorderBrush = (Brush)bar.FindResource("CardBorderBrush");
            card.Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = 0.45 };
        }
        return card;
    }

    /// <summary>Room for flyouts that grow, such as lists.</summary>
    private double Tallest => 640 * Math.Max(settings.PopupSize / 100, 1);

    /// <summary>Puts glass behind the content, over a picture of what is on the screen there now.</summary>
    /// <param name="height">Null if the flyout can grow.</param>
    private void AddGlass(Window window, Border card, PanelStyle style, double left, double top, double width, double? height)
    {
        double tallest = height ?? Tallest;
        if (_open is not null) ScreenPicture.Hide(_open);
        if (_closing is not null) ScreenPicture.Hide(_closing);

        double scale = VisualTreeHelper.GetDpi(bar).DpiScaleX;
        Point corner = bar.PointToScreen(new Point(left, top));
        int x = (int)Math.Round(corner.X), y = (int)Math.Round(corner.Y);
        var (area, monitor) = OnDisplay(new Int32Rect(x, y, (int)Math.Ceiling(width * scale), (int)Math.Ceiling(tallest * scale)));
        var place = new Rect((area.X - x) / scale, (area.Y - y) / scale, area.Width / scale, area.Height / scale);
        var glass = new GlassSheet(Radius);
        glass.Show(ScreenPicture.Take(area), place);
        var (look, blur) = style.GlassLook(settings, settings.Glass.PopupBlur);
        glass.Adjust(look, blur);
        if (settings.RealTimeBlur && monitor is not null) FollowScreen();

        var content = card.Child;
        card.Child = null;
        card.Child = new Grid { Children = { glass, content } };

        void FollowScreen()
        {
            var live = new LiveGlass(window, monitor);
            live.Ready += picture => glass.Show(picture, place);
            // The opening animation comes first, and starts from the picture above.
            var start = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Motion.IsOn ? 230 : 1) };
            start.Tick += (_, _) =>
            {
                start.Stop();
                live.Follow(area);
            };
            window.ContentRendered += (_, _) => start.Start();
            window.Closed += (_, _) =>
            {
                start.Stop();
                live.Follow(null);
            };
        }
    }

    // A flyout that can grow may have room for more than the display does.
    private (Int32Rect Area, string? Monitor) OnDisplay(Int32Rect area)
    {
        IntPtr handle = Monitors.Of(new WindowInteropHelper(bar).Handle);
        if (Monitors.List().FirstOrDefault(monitor => monitor.Handle == handle) is not { } found) return (area, null);
        int left = Math.Max(area.X, found.Area.Left), top = Math.Max(area.Y, found.Area.Top);
        int width = Math.Min(area.X + area.Width, found.Area.Right) - left, height = Math.Min(area.Y + area.Height, found.Area.Bottom) - top;
        return width > 0 && height > 0 ? (new Int32Rect(left, top, width, height), found.Name) : (area, null);
    }

    private void MoveUnderBar(Window window, double left, double top)
    {
        Point target = bar.PointToScreen(new Point(left, top));
        const uint noSize = 0x1, noZOrder = 0x4, noActivate = 0x10;
        SetWindowPos(new WindowInteropHelper(window).Handle, IntPtr.Zero,
            (int)Math.Round(target.X), (int)Math.Round(target.Y), 0, 0, noSize | noZOrder | noActivate);
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
