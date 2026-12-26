using System.ComponentModel;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Microsoft.Win32;
using WinPanel.Appearance;
using WinPanel.Docking;
using WinPanel.Flyouts;
using WinPanel.Notifications;
using WinPanel.Services;

namespace WinPanel;

public partial class PanelWindow : Window
{
    private readonly SettingsStore _settings;
    private readonly VirtualDesktopService _desktops = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly FlyoutHost _flyouts;
    private readonly NotificationCenter _notifications = new();
    private TopAppBar? _appBar;
    private readonly DispatcherTimer _glassTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private WindowMaterial? _material;
    private PanelStyle? _shownStyle;
    private GlassSheet? _glass;
    private SettingsWindow? _settingsWindow;
    private IReadOnlyList<VirtualDesktop> _shownDesktops = [];
    private double _dotSize;
    private NetworkStatus? _network;
    private DateTime _networkReadAt;

    public PanelWindow(SettingsStore settings)
    {
        _settings = settings;
        InitializeComponent();
        _flyouts = new FlyoutHost(this, _settings.Current);

        UpdateLogo();
        UpdateSizes();
        UpdateDesktops();
        UpdateStatus();
        _ = DeviceStatus.ReadAsync(); // ready before the status flyout first opens

        _notifications.Changed += UpdateNotifications;
        UpdateNotifications();

        _settings.Changed += OnSettingsChanged;
        _settings.Adjusted += OnSettingsAdjusted;
        SystemParameters.StaticPropertyChanged += OnSystemChanged;
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
        SizeChanged += (_, _) => RefreshGlassSoon();
        _glassTimer.Tick += (_, _) => RefreshGlass();
        _desktops.Changed += () => Dispatcher.BeginInvoke(() =>
        {
            UpdateDesktops();
            RefreshGlassSoon(); // each desktop can have its own wallpaper
        });
        NetworkChange.NetworkAddressChanged += OnNetworkChanged;
        _timer.Tick += (_, _) => UpdateStatus();
        _timer.Start();

        // The bar never takes focus, so a click on it must close an open flyout itself.
        PreviewMouseLeftButtonDown += (_, e) =>
        {
            _flyouts.CloseUnlessOnButton(e.OriginalSource as DependencyObject);
            RefreshGlassSoon();
        };
        MouseRightButtonUp += OnRightClick;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _appBar = new TopAppBar(this, BarHeight);
        _material = new WindowMaterial(this);
        UpdateStyle();
        ContentRendered += (_, _) => _material.KeepMaterialAlive();
        _appBar.FullscreenChanged += _ =>
        {
            _flyouts.Close();
            RefreshGlassSoon();
        };
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        _glassTimer.Stop();
        SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
        SystemParameters.StaticPropertyChanged -= OnSystemChanged;
        NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
        _flyouts.Close();
        _settingsWindow?.Close();
        _desktops.Dispose();
        _notifications.Dispose();
        _appBar?.Dispose();
        base.OnClosed(e);
    }

    private double BarHeight => Math.Clamp(_settings.Current.BarHeight, 20, 100);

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
        UpdateStyle();
    }

    /// <summary>Applies the sizes, font and corners. Styles in App.xaml pick up the resources.</summary>
    private void UpdateSizes()
    {
        var current = _settings.Current;
        double largest = BarHeight - 6;
        Logo.Height = Math.Clamp(current.LogoSize, 4, largest);
        Logo.MaxWidth = Logo.Height * 3;

        double iconSize = Math.Clamp(current.IconSize, 4, largest);
        double spacing = Math.Clamp(current.IconSpacing, 0, 100);
        NotificationIcon.FontSize = NetworkIcon.FontSize = VolumeIcon.FontSize = BatteryIcon.FontSize = iconSize;
        VolumeIcon.Margin = BatteryIcon.Margin = new Thickness(spacing, 0, 0, 0);
        BatteryText.Margin = new Thickness(spacing / 2, 0, 0, 0);

        var resources = Application.Current.Resources;
        resources["BarFontSize"] = Math.Clamp(current.FontSize, 6, largest);
        resources["TextFont"] = PanelFonts.Get(current.FontFamily);
        double round = Math.Clamp(current.ButtonRoundness, 0, 100) / 100;
        resources["MenuIconVisibility"] = current.ShowMenuIcons ? Visibility.Visible : Visibility.Collapsed;
        resources["ButtonCorner"] = new CornerRadius(8 * round);
        resources["RowCorner"] = new CornerRadius(12 * round);
        resources["PillCorner"] = new CornerRadius(22 * round);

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
        var look = _settings.Current.Glass;
        Root.Background = style.BarBrush(_settings.Current);
        _glass?.Adjust(look, look.BarBlur);
        if (style == _shownStyle || _material is null) return;

        _shownStyle = style;
        // What shows through is often bright, so gray text would be hard to read there.
        bool isSeeThrough = style is PanelStyle.Acrylic or PanelStyle.LiquidGlass;
        Application.Current.Resources["MutedTextBrush"] =
            new SolidColorBrush(isSeeThrough ? Color.FromRgb(0xE8, 0xE8, 0xED) : Color.FromRgb(0xA9, 0xA9, 0xB2));
        Application.Current.Resources["RedTextBrush"] =
            new SolidColorBrush(isSeeThrough ? Color.FromRgb(0xFF, 0xB4, 0xAD) : Color.FromRgb(0xFF, 0x8A, 0x80));
        _shownDesktops = [];
        UpdateDesktops();
        _material.Set(style, radius: 0);
        Root.Children.Remove(_glass);
        _glass = null;
        // Glass can be very clear, so a shadow keeps the text readable.
        foreach (UIElement part in Root.Children)
        {
            part.Effect = style != PanelStyle.LiquidGlass ? null
                : new DropShadowEffect { BlurRadius = 6, ShadowDepth = 0, Opacity = 0.7 };
        }
        if (style != PanelStyle.LiquidGlass) return;

        // Only the bottom edge of the glass shows. The others are past the edges of the screen.
        const double past = GlassSheet.MaxEdgeWidth;
        _glass = new GlassSheet(radius: 0) { Margin = new Thickness(-past, -past, -past, 0) };
        _glass.Adjust(look, look.BarBlur);
        Root.Children.Insert(0, _glass);
        RefreshGlass();
        RefreshGlassSoon(); // windows may still be moving out from under the bar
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
        if (_glass is null || ActualWidth == 0 || _appBar is { IsBehindFullscreen: true }) return;

        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        Point corner = PointToScreen(default);
        var area = new Int32Rect((int)corner.X, (int)corner.Y,
            (int)Math.Round(ActualWidth * scale), (int)Math.Round(ActualHeight * scale));
        ScreenPicture.Hide(this);
        try
        {
            _glass.Show(ScreenPicture.Take(area),
                new Rect(GlassSheet.MaxEdgeWidth, GlassSheet.MaxEdgeWidth, ActualWidth, ActualHeight));
        }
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
        BatteryText.Visibility = current.ShowBatteryPercent ? BatteryIcon.Visibility : Visibility.Collapsed;
        if (battery is not null)
        {
            BatteryIcon.Text = StatusIcons.Battery(battery);
            BatteryText.Text = $"{battery.Percent}%";
        }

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
        _notifications.IsRunning = isShown;

        int count = _notifications.NewCount;
        NewMark.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(NotificationButton, count > 0 ? $"Notifications, {count} new" : "Notifications");
    }

    private void OnNotificationClick(object sender, RoutedEventArgs e) =>
        _flyouts.Toggle(NotificationButton, FlyoutAlignment.Right, () => new NotificationFlyout(_flyouts, _notifications));

    private void OnLogoClick(object sender, RoutedEventArgs e) =>
        _flyouts.Toggle(LogoButton, FlyoutAlignment.Left, () => new LogoMenu(_flyouts, OpenSettings));

    private void OnClockClick(object sender, RoutedEventArgs e) =>
        _flyouts.Toggle(ClockButton, FlyoutAlignment.Center, () => new CalendarFlyout());

    private void OnStatusClick(object sender, RoutedEventArgs e) =>
        _flyouts.Toggle(StatusButton, FlyoutAlignment.Right, () => new StatusFlyout(_flyouts, UpdateStatus));

    private void OnRightClick(object sender, MouseButtonEventArgs e) =>
        _flyouts.ShowAt(e.GetPosition(this).X, () => new PanelMenu(_flyouts, OpenSettings, Close));

    private void OpenSettings()
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(_settings);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
        }
        _settingsWindow.Activate();
    }
}
