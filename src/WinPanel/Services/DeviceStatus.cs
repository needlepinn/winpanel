namespace WinPanel.Services;

/// <summary>State that is too slow to read while the status flyout opens.</summary>
public sealed record DeviceStatus(bool? WifiOn, bool? BluetoothOn, double? Brightness)
{
    /// <summary>The last reading, so the flyout can draw at once and correct itself after.</summary>
    public static DeviceStatus Last { get; private set; } = new(null, null, null);

    public static async Task<DeviceStatus> ReadAsync()
    {
        var wifi = RadioService.IsOnAsync(RadioKind.WiFi);
        var bluetooth = RadioService.IsOnAsync(RadioKind.Bluetooth);
        var brightness = BrightnessService.ReadAsync();
        return Last = new DeviceStatus(await wifi, await bluetooth, await brightness);
    }
}
