namespace WinPanel.Services;

/// <summary>State that is too slow to read while the status flyout opens.</summary>
public sealed record DeviceStatus(bool? WifiOn, bool? BluetoothOn, double? Brightness)
{
    /// <summary>The last reading, so the flyout can draw at once and correct itself after.</summary>
    public static DeviceStatus Last { get; private set; } = new(null, null, null);

    public static async Task<DeviceStatus> ReadAsync()
    {
        var radiosTask = RadioService.ReadAsync();
        var brightness = BrightnessService.ReadAsync();
        var radios = await radiosTask;
        return Last = new DeviceStatus(
            radios.TryGetValue(RadioKind.WiFi, out bool wifi) ? wifi : null,
            radios.TryGetValue(RadioKind.Bluetooth, out bool bluetooth) ? bluetooth : null,
            await brightness);
    }
}
