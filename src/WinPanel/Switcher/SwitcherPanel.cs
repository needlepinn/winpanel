using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using WinPanel.Appearance;
using WinPanel.Docking;
using WinPanel.Services;
using static WinPanel.Docking.DockingNative;

namespace WinPanel.Switcher;

/// <summary>
/// A rounded card with things to choose from, in the style of the panel. It never takes the focus, so the app in front notices nothing.
/// </summary>
internal abstract class SwitcherPanel : Window
{
    protected const double ShadowMargin = 24;

    private readonly LiveGlass _live;
    private Border? _card;
    private GlassSheet? _glass;
    private SwitcherClicks? _clicks;
    private Point? _pointer;

    protected PanelSettings Settings { get; }

    /// <summary>The display in pixels of the desktop.</summary>
    protected RECT Area { get; }

    /// <summary>How many pixels a WPF unit is on this display.</summary>
    protected double Scale { get; }

    /// <summary>Raised with what is below the pointer when it moves, or -1.</summary>
    public event Action<int>? Pointed;

    /// <summary>Raised when someone clicks one of the things.</summary>
    public event Action<int>? Clicked;

    protected SwitcherPanel(string title, PanelSettings settings, MonitorDetails monitor)
    {
        (Settings, Area) = (settings, monitor.Area);
        Scale = GetDpiForMonitor(monitor.Handle, 0, out _, out uint dpi) == 0 ? dpi / 96.0 : 1;
        Title = title;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        UseLayoutRounding = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        SetResourceReference(ForegroundProperty, "TextBrush");
        SetResourceReference(FontFamilyProperty, "TextFont");
        AutomationProperties.SetName(this, title);
        _live = new LiveGlass(this, monitor.Name);
    }

    /// <summary>Where the card goes, in pixels of the desktop.</summary>
    public abstract Int32Rect Place { get; }

    /// <summary>Which thing is at a place on the card, in WPF units, or -1.</summary>
    protected abstract int Find(Point place);

    /// <summary>Puts a card around the content. Called once, at the end of the constructor.</summary>
    protected void ShowCard(double width, double height, UIElement content)
    {
        var layers = new Grid { Children = { content } };
        _card = new Border { Width = width, Height = height, Margin = new Thickness(ShadowMargin), Child = layers };
        _card.Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 4, Opacity = 0.35 };
        Content = _card;

        double radius = Math.Clamp(Settings.PopupRoundness, 0, 40);
        var style = Settings.Style.OrOpaque();
        if (style == PanelStyle.Opaque)
        {
            _card.CornerRadius = new CornerRadius(radius);
            _card.SetResourceReference(Border.BackgroundProperty, "CardBrush");
            return;
        }
        // As in the dock, acrylic and mica use the picture that liquid glass uses, without its edges.
        _glass = new GlassSheet(radius);
        var (look, blur) = style.GlassLook(Settings, Settings.Glass.PopupBlur);
        _glass.Adjust(look, blur);
        layers.Children.Insert(0, _glass);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr window = new WindowInteropHelper(this).Handle;
        long style = GetWindowLongPtr(window, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtr(window, GWL_EXSTYLE, new IntPtr(style | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE));

        var card = Place;
        int margin = (int)Math.Round(ShadowMargin * Scale);
        // WPF changes the size when the window moves to a display with another scaling, so set it again once it is there.
        for (int i = 0; i < 2; i++)
            SetWindowPos(window, HWND_TOPMOST, card.X - margin, card.Y - margin, card.Width + 2 * margin, card.Height + 2 * margin, SWP_NOACTIVATE);

        if (IsHitTestVisible) _clicks = new SwitcherClicks(card, (pressed, released) => Dispatcher.BeginInvoke(() => OnClicked(pressed, released)));
        if (_glass is null) return;
        var place = new Rect(0, 0, card.Width / Scale, card.Height / Scale);
        _glass.Show(ScreenPicture.Take(card), place);
        if (!Settings.RealTimeBlur) return;
        _live.Ready += picture => _glass.Show(picture, place);
        _live.Follow(card);
    }

    protected override void OnClosed(EventArgs e)
    {
        _clicks?.Dispose();
        _clicks = null;
        _live.Follow(null);
        base.OnClosed(e);
    }

    /// <summary>The focus stays where it is, so screen readers have to be told what is chosen.</summary>
    protected void Announce(string text) =>
        UIElementAutomationPeer.CreatePeerForElement(this)?.RaiseNotificationEvent(AutomationNotificationKind.Other,
            AutomationNotificationProcessing.ImportantMostRecent, text, Title);

    // Someone who moves off a thing before letting go changed their mind, as with any button.
    private void OnClicked(Point pressed, Point released)
    {
        int index = FindPixel(released);
        if (_clicks is not null && index >= 0 && index == FindPixel(pressed)) Clicked?.Invoke(index);
    }

    private int FindPixel(Point place) => Find(new Point((place.X - Place.X) / Scale, (place.Y - Place.Y) / Scale));

    // The panel can open below a pointer that lies still, which chooses nothing.
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var at = e.GetPosition(_card);
        if (_pointer is { } before && before != at) Pointed?.Invoke(Find(at));
        _pointer = at;
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        Pointed?.Invoke(-1);
    }
}
