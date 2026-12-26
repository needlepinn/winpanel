using Windows.Devices.Radios;
using WinPanel.Bluetooth;

namespace WinPanel.Services;

/// <summary>State that is too slow to read while the status flyout opens.</summary>
/// <param name="WifiOn">Null when the PC has no Wi-Fi.</param>
/// <param name="WifiName">The connected network, or null.</param>
/// <param name="BluetoothOn">Null when the PC has no Bluetooth.</param>
/// <param name="BluetoothName">The connected devices, or null.</param>
/// <param name="AirplaneMode">True when every radio is off; null when the PC has none.</param>
/// <param name="Brightness">Null when no display supports it.</param>
/// <param name="Hotspot">Null when there is no connection to share.</param>
/// <param name="NightLightOn">Null when Windows' state can't be read.</param>
/// <param name="Display">Null when Windows can't say.</param>
public sealed record DeviceStatus(
    bool? WifiOn, string? WifiName,
    bool? BluetoothOn, string? BluetoothName,
    bool? AirplaneMode, double? Brightness,
    HotspotStatus? Hotspot, bool? NightLightOn, DisplayMode? Display)
{
    /// <summary>The last reading, so the flyout can draw at once and correct itself after.</summary>
    public static DeviceStatus Last { get; private set; } = new(null, null, null, null, null, null, null, null, null);

    public static async Task<DeviceStatus> ReadAsync()
    {
        var radiosTask = RadioService.ReadAsync();
        var wifiName = Task.Run(NetworkService.ReadWifiName);
        var bluetoothNames = Task.Run(ConnectedDevices.ReadNames);
        var brightness = BrightnessService.ReadAsync();
        var hotspot = Task.Run(HotspotService.Read);
        var nightLight = Task.Run(NightLightService.Read);
        var display = Task.Run(DisplayService.Read);

        var radios = await radiosTask;
        bool? wifiOn = radios.TryGetValue(RadioKind.WiFi, out bool wifi) ? wifi : null;
        bool? bluetoothOn = radios.TryGetValue(RadioKind.Bluetooth, out bool bluetooth) ? bluetooth : null;
        string devices = string.Join(", ", await bluetoothNames);
        return Last = new DeviceStatus(
            wifiOn, wifiOn == true ? await wifiName : null,
            bluetoothOn, bluetoothOn == true && devices.Length > 0 ? devices : null,
            radios.Count == 0 ? null : !radios.Values.Any(on => on),
            await brightness, await hotspot, await nightLight, await display);
    }
}
