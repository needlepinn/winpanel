using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using WinPanel.Services;

namespace WinPanel.Flyouts;

public partial class StatusFlyout : UserControl
{
    private readonly FlyoutHost _host;
    private readonly Action _statusChanged;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _refreshing;

    public StatusFlyout(FlyoutHost host, Action statusChanged)
    {
        _host = host;
        _statusChanged = statusChanged;
        _refreshing = true; // the slider raises ValueChanged while it loads
        InitializeComponent();
        Refresh();

        _timer.Tick += (_, _) => { if (!VolumeSlider.IsMouseCaptureWithin) Refresh(); };
        Loaded += (_, _) => _timer.Start();
        Unloaded += (_, _) => _timer.Stop();
    }

    private void Refresh()
    {
        _refreshing = true;
        var volume = VolumeService.Read();
        VolumeRow.Visibility = volume is null ? Visibility.Collapsed : Visibility.Visible;
        NoAudio.Visibility = volume is null ? Visibility.Visible : Visibility.Collapsed;
        VolumeIcon.Text = StatusIcons.Volume(volume);
        VolumeSlider.Value = volume?.Percent ?? 0;
        VolumeText.Text = volume is null ? "" : $"{volume.Percent:0}%";

        var network = NetworkService.Read();
        NetworkIcon.Text = StatusIcons.Network(network.Kind);
        NetworkText.Text = network.Name;

        var battery = BatteryService.Read();
        BatteryRow.Visibility = battery is null ? Visibility.Collapsed : Visibility.Visible;
        if (battery is not null)
        {
            BatteryIcon.Text = StatusIcons.Battery(battery);
            BatteryText.Text = $"{battery.Percent}%, {(battery.IsPluggedIn ? "plugged in" : "on battery")}";
        }
        _refreshing = false;
    }

    private void OnVolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_refreshing) return;
        VolumeService.SetPercent(e.NewValue);
        VolumeService.SetMuted(false);
        VolumeText.Text = $"{e.NewValue:0}%";
        VolumeIcon.Text = StatusIcons.Volume(new VolumeStatus(e.NewValue, false));
        _statusChanged();
    }

    private void OnMute(object sender, RoutedEventArgs e)
    {
        if (VolumeService.Read() is not { } volume) return;
        VolumeService.SetMuted(!volume.IsMuted);
        Refresh();
        _statusChanged();
    }

    private void OnNetwork(object sender, RoutedEventArgs e) => Open("network-status");
    private void OnBattery(object sender, RoutedEventArgs e) => Open("powersleep");
    private void OnSound(object sender, RoutedEventArgs e) => Open("sound");

    private void Open(string page)
    {
        _host.Close();
        WindowsSettings.Open(page);
    }
}
