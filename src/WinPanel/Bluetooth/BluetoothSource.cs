using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using WinPanel.Connections;
using WinPanel.Services;

namespace WinPanel.Bluetooth;

/// <summary>Lists paired and nearby Bluetooth devices, and pairs, connects and disconnects them.</summary>
public sealed class BluetoothSource : IConnectionSource
{
    private const string Address = "System.Devices.Aep.DeviceAddress", Connected = "System.Devices.Aep.IsConnected",
        Container = "System.Devices.Aep.ContainerId", MajorClass = "System.Devices.Aep.Bluetooth.Cod.Major",
        Appearance = "System.Devices.Aep.Bluetooth.Le.Appearance.Category";
    private const string ClassicProtocol = "{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}",
        LowEnergyProtocol = "{bb7bb05e-5972-42b5-94fc-76eaa7084d49}";

    private static readonly TimeSpan SearchTime = TimeSpan.FromSeconds(12), ConnectTimeout = TimeSpan.FromSeconds(15);

    private readonly ConcurrentDictionary<string, DeviceInformation> _devices = new();
    private DeviceWatcher? _watcher;

    public string Title => "Bluetooth";
    public string SettingsText => "All Bluetooth settings";
    public void OpenSettings() => WindowsSettings.Open("bluetooth");

    public async Task<ConnectionList> ReadAsync()
    {
        var radios = await RadioService.ReadAsync();
        if (!radios.TryGetValue(RadioKind.Bluetooth, out bool isOn))
            return new ConnectionList([], new ConnectionNotice("Bluetooth isn't available."));
        if (!isOn)
        {
            return new ConnectionList([], new ConnectionNotice("Bluetooth is off.", "Turn on",
                () => RadioService.SetAsync(RadioKind.Bluetooth, true)));
        }

        var withSound = await Task.Run(BluetoothAudio.ReadContainers);
        return new ConnectionList(
        [
            .. _devices.Values.Where(d => d.Name.Length > 0)
                // A device that uses both kinds of Bluetooth shows up twice, with one address.
                .GroupBy(d => Text(d, Address) ?? d.Id)
                .Select(same => same.OrderByDescending(d => d.Pairing.IsPaired)
                    .ThenByDescending(d => Flag(d, Connected)).ThenBy(IsLowEnergy).First())
                .Where(d => d.Pairing.IsPaired || d.Pairing.CanPair)
                .Select(d => ToEntry(d, HasSound(d, withSound))),
        ]);
    }

    private static ConnectionEntry ToEntry(DeviceInformation device, bool hasSound)
    {
        bool isPaired = device.Pairing.IsPaired, isConnected = isPaired && Flag(device, Connected);
        return new ConnectionEntry(
            device.Id, device.Name, GlyphOf(device, hasSound),
            isConnected ? "Connected" : isPaired ? "Paired" : "Not paired",
            isConnected,
            Rank: isConnected ? 0 : isPaired ? 1 : 2,
            Action: !isPaired ? "Pair" : !hasSound ? null : isConnected ? "Disconnect" : "Connect",
            Note: !isPaired || hasSound ? null
                : isConnected ? "To disconnect it, turn the device off."
                : "It connects by itself when you turn it on or use it.");
    }

    /// <summary>Starts a new search. Devices keep updating after it, until this is disposed.</summary>
    public async Task SearchAsync()
    {
        StopWatching();
        foreach (var device in _devices.Values.Where(d => !d.Pairing.IsPaired)) _devices.TryRemove(device.Id, out _);

        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var watcher = DeviceInformation.CreateWatcher(
            $"System.Devices.Aep.ProtocolId:=\"{ClassicProtocol}\" OR System.Devices.Aep.ProtocolId:=\"{LowEnergyProtocol}\"",
            [Address, Connected, Container, MajorClass, Appearance], DeviceInformationKind.AssociationEndpoint);
        watcher.Added += (_, device) => _devices[device.Id] = device;
        watcher.Updated += (_, update) =>
        {
            if (_devices.TryGetValue(update.Id, out var device)) device.Update(update);
        };
        watcher.Removed += (_, update) => _devices.TryRemove(update.Id, out DeviceInformation? _);
        watcher.EnumerationCompleted += (_, _) => finished.TrySetResult();
        watcher.Stopped += (_, _) => finished.TrySetResult();
        _watcher = watcher;
        watcher.Start();
        await Task.WhenAny(finished.Task, Task.Delay(SearchTime));
    }

    public async Task<ConnectionResult> ActAsync(string id, string? password, IPairingPrompt prompt)
    {
        if (!_devices.TryGetValue(id, out var device)) return new ConnectionResult("This device is out of range.");
        return device.Pairing.IsPaired ? await SwitchSoundAsync(device) : await PairAsync(device, prompt);
    }

    private async Task<ConnectionResult> SwitchSoundAsync(DeviceInformation device)
    {
        bool connect = !Flag(device, Connected);
        if (Property(device, Container) is not Guid container)
            return new ConnectionResult("Windows can't control this device.");
        await Task.Run(() => BluetoothAudio.Request(container, connect));

        var deadline = DateTime.UtcNow + ConnectTimeout;
        while (DateTime.UtcNow < deadline)
        {
            if (_devices.TryGetValue(device.Id, out var now) && Flag(now, Connected) == connect)
                return new ConnectionResult();
            await Task.Delay(250);
        }
        return new ConnectionResult(connect
            ? "It didn't connect. Check that it's on, nearby and not in use by another device."
            : "It didn't disconnect. Try turning the device off.");
    }

    private static async Task<ConnectionResult> PairAsync(DeviceInformation device, IPairingPrompt prompt)
    {
        const DevicePairingKinds kinds = DevicePairingKinds.ConfirmOnly | DevicePairingKinds.DisplayPin
            | DevicePairingKinds.ProvidePin | DevicePairingKinds.ConfirmPinMatch;
        var pairing = device.Pairing.Custom;
        pairing.PairingRequested += OnRequested;
        try
        {
            var result = await pairing.PairAsync(kinds);
            return new ConnectionResult(result.Status switch
            {
                DevicePairingResultStatus.Paired or DevicePairingResultStatus.AlreadyPaired => null,
                DevicePairingResultStatus.PairingCanceled or DevicePairingResultStatus.RejectedByHandler
                    => "Pairing was cancelled.",
                DevicePairingResultStatus.AuthenticationFailure or DevicePairingResultStatus.InvalidCeremonyData
                    => "The code didn't match. Try again.",
                DevicePairingResultStatus.ConnectionRejected => "The device refused. Put it in pairing mode and try again.",
                DevicePairingResultStatus.AuthenticationTimeout or DevicePairingResultStatus.NotReadyToPair
                    => "The device didn't answer. Put it in pairing mode and try again.",
                DevicePairingResultStatus.OperationAlreadyInProgress => "This device is already being paired.",
                _ => "Pairing didn't work. Put the device in pairing mode and try again.",
            });
        }
        finally { pairing.PairingRequested -= OnRequested; }

        async void OnRequested(DeviceInformationCustomPairing sender, DevicePairingRequestedEventArgs request)
        {
            var deferral = request.GetDeferral();
            try
            {
                switch (request.PairingKind)
                {
                    case DevicePairingKinds.ConfirmOnly:
                        request.Accept(); // the user already chose to pair
                        break;
                    case DevicePairingKinds.DisplayPin:
                        prompt.Show($"Type {request.Pin} on {device.Name}, then press Enter there.");
                        request.Accept();
                        break;
                    case DevicePairingKinds.ConfirmPinMatch:
                        if (await prompt.ConfirmAsync($"Does {device.Name} show {request.Pin}?")) request.Accept();
                        break;
                    case DevicePairingKinds.ProvidePin:
                        if (await prompt.AskCodeAsync($"Enter the code for {device.Name}. Often it's 0000 or 1234.") is { } pin)
                            request.Accept(pin);
                        break;
                }
            }
            catch (COMException)
            {
                // The device gave up while the question was open; PairAsync reports it.
            }
            finally { deferral.Complete(); }
        }
    }

    private static string GlyphOf(DeviceInformation device, bool hasSound)
    {
        const int computer = 1, phone = 2, sound = 4, input = 5; // Bluetooth major device classes
        const int phoneAppearance = 1, inputAppearance = 15; // Bluetooth LE appearance categories
        int major = Number(device, MajorClass), appearance = Number(device, Appearance);
        if (hasSound || major == sound) return "\uE7F6";
        if (major == input || appearance == inputAppearance) return "\uE962";
        if (major == phone || appearance == phoneAppearance) return "\uE8EA";
        return major == computer ? "\uE7F8" : "\uE702";
    }

    private static object? Property(DeviceInformation device, string name) =>
        device.Properties.TryGetValue(name, out object? value) ? value : null;

    private static string? Text(DeviceInformation device, string name) => Property(device, name) as string;
    private static bool Flag(DeviceInformation device, string name) => Property(device, name) is true;
    private static bool IsLowEnergy(DeviceInformation device) => device.Id.StartsWith("BluetoothLE", StringComparison.Ordinal);

    private static int Number(DeviceInformation device, string name) =>
        Property(device, name) is IConvertible value ? Convert.ToInt32(value) : 0;

    private static bool HasSound(DeviceInformation device, IReadOnlySet<Guid> withSound) =>
        Property(device, Container) is Guid container && withSound.Contains(container);

    private void StopWatching()
    {
        if (_watcher is { Status: DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted } running)
            running.Stop();
        _watcher = null;
    }

    public void Dispose() => StopWatching();
}
