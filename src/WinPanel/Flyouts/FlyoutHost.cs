using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace WinPanel.Flyouts;

public enum FlyoutAlignment { Left, Center, Right }

/// <summary>
/// Shows one flyout at a time under the bar. Each flyout is a real window that takes focus,
/// because a WPF Popup owned by a window that never activates misses clicks elsewhere.
/// </summary>
public sealed class FlyoutHost(Window bar)
{
    private const double ShadowMargin = 16, Gap = 6, EdgeGap = 6;

    private Window? _open;
    private FrameworkElement? _anchor;

    public void Toggle(FrameworkElement anchor, FlyoutAlignment alignment, Func<FrameworkElement> create)
    {
        bool wasOpenHere = _open is not null && _anchor == anchor;
        if (wasOpenHere)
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
        window?.Close();
    }

    private void Show(FrameworkElement content, FrameworkElement? anchor, Func<double, double> cardLeft)
    {
        var card = new Border
        {
            Margin = new Thickness(ShadowMargin),
            Padding = new Thickness(8),
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            Background = (Brush)bar.FindResource("CardBrush"),
            BorderBrush = (Brush)bar.FindResource("CardBorderBrush"),
            Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = 0.45 },
            Child = content,
        };
        var window = new Window
        {
            Title = "WinPanel menu",
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true,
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
        double cardWidth = card.DesiredSize.Width - 2 * ShadowMargin;
        double maxLeft = bar.ActualWidth - cardWidth - EdgeGap;
        double left = Math.Max(EdgeGap, Math.Min(cardLeft(cardWidth), maxLeft));
        double top = bar.ActualHeight + Gap - ShadowMargin;

        // Window.Left and Top are scaled by whichever monitor Windows first puts the window on,
        // so with mixed scaling the flyout would land in the wrong place. Use pixels instead.
        window.SourceInitialized += (_, _) => MoveUnderBar(window, left - ShadowMargin, top);

        // Check a moment later: swapping flyouts moves focus around before it settles on the new one.
        window.Deactivated += (_, _) => window.Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (_open == window && !window.IsActive) Close();
        });
        window.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };

        var previous = _open;
        _open = window;
        _anchor = anchor;
        window.Show();
        previous?.Close(); // Windows may pass focus to the bar here, so activate last
        window.Activate();
    }

    private void MoveUnderBar(Window window, double left, double top)
    {
        Point target = bar.PointToScreen(new Point(left, top));
        const uint noSize = 0x1, noZOrder = 0x4, noActivate = 0x10;
        SetWindowPos(new WindowInteropHelper(window).Handle, IntPtr.Zero,
            (int)Math.Round(target.X), (int)Math.Round(target.Y), 0, 0, noSize | noZOrder | noActivate);
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
