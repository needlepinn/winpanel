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
using WinPanel.Services;

namespace WinPanel;

public partial class PanelWindow : Window
{
    private const double BarHeight = 32;

    private readonly SettingsStore _settings;
    private readonly VirtualDesktopService _desktops = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly FlyoutHost _flyouts;
    private TopAppBar? _appBar;
    private readonly DispatcherTimer _glassTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private WindowMaterial? _material;
    private PanelStyle? _shownStyle;
    private GlassSheet? _glass;
    private SettingsWindow? _settingsWindow;
    private IReadOnlyList<VirtualDesktop> _shownDesktops = [];
    private NetworkStatus? _network;
    private DateTime _networkReadAt;

    public PanelWindow(SettingsStore settings)
    {
        _settings = settings;
        InitializeComponent();
        _flyouts = new FlyoutHost(this, _settings.Current);

        UpdateLogo();
        UpdateDesktops();
        UpdateStatus();
        _ = DeviceStatus.ReadAsync(); // ready before the status flyout first opens

        _settings.Changed += UpdateLogo;
        _settings.Changed += UpdateStyle;
        _settings.Adjusted += UpdateStyle;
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
        _appBar?.Dispose();
        base.OnClosed(e);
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
        _material.Set(style, roundCorners: false);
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
        Clock.Text = $"{now:ddd d MMM}   {now:t}";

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
        BatteryIcon.Visibility = BatteryText.Visibility =
            battery is null ? Visibility.Collapsed : Visibility.Visible;
        if (battery is not null)
        {
            BatteryIcon.Text = StatusIcons.Battery(battery);
            BatteryText.Text = $"{battery.Percent}%";
        }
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

        Desktops.Children.Clear();
        foreach (var desktop in desktops)
        {
            var button = new Button
            {
                Style = (Style)FindResource("BarButton"),
                Padding = new Thickness(6, 0, 6, 0),
                ToolTip = desktop.Name,
                Content = new Border
                {
                    Width = desktop.IsCurrent ? 28 : 8,
                    Height = 8,
                    CornerRadius = new CornerRadius(4),
                    Background = (Brush)FindResource(desktop.IsCurrent ? "TextBrush" : "MutedTextBrush"),
                },
            };
            AutomationProperties.SetName(button, desktop.IsCurrent ? $"{desktop.Name}, current" : desktop.Name);
            button.Click += async (_, _) =>
            {
                _flyouts.Close();
                await _desktops.SwitchToAsync(desktop.Id);
            };
            Desktops.Children.Add(button);
        }
    }

    private async void OnDesktopsWheel(object sender, MouseWheelEventArgs e)
    {
        int current = _shownDesktops.ToList().FindIndex(d => d.IsCurrent);
        int next = current + (e.Delta < 0 ? 1 : -1);
        if (current >= 0 && next >= 0 && next < _shownDesktops.Count)
            await _desktops.SwitchToAsync(_shownDesktops[next].Id);
    }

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
