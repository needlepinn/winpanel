using System.Collections.Specialized;
using System.ComponentModel;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Microsoft.Win32;
using WinPanel.AppDock;
using WinPanel.Appearance;
using WinPanel.Docking;
using WinPanel.Extensions;
using WinPanel.Flyouts;
using WinPanel.Media;
using WinPanel.Notifications;
using WinPanel.Search;
using WinPanel.Services;

namespace WinPanel;

public partial class PanelWindow : Window
{
    private readonly PanelServices _services;
    private readonly SettingsStore _settings;
    private readonly VirtualDesktopService _desktops;
    private readonly string _monitor;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly FlyoutHost _flyouts;
    private readonly NotificationCenter _notifications;
    private readonly MediaService _media;
    private EdgeBar? _appBar;
    private readonly DispatcherTimer _glassTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private WindowMaterial? _material;
    private BarShadow? _shadow;
    private readonly LiveGlass _live;
    private PanelStyle? _shownStyle;
    private (Brush, Brush, Brush)? _shownColors;
    private GlassSheet? _glass;
    private IReadOnlyList<VirtualDesktop> _shownDesktops = [];
    private double _dotSize;
    private NetworkStatus? _network;
    private DateTime _networkReadAt;
    private IntPtr _beforeSearch;

    /// <param name="monitor">Name of the monitor to dock to.</param>
    public PanelWindow(PanelServices services, string monitor)
    {
        _services = services;
        _settings = services.Settings;
        _desktops = services.Desktops;
        _notifications = services.Notifications;
        _media = services.Media;
        _monitor = monitor;
        InitializeComponent();
        _flyouts = new FlyoutHost(this, _settings.Current);

        UpdateLogo();
        UpdateSizes();
        UpdateDesktops();
        UpdateStatus();
        UpdateSearch();

        _notifications.Changed += UpdateNotifications;
        UpdateNotifications();
        _media.Changed += UpdateMedia;
        UpdateMedia();
        _services.Tray.Icons.CollectionChanged += OnTrayChanged;
        UpdateTray();
        Extensions.ItemsSource = _services.Extensions.Running;

        _settings.Changed += OnSettingsChanged;
        _settings.Adjusted += OnSettingsAdjusted;
        SystemParameters.StaticPropertyChanged += OnSystemChanged;
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
        SizeChanged += (_, _) =>
        {
            UpdateLive();
            RefreshGlassSoon();
        };
        LocationChanged += (_, _) => UpdateLive(); // the displays changed places
        _glassTimer.Tick += (_, _) => RefreshGlass();
        _live = new LiveGlass(this, _monitor);
        _live.Ready += ShowGlass;
        _live.Failed += RefreshGlass;
        _desktops.Changed += OnDesktopsChanged;
        _services.BarPressed += OnBarPressed;
        NetworkChange.NetworkAddressChanged += OnNetworkChanged;
        _timer.Tick += (_, _) => UpdateStatus();
        _timer.Start();

        // The bar never takes focus, so a click on it must close an open flyout itself.
        PreviewMouseLeftButtonDown += (_, e) =>
        {
            _flyouts.CloseUnlessOnButton(e.OriginalSource as DependencyObject);
            _services.PressBar(this);
            RefreshGlassSoon();
        };
        MouseRightButtonUp += OnRightClick;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _appBar = new EdgeBar(this, _monitor, _services.Fullscreen, BarHeight);
        _material = new WindowMaterial(this);
        _shadow = new BarShadow(this);
        UpdateStyle();
        ContentRendered += (_, _) =>
        {
            _material.KeepMaterialAlive();
            UpdateShadow();
        };
        _services.Fullscreen.Changed += UpdateShadow;
        _appBar.FullscreenChanged += _ =>
        {
            // Opening search over a fullscreen app ends its turn, which is no reason to close search again.
            if (!IsSearching) _flyouts.Close();
            RefreshGlassSoon();
            UpdateLive();
            UpdateShadow();
        };
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        _glassTimer.Stop();
        _live.Follow(null);
        SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
        SystemParameters.StaticPropertyChanged -= OnSystemChanged;
        NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
        _settings.Changed -= OnSettingsChanged;
        _settings.Adjusted -= OnSettingsAdjusted;
        _desktops.Changed -= OnDesktopsChanged;
        _services.BarPressed -= OnBarPressed;
        _notifications.Changed -= UpdateNotifications;
        _media.Changed -= UpdateMedia;
        _services.Tray.Icons.CollectionChanged -= OnTrayChanged;
        Extensions.ItemsSource = null;
        _flyouts.Close();
        _services.Fullscreen.Changed -= UpdateShadow;
        _shadow?.Close();
        _appBar?.Dispose();
        base.OnClosed(e);
    }

    private double BarHeight => PanelResources.BarHeight(_settings.Current);

    private void OnBarPressed(Window bar)
    {
        if (bar != this) _flyouts.Close();
    }

    private void OnDesktopsChanged() => Dispatcher.BeginInvoke(() =>
    {
        UpdateDesktops();
        RefreshGlassSoon(); // each desktop can have its own wallpaper
    });

    private void OnSettingsChanged()
    {
        UpdateLogo();
        if (_appBar is not null) _appBar.Height = BarHeight;
        OnSettingsAdjusted();
    }

    private void OnSettingsAdjusted()
    {
        UpdateSizes();
        UpdateStatus();
        UpdateNotifications();
        UpdateSearch();
        UpdateStyle();
    }

    private void UpdateSizes()
    {
        var current = _settings.Current;
        double largest = PanelResources.LargestItem(current);
        Logo.Height = Math.Clamp(current.LogoSize, 4, largest);
        Logo.MaxWidth = Logo.Height * 3;

        double iconSize = Math.Clamp(current.IconSize, 4, largest);
        double spacing = Math.Clamp(current.IconSpacing, 0, 100);
        TrayIcon.FontSize = iconSize * 0.8; // the arrow looks larger than the others
        SearchIcon.FontSize = MediaIcon.FontSize = NotificationIcon.FontSize = NetworkIcon.FontSize = VolumeIcon.FontSize = iconSize;
        BatteryIcon.Size = iconSize * 0.9 - 2; // as tall as the other icons look
        VolumeIcon.Margin = BatteryIcon.Margin = new Thickness(spacing, 0, 0, 0);

        double dotSize = Math.Clamp(current.DesktopDotSize, 2, largest);
        if (dotSize == _dotSize) return;
        _dotSize = dotSize;
        _shownDesktops = [];
        UpdateDesktops();
    }

    private void UpdateLogo() => Logo.Source = LogoImage.Load(_settings.Current.LogoPath);

    private void UpdateStyle()
    {
        var style = _settings.Current.Style.OrOpaque();
        bool usesGlass = style.UsesGlass(_settings.Current);
        var (look, blur) = style.GlassLook(_settings.Current, _settings.Current.Glass.BarBlur);
        Root.Background = usesGlass ? Brushes.Transparent : style.BarBrush(_settings.Current);
        _glass?.Adjust(look, blur);
        UpdateLive();
        UpdateShadow();
        var colors = ((Brush)FindResource("BarBrush"), (Brush)FindResource("TextBrush"), (Brush)FindResource("MutedTextBrush"));
        if ((style == _shownStyle && usesGlass == (_glass is not null) && colors == _shownColors) || _material is null) return;

        _shownStyle = style;
        _shownColors = colors;
        UpdateLogo();
        _shownDesktops = [];
        UpdateDesktops();
        _material.Set(usesGlass ? PanelStyle.LiquidGlass : style, radius: 0, hasShadow: false);
        _live.Follow(null);
        Root.Children.Remove(_glass);
        _glass = null;
        // Glass can be very clear, so a shadow keeps the text readable.
        foreach (UIElement part in Root.Children)
        {
            part.Effect = style != PanelStyle.LiquidGlass ? null
                : new DropShadowEffect { BlurRadius = 6, ShadowDepth = 0, Opacity = 0.7, Color = PanelStyles.Tint(100) };
        }
        if (!usesGlass) return;

        // Only the bottom edge of the glass shows. The others are past the edges of the screen.
        const double past = GlassSheet.MaxEdgeWidth;
        _glass = new GlassSheet(radius: 0) { Margin = new Thickness(-past, -past, -past, 0) };
        _glass.Adjust(look, blur);
        Root.Children.Insert(0, _glass);
        RefreshGlass();
        RefreshGlassSoon(); // windows may still be moving out from under the bar
        UpdateLive();
    }

    private void UpdateLive()
    {
        bool isWanted = _glass is not null && _settings.Current.RealTimeBlur && ActualWidth > 0 && _appBar is { IsBehindFullscreen: false };
        _live.Follow(isWanted ? FindGlassArea() : null);
    }

    private Int32Rect FindGlassArea()
    {
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        Point corner = PointToScreen(default);
        return new Int32Rect((int)corner.X, (int)corner.Y, (int)Math.Round(ActualWidth * scale), (int)Math.Round(ActualHeight * scale));
    }

    private void ShowGlass(ImageSource picture) =>
        _glass?.Show(picture, new Rect(GlassSheet.MaxEdgeWidth, GlassSheet.MaxEdgeWidth, ActualWidth, ActualHeight));

    // Next to a maximized window it would only darken that window.
    private void UpdateShadow()
    {
        if (_shadow is null || !IsVisible) return;
        var current = _settings.Current;
        double strength = current.Style.OrOpaque() switch
        {
            PanelStyle.Acrylic => current.AcrylicShadow,
            PanelStyle.Mica => current.MicaShadow,
            PanelStyle.LiquidGlass => current.Glass.Shadow,
            _ => current.OpaqueShadow,
        };
        bool isWanted = strength > 0 && _appBar is { IsBehindFullscreen: false }
            && !FullscreenWatcher.HasMaximized(Monitors.Of(new WindowInteropHelper(this).Handle));
        _shadow.Update(isWanted ? strength : 0, current.BarShadowSize);
    }

    /// <summary>Waits a moment, because wallpapers fade in and windows take time to move.</summary>
    private void RefreshGlassSoon()
    {
        _glassTimer.Stop();
        if (_glass is not null) _glassTimer.Start();
    }

    private void RefreshGlass()
    {
        _glassTimer.Stop();
        if (_glass is null || _live.IsOn || ActualWidth == 0 || _appBar is { IsBehindFullscreen: true }) return;

        ScreenPicture.Hide(this);
        try { ShowGlass(ScreenPicture.Take(FindGlassArea())); }
        finally { ScreenPicture.Hide(this, false); }
    }

    private void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.Desktop) Dispatcher.BeginInvoke(RefreshGlassSoon);
    }

    private void OnSystemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.HighContrast)) UpdateStyle();
    }

    private void UpdateStatus()
    {
        var now = DateTime.Now;
        var current = _settings.Current;
        string time = now.ToString(current.ShowSeconds ? "T" : "t");
        Clock.Text = current.ShowDate ? $"{now:ddd d MMM}   {time}" : time;

        // Listing adapters is slow, so between change events it is only refreshed now and then.
        if (_network is null || now - _networkReadAt > TimeSpan.FromSeconds(15))
        {
            _network = NetworkService.Read();
            _networkReadAt = now;
        }
        var volume = VolumeService.Read();
        var battery = BatteryService.Read();

        NetworkIcon.Text = StatusIcons.Network(_network.Kind);
        VolumeIcon.Text = StatusIcons.Volume(volume);
        BatteryIcon.Visibility = battery is null ? Visibility.Collapsed : Visibility.Visible;
        BatteryIcon.Status = battery;
        BatteryIcon.ShowNumber = current.ShowBatteryPercent;

        // Screen readers would otherwise only hear what the buttons open.
        SetName(ClockButton, $"{now:dddd d MMMM}, {now:t}, calendar");
        string sound = volume is null ? "no sound output" : volume.IsMuted ? "muted" : $"volume {volume.Percent:0}%";
        string power = battery is null ? "" : $", battery {battery.Percent}%{(battery.IsPluggedIn ? ", plugged in" : "")}";
        SetName(StatusButton, $"System status: {NetworkName(_network.Kind)}, {sound}{power}");

        static void SetName(UIElement element, string name)
        {
            if (AutomationProperties.GetName(element) != name) AutomationProperties.SetName(element, name);
        }

        static string NetworkName(NetworkKind kind) => kind switch
        {
            NetworkKind.Wifi => "Wi-Fi",
            NetworkKind.Ethernet => "Ethernet",
            NetworkKind.Other => "connected",
            _ => "no network",
        };
    }

    private void OnNetworkChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        _network = null;
        UpdateStatus();
    });

    private void UpdateDesktops()
    {
        var desktops = _desktops.GetDesktops();
        if (desktops.SequenceEqual(_shownDesktops)) return;
        _shownDesktops = desktops;

        // Reuse the dots, so that they can grow, shrink and change color.
        while (Desktops.Children.Count > desktops.Count) Desktops.Children.RemoveAt(desktops.Count);
        for (int i = 0; i < desktops.Count; i++)
        {
            var desktop = desktops[i];
            if (i == Desktops.Children.Count) Desktops.Children.Add(CreateDesktopButton());
            var button = (Button)Desktops.Children[i];
            button.Tag = desktop.Id;
            button.ToolTip = desktop.Name;
            AutomationProperties.SetName(button, desktop.IsCurrent ? $"{desktop.Name}, current" : desktop.Name);

            var dot = (Border)button.Content;
            dot.Height = _dotSize;
            dot.CornerRadius = new CornerRadius(_dotSize / 2);
            Motion.To(dot, WidthProperty, desktop.IsCurrent ? _dotSize * 3.5 : _dotSize, 220);
            var color = (SolidColorBrush)FindResource(desktop.IsCurrent ? "TextBrush" : "MutedTextBrush");
            Motion.To((SolidColorBrush)dot.Background, color.Color, 220);
        }
    }

    private Button CreateDesktopButton()
    {
        var button = new Button
        {
            Style = (Style)FindResource("BarButton"),
            Padding = new Thickness(6, 0, 6, 0),
            MinWidth = 24, // small dots stay easy to click
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Content = new Border { Width = 0, Background = new SolidColorBrush(Colors.Transparent) },
        };
        button.Click += async (_, _) =>
        {
            _flyouts.Close();
            await _desktops.SwitchToAsync((Guid)button.Tag);
        };
        return button;
    }

    private async void OnDesktopsWheel(object sender, MouseWheelEventArgs e)
    {
        int current = _shownDesktops.ToList().FindIndex(d => d.IsCurrent);
        int next = current + (e.Delta < 0 ? 1 : -1);
        if (current >= 0 && next >= 0 && next < _shownDesktops.Count)
            await _desktops.SwitchToAsync(_shownDesktops[next].Id);
    }

    private void UpdateNotifications()
    {
        bool isShown = _settings.Current.ShowNotifications;
        NotificationButton.Visibility = isShown ? Visibility.Visible : Visibility.Collapsed;

        int count = _notifications.NewCount;
        NewMark.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(NotificationButton, count > 0 ? $"Notifications, {count} new" : "Notifications");
    }

    private void OnTrayChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateTray();

    private void UpdateTray() =>
        TrayButton.Visibility = _services.Tray.Icons.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

    private void OnExtensionClick(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        _flyouts.Toggle(button, FlyoutAlignment.Right, () => new ExtensionFlyout(_flyouts, (RunningExtension)button.DataContext));
    }

    private void OnTrayClick(object sender, RoutedEventArgs e) =>
        _flyouts.Toggle(TrayButton, FlyoutAlignment.Right, () => new TrayFlyout(_services.Tray));

    private void UpdateMedia()
    {
        var track = _media.Track;
        MediaButton.Visibility = track is null ? Visibility.Collapsed : Visibility.Visible;
        if (track is null) return;
        string name = string.IsNullOrWhiteSpace(track.Artist) ? track.Title : $"{track.Title}, {track.Artist}";
        MediaTitle.Text = track.Title;
        MediaButton.ToolTip = name;
        AutomationProperties.SetName(MediaButton, $"{(track.IsPlaying ? "Playing" : "Paused")}: {name}");
    }

    private void UpdateSearch()
    {
        var current = _settings.Current;
        SearchButton.Visibility = current.HasSearch && current.ShowSearchButton ? Visibility.Visible : Visibility.Collapsed;
        bool hasShortcut = current.SearchShortcut != GlobalShortcut.None && !_services.Search.IsShortcutTaken;
        SearchButton.ToolTip = hasShortcut ? $"Search ({current.SearchShortcut})" : "Search";
    }

    private void OnSearchClick(object sender, RoutedEventArgs e) => ToggleSearch();

    public bool IsSearching => _flyouts.IsOpenFor(SearchButton);

    public void ToggleSearch()
    {
        const double fromTop = 0.2; // of the display
        bool wasOpen = IsSearching;
        if (!wasOpen) _beforeSearch = AppWindows.Foreground();
        double height = Monitors.Find(_monitor) is { } monitor
            ? (monitor.Area.Bottom - monitor.Area.Top) / VisualTreeHelper.GetDpi(this).DpiScaleY : 1000;
        _flyouts.ToggleInMiddle(SearchButton, height * fromTop, () => new SearchFlyout(_services.Search, _flyouts, ToggleSearch,
            _settings.Current.SearchFiles, _settings.Current.SearchSettings || _settings.Current.SearchActions));
        if (wasOpen) ReturnFocus();
    }

    private void ReturnFocus()
    {
        if (_beforeSearch != IntPtr.Zero && !AppWindows.IsMinimized(_beforeSearch)) AppWindows.Activate(_beforeSearch);
    }

    private void OnMediaClick(object sender, RoutedEventArgs e) =>
        _flyouts.Toggle(MediaButton, FlyoutAlignment.Right, () => new MediaFlyout(_media));

    private void OnNotificationClick(object sender, RoutedEventArgs e) =>
        _flyouts.Toggle(NotificationButton, FlyoutAlignment.Right, () => new NotificationFlyout(_flyouts, _notifications));

    private void OnLogoClick(object sender, RoutedEventArgs e) =>
        _flyouts.Toggle(LogoButton, FlyoutAlignment.Left, () => new LogoMenu(_flyouts, _services.OpenSettings));

    private void OnClockClick(object sender, RoutedEventArgs e) =>
        _flyouts.Toggle(ClockButton, FlyoutAlignment.Center, () => new CalendarFlyout(_flyouts.Close));

    private void OnStatusClick(object sender, RoutedEventArgs e) =>
        _flyouts.Toggle(StatusButton, FlyoutAlignment.Right, () => new StatusFlyout(_flyouts, UpdateStatus));

    private void OnRightClick(object sender, MouseButtonEventArgs e) =>
        _flyouts.ShowAt(e.GetPosition(this).X, () => new PanelMenu(_flyouts, _services.OpenSettings, _services.Quit));
}
