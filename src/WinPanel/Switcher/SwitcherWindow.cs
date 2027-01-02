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

/// <summary>The row of icons in the middle of a display. It never takes the focus, so the app in front notices nothing.</summary>
internal sealed class SwitcherWindow : Window
{
    private const double ShadowMargin = 24, RoomBeside = 40, NameSize = 13;

    private readonly PanelSettings _settings;
    private readonly MonitorDetails _monitor;
    private readonly SwitcherLayout _layout;
    private readonly double _scale;
    private readonly List<SwitcherItem> _items;
    private readonly Canvas _names = new();
    private readonly TextBlock _name = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly LiveGlass _live;
    private GlassSheet? _glass;
    private SwitcherClicks? _clicks;
    private Point? _pointer;

    /// <summary>Raised when the pointer moves to an icon.</summary>
    public event Action<int>? Pointed;

    /// <summary>Raised when someone clicks an icon.</summary>
    public event Action<int>? Clicked;

    public SwitcherWindow(IReadOnlyList<SwitcherEntry> entries, PanelSettings settings, MonitorDetails monitor)
    {
        (_settings, _monitor) = (settings, monitor);
        _scale = GetDpiForMonitor(monitor.Handle, 0, out _, out uint dpi) == 0 ? dpi / 96.0 : 1;
        _name.FontSize = NameSize * Math.Clamp(settings.PopupSize, 50, 200) / 100;
        double room = (monitor.Area.Right - monitor.Area.Left) / _scale - 2 * RoomBeside;
        _layout = SwitcherLayout.Fit(entries.Count, Math.Clamp(settings.SwitcherIconSize, 32, 160), room, _name.FontSize * 1.4);
        _items = [.. entries.Select(entry => new SwitcherItem(entry, _layout))];

        Title = "WinPanel app switcher";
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
        AutomationProperties.SetName(this, "App switcher");
        _live = new LiveGlass(this, monitor.Name);
        Content = CreateCard();
    }

    private static double Radius(PanelSettings settings) => Math.Clamp(settings.PopupRoundness, 0, 40);

    private Border CreateCard()
    {
        var icons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(_layout.Side, _layout.Edge, _layout.Side, 0), VerticalAlignment = VerticalAlignment.Top };
        for (int i = 0; i < _items.Count; i++)
        {
            int index = i;
            icons.Children.Add(_items[i]);
            _items[i].MouseMove += (_, e) => OnPointerMove(index, e);
        }
        _names.Children.Add(_name);
        _names.Height = _layout.Edge;
        _names.VerticalAlignment = VerticalAlignment.Bottom;
        var content = new Grid { Children = { icons, _names } };
        var card = new Border { Width = _layout.Width, Height = _layout.Height, Margin = new Thickness(ShadowMargin), Child = content };
        card.Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 4, Opacity = 0.35 };

        var style = _settings.Style.OrOpaque();
        if (style == PanelStyle.Opaque)
        {
            card.CornerRadius = new CornerRadius(Radius(_settings));
            card.SetResourceReference(Border.BackgroundProperty, "CardBrush");
            return card;
        }
        // As in the dock, acrylic and mica use the picture that liquid glass uses, without its edges.
        _glass = new GlassSheet(Radius(_settings));
        var (look, blur) = style.GlassLook(_settings, _settings.Glass.PopupBlur);
        _glass.Adjust(look, blur);
        content.Children.Insert(0, _glass);
        return card;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr window = new WindowInteropHelper(this).Handle;
        long style = GetWindowLongPtr(window, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtr(window, GWL_EXSTYLE, new IntPtr(style | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE));

        var card = FindCard();
        int margin = (int)Math.Round(ShadowMargin * _scale);
        // WPF changes the size when the window moves to a display with another scaling, so set it again once it is there.
        for (int i = 0; i < 2; i++)
            SetWindowPos(window, HWND_TOPMOST, card.X - margin, card.Y - margin, card.Width + 2 * margin, card.Height + 2 * margin, SWP_NOACTIVATE);

        if (IsHitTestVisible) _clicks = new SwitcherClicks(card, (pressed, released) => Dispatcher.BeginInvoke(() => OnClicked(pressed, released)));
        if (_glass is null) return;
        var place = new Rect(0, 0, card.Width / _scale, card.Height / _scale);
        _glass.Show(ScreenPicture.Take(card), place);
        if (!_settings.RealTimeBlur) return;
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

    // Someone who moves off an icon before letting go changed their mind, as with any button.
    private void OnClicked(Point pressed, Point released)
    {
        int index = FindIcon(released);
        if (_clicks is not null && index >= 0 && index == FindIcon(pressed)) Clicked?.Invoke(index);
    }

    /// <summary>Which icon is at a place in pixels of the desktop, or -1.</summary>
    private int FindIcon(Point place)
    {
        var card = FindCard();
        double x = (place.X - card.X) / _scale - _layout.Side, y = (place.Y - card.Y) / _scale - _layout.Edge;
        int index = (int)Math.Floor(x / _layout.Tile);
        return y >= 0 && y < _layout.Tile && index >= 0 && index < _items.Count ? index : -1;
    }

    /// <summary>Where the card goes, in pixels of the desktop.</summary>
    private Int32Rect FindCard()
    {
        var area = _monitor.Area;
        int width = (int)Math.Round(_layout.Width * _scale), height = (int)Math.Round(_layout.Height * _scale);
        return new Int32Rect((area.Left + area.Right - width) / 2, (area.Top + area.Bottom - height) / 2, width, height);
    }

    public void Choose(int index)
    {
        for (int i = 0; i < _items.Count; i++) _items[i].IsChosen = i == index;
        var entry = _items[index].Entry;
        const double space = 12;
        _name.Text = entry.Name;
        _name.MaxWidth = _layout.Width - 2 * space;
        _name.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = _name.DesiredSize;
        double middle = _layout.Side + (index + 0.5) * _layout.Tile;
        Canvas.SetLeft(_name, Math.Clamp(middle - size.Width / 2, space, Math.Max(_layout.Width - space - size.Width, space)));
        Canvas.SetTop(_name, (_layout.Edge - size.Height) / 2);

        // The focus stays where it is, so screen readers have to be told.
        string badge = entry.Badge switch { 0 => "", 1 => ", 1 new notification", _ => $", {entry.Badge} new notifications" };
        UIElementAutomationPeer.CreatePeerForElement(this)?.RaiseNotificationEvent(AutomationNotificationKind.Other,
            AutomationNotificationProcessing.ImportantMostRecent, entry.Name + badge, "WinPanel app switcher");
    }

    public void ShowIcons()
    {
        foreach (var item in _items) item.ShowIcon();
    }

    // The switcher can open below a pointer that lies still, which chooses nothing.
    private void OnPointerMove(int index, MouseEventArgs e)
    {
        var at = e.GetPosition(this);
        if (_pointer is { } before && before != at) Pointed?.Invoke(index);
        _pointer = at;
    }
}
