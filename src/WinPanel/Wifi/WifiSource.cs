using Windows.Devices.Radios;
using WinPanel.Connections;
using WinPanel.Services;

namespace WinPanel.Wifi;

public sealed class WifiSource : IConnectionSource
{
    private IReadOnlyList<WifiNetwork> _networks = [];

    public string Title => "Wi-Fi";
    public string SettingsText => "All Wi-Fi settings";
    public void OpenSettings() => WindowsSettings.Open("network-wifi");

    public async Task<ConnectionList> ReadAsync()
    {
        var found = await WifiService.ReadAsync();
        _networks = found.Items;
        return found.State switch
        {
            WifiState.Off => Only(new("Wi-Fi is off.", "Turn on", () => RadioService.SetAsync(RadioKind.WiFi, true))),
            WifiState.NeedsLocation => Only(new(
                "Windows only shows networks to apps that may use your location. Turn on location and \"Let desktop apps access your location\".",
                "Open location settings", () =>
                {
                    WindowsSettings.Open("privacy-location");
                    return Task.CompletedTask;
                })),
            WifiState.Unavailable => Only(new("Wi-Fi isn't available.")),
            _ => new ConnectionList([.. found.Items.Select(ToEntry)]),
        };

        static ConnectionList Only(ConnectionNotice notice) => new([], notice);
    }

    public Task SearchAsync() => WifiService.ScanAsync();

    public async Task<ConnectionResult> ActAsync(string id, string? password, IPairingPrompt prompt)
    {
        var network = _networks.FirstOrDefault(n => IdOf(n) == id);
        if (network is null) return new ConnectionResult("This network is out of range.");
        if (network.IsConnected)
        {
            await WifiService.DisconnectAsync();
            return new ConnectionResult();
        }
        if (network.Security == WifiSecurity.Unsupported)
        {
            OpenSettings();
            return new ConnectionResult();
        }
        if (password is not null && WifiProfile.FindPasswordProblem(password) is { } problem)
            return new ConnectionResult(problem, AskPassword: true);

        var result = await WifiService.ConnectAsync(network, password);
        return new ConnectionResult(result.Error, result.WrongPassword);
    }

    private static string IdOf(WifiNetwork network) => Convert.ToHexString(network.SsidBytes);

    private static ConnectionEntry ToEntry(WifiNetwork network)
    {
        // Four steps, like the icon, so small changes in signal don't reorder the list.
        int bars = Math.Clamp(network.Signal / 25, 0, 3);
        bool isSaved = network.ProfileName is not null;
        bool unsupported = network.Security == WifiSecurity.Unsupported && !isSaved;
        return new ConnectionEntry(
            IdOf(network), network.Name,
            bars switch { 0 => "\uE872", 1 => "\uE873", 2 => "\uE874", _ => "\uE701" },
            network.IsConnected ? "Connected" : isSaved ? "Saved"
                : network.Security == WifiSecurity.Open ? "Open" : "Secured",
            network.IsConnected,
            Rank: (network.IsConnected ? 0 : isSaved ? 10 : 20) - bars,
            Action: network.IsConnected ? "Disconnect" : unsupported ? "Open settings" : "Connect",
            NeedsPassword: network.Security == WifiSecurity.Password && !isSaved,
            Note: network.IsConnected ? null
                : unsupported ? "This network needs a sign-in that only Windows settings can do."
                : network.Security == WifiSecurity.Open && !isSaved ? "This network has no password, so others nearby could see what you send."
                : null);
    }

    public void Dispose() { }
}
