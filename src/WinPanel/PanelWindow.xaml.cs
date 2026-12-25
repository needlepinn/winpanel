using System.ComponentModel;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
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
    private WindowMaterial? _material;
    private SettingsWindow? _settingsWindow;
    private IReadOnlyList<VirtualDesktop> _shownDesktops = [];
    private NetworkStatus? _network;
    private DateTime _networkReadAt;

    public PanelWindow(SettingsStore settings)
    {
        _settings = settings;
        InitializeComponent();
        _flyouts = new FlyoutHost(this, () => _settings.Current.Style);

        UpdateLogo();
        UpdateDesktops();
        UpdateStatus();
        _ = DeviceStatus.ReadAsync(); // ready before the status flyout first opens

        _settings.Changed += UpdateLogo;
        _settings.Changed += UpdateStyle;
        SystemParameters.StaticPropertyChanged += OnSystemChanged;
        _desktops.Changed += () => Dispatcher.BeginInvoke(UpdateDesktops);
        NetworkChange.NetworkAddressChanged += OnNetworkChanged;
        _timer.Tick += (_, _) => UpdateStatus();
        _timer.Start();

        // The bar never takes focus, so a click on it must close an open flyout itself.
        PreviewMouseLeftButtonDown += (_, e) => _flyouts.CloseUnlessOnButton(e.OriginalSource as DependencyObject);
        MouseRightButtonUp += OnRightClick;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _appBar = new TopAppBar(this, BarHeight);
        _material = new WindowMaterial(this);
        UpdateStyle();
        ContentRendered += (_, _) => _material.KeepMaterialAlive();
        _appBar.FullscreenChanged += _ => _flyouts.Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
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
        Root.Background = style.BarBrush();
        // The clear bar has no material behind the text, so a shadow keeps it readable.
        foreach (UIElement part in Root.Children)
        {
            part.Effect = style != PanelStyle.LiquidGlass ? null
                : new DropShadowEffect { BlurRadius = 6, ShadowDepth = 0, Opacity = 0.7 };
        }
        _material?.Set(style, roundCorners: false);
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
