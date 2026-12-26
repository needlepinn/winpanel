using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Windows.Devices.Radios;
using WinPanel.Bluetooth;
using WinPanel.Connections;
using WinPanel.Appearance;
using WinPanel.Services;
using WinPanel.Wifi;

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
    private string? _hotspotError;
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
        if (Main.Visibility != Visibility.Visible) return; // a list is open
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
            ShowRadio(AirplaneToggle, status.AirplaneMode);
            AirplaneState.Text = status.AirplaneMode == true ? "On" : "Off";
            ShowName(WifiToggle, WifiName, "Wi-Fi", status.WifiName);
            ShowName(BluetoothToggle, BluetoothName, "Bluetooth", status.BluetoothName);

            ShowRadio(HotspotToggle, status.Hotspot?.IsOn);
            HotspotState.Text = status.Hotspot switch
            {
                null => "Not Available",
                { IsOn: true, Devices: > 0 } hotspot => $"{hotspot.Devices} Connected",
                { IsOn: true } => "On",
                _ => _hotspotError ?? "Off",
            };
            Describe(HotspotToggle, $"Hotspot: {HotspotState.Text}", status.Hotspot is { } shared
                ? $"Shares your internet connection as \"{shared.Name}\"" : "Needs an internet connection to share");

            ShowRadio(NightLightToggle, status.NightLightOn);
            NightLightState.Text = status.NightLightOn switch { null => "Not Available", true => "On", _ => "Off" };
            Describe(NightLightToggle, $"Night Light: {NightLightState.Text}", status.NightLightOn is null
                ? "The panel can't read this in your version of Windows" : "Warmer colors for the evening");
        }
        DisplayName.Text = status.Display is { } mode ? DisplayService.NameOf(mode) : "Choose a Mode";
        Describe(DisplayButton, $"Display: {DisplayName.Text}", "Choose how to use a second screen");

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

        static void ShowName(ToggleButton toggle, TextBlock label, string kind, string? connectedTo)
        {
            label.Text = connectedTo ?? "Not Connected";
            string full = $"{kind}: {label.Text}"; // long names are cut off in the pill
            Describe(toggle, full, full);
        }

        static void Describe(ButtonBase button, string name, string toolTip)
        {
            button.ToolTip = toolTip;
            AutomationProperties.SetName(button, name);
        }
    });

    private void OnWifiChanged(object sender, RoutedEventArgs e) =>
        SetRadios(on => RadioService.SetAsync(RadioKind.WiFi, on), WifiToggle);

    private void OnBluetoothChanged(object sender, RoutedEventArgs e) =>
        SetRadios(on => RadioService.SetAsync(RadioKind.Bluetooth, on), BluetoothToggle);

    private void OnAirplaneChanged(object sender, RoutedEventArgs e) =>
        SetRadios(RadioService.SetAirplaneModeAsync, AirplaneToggle);

    private void OnHotspotChanged(object sender, RoutedEventArgs e) =>
        SetRadios(async on =>
        {
            HotspotState.Text = on ? "Turning On…" : "Turning Off…";
            _hotspotError = await HotspotService.SetAsync(on);
        }, HotspotToggle);

    private void OnNightLightChanged(object sender, RoutedEventArgs e) =>
        SetRadios(on => Task.Run(() => NightLightService.Set(on)), NightLightToggle);

    private async void SetRadios(Func<bool, Task> set, ToggleButton toggle)
    {
        if (_refreshing) return;
        RadioPills.IsHitTestVisible = false; // one change at a time
        _pendingRadios++;
        try { await set(toggle.IsChecked == true); }
        finally
        {
            _pendingRadios--;
            RadioPills.IsHitTestVisible = true;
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

    private void OnWifiNetworks(object sender, RoutedEventArgs e) => OpenPage(new WifiSource());
    private void OnBluetoothDevices(object sender, RoutedEventArgs e) => OpenPage(new BluetoothSource());
    private void OnDisplay(object sender, RoutedEventArgs e)
    {
        var page = new DisplayPage(_host.Close);
        page.BackRequested += ShowMain;
        ShowPage(page);
    }

    private void OnAccount(object sender, RoutedEventArgs e) => Open(() => WindowsSettings.Open("yourinfo"));
    private void OnSettings(object sender, RoutedEventArgs e) => Open(() => WindowsSettings.Open(""));

    private void OpenPage(IConnectionSource source)
    {
        var page = new ConnectionPage(source, _host.Close);
        page.BackRequested += ShowMain;
        page.MinHeight = Main.ActualHeight; // until its list is there, or the flyout would shrink and grow again
        ShowPage(page);
    }

    private void ShowPage(UserControl page)
    {
        Main.Visibility = Visibility.Collapsed;
        Page.Content = page;
        Motion.Appear(page, fromX: 24);
    }

    private void ShowMain()
    {
        Page.Content = null;
        Main.Visibility = Visibility.Visible;
        Motion.Appear(Main, fromX: -24);
        Refresh();
    }

    private void Open(Action action)
    {
        _host.Close();
        action();
    }
}
