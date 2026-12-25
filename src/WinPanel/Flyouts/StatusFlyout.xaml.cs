using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using WinPanel.Services;

namespace WinPanel.Flyouts;

/// <summary>GNOME-style quick settings under the status icons.</summary>
public partial class StatusFlyout : UserControl
{
    private readonly FlyoutHost _host;
    private readonly Action _statusChanged;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _refreshing;
    private bool _readingDevices;
    private int _pendingRadios;
    private DateTime _brightnessSetAt;

    public StatusFlyout(FlyoutHost host, Action statusChanged)
    {
        _host = host;
        _statusChanged = statusChanged;
        _refreshing = true; // the sliders raise ValueChanged while they load
        InitializeComponent();
        RefreshVolume();
        ShowDevices(DeviceStatus.Last);
        Show(() => DarkToggle.IsChecked = ThemeService.IsDark);

        _timer.Tick += (_, _) => Refresh();
        Loaded += (_, _) =>
        {
            Refresh();
            _timer.Start();
        };
        Unloaded += (_, _) => _timer.Stop();
    }

    /// <summary>Changes controls without treating it as the user's input.</summary>
    private void Show(Action update)
    {
        _refreshing = true;
        update();
        _refreshing = false;
    }

    private async void Refresh()
    {
        if (!VolumeSlider.IsMouseCaptureWithin) RefreshVolume();
        if (_readingDevices) return;
        _readingDevices = true;
        try { ShowDevices(await DeviceStatus.ReadAsync()); }
        finally { _readingDevices = false; }
    }

    private void RefreshVolume() => Show(() =>
    {
        var volume = VolumeService.Read();
        VolumeRow.IsEnabled = volume is not null;
        VolumeRow.Opacity = volume is null ? 0.4 : 1;
        VolumeIcon.Text = StatusIcons.Volume(volume);
        VolumeSlider.Value = volume?.Percent ?? 0;
        VolumeSlider.ToolTip = volume is null ? "No sound output device" : $"Volume {volume.Percent:0}%";
    });

    private void ShowDevices(DeviceStatus status) => Show(() =>
    {
        if (_pendingRadios == 0)
        {
            ShowRadio(WifiToggle, status.WifiOn);
            ShowRadio(BluetoothToggle, status.BluetoothOn);
        }

        BrightnessRow.Visibility = status.Brightness is null ? Visibility.Collapsed : Visibility.Visible;
        // A reading that started before the last change would make the slider jump back.
        if (status.Brightness is { } brightness && !BrightnessSlider.IsMouseCaptureWithin
            && DateTime.UtcNow - _brightnessSetAt > TimeSpan.FromSeconds(2))
        {
            BrightnessSlider.Value = brightness;
            BrightnessSlider.ToolTip = $"Brightness {brightness:0}%";
        }

        static void ShowRadio(ToggleButton toggle, bool? isOn)
        {
            toggle.IsEnabled = isOn is not null;
            toggle.IsChecked = isOn == true;
        }
    });

    private void OnWifiChanged(object sender, RoutedEventArgs e) => SetRadio(RadioKind.WiFi, WifiToggle);
    private void OnBluetoothChanged(object sender, RoutedEventArgs e) => SetRadio(RadioKind.Bluetooth, BluetoothToggle);

    private async void SetRadio(RadioKind kind, ToggleButton toggle)
    {
        if (_refreshing) return;
        toggle.IsHitTestVisible = false;
        _pendingRadios++;
        try { await RadioService.SetAsync(kind, toggle.IsChecked == true); }
        finally
        {
            _pendingRadios--;
            toggle.IsHitTestVisible = true;
        }
        // Shows what Windows really did, also when it refused.
        ShowDevices(await DeviceStatus.ReadAsync());
        _statusChanged();
    }

    private void OnBrightnessChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_refreshing) return;
        _brightnessSetAt = DateTime.UtcNow;
        BrightnessService.Set(e.NewValue);
        BrightnessSlider.ToolTip = $"Brightness {e.NewValue:0}%";
    }

    private void OnVolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_refreshing) return;
        VolumeService.SetPercent(e.NewValue);
        VolumeService.SetMuted(false);
        VolumeIcon.Text = StatusIcons.Volume(new VolumeStatus(e.NewValue, false));
        VolumeSlider.ToolTip = $"Volume {e.NewValue:0}%";
        _statusChanged();
    }

    private void OnMute(object sender, RoutedEventArgs e)
    {
        if (VolumeService.Read() is not { } volume) return;
        VolumeService.SetMuted(!volume.IsMuted);
        RefreshVolume();
        _statusChanged();
    }

    private void OnDarkChanged(object sender, RoutedEventArgs e)
    {
        if (!_refreshing) ThemeService.SetDark(DarkToggle.IsChecked == true);
    }

    private void OnWifiNetworks(object sender, RoutedEventArgs e) => Open(WindowsSettings.OpenWifiNetworks);
    private void OnBluetoothDevices(object sender, RoutedEventArgs e) => Open(() => WindowsSettings.Open("bluetooth"));
    private void OnAccount(object sender, RoutedEventArgs e) => Open(() => WindowsSettings.Open("yourinfo"));
    private void OnSettings(object sender, RoutedEventArgs e) => Open(() => WindowsSettings.Open(""));

    private void Open(Action action)
    {
        _host.Close();
        action();
    }
}
