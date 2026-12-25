using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using static WinPanel.Wifi.WlanNative;

namespace WinPanel.Wifi;

public enum WifiSecurity { Open, Password, Unsupported }

public enum WifiState { Ready, Off, NeedsLocation, Unavailable }

/// <summary>Values of DOT11_AUTH_ALGORITHM.</summary>
internal static class WifiAlgorithms
{
    public const int Open = 1, Wpa = 4, Wpa2 = 7, Wpa3 = 9, EnhancedOpen = 10;
}

/// <param name="ProfileName">Name of the saved settings, or null for a network never joined.</param>
public sealed record WifiNetwork(string Name, byte[] SsidBytes, int Signal, int AuthAlgorithm, int CipherAlgorithm,
    string? ProfileName, bool IsConnected)
{
    public WifiSecurity Security => AuthAlgorithm switch
    {
        WifiAlgorithms.Open when CipherAlgorithm == 0 => WifiSecurity.Open,
        WifiAlgorithms.EnhancedOpen => WifiSecurity.Open,
        WifiAlgorithms.Wpa or WifiAlgorithms.Wpa2 or WifiAlgorithms.Wpa3 => WifiSecurity.Password,
        _ => WifiSecurity.Unsupported, // work or school sign-in, or outdated WEP
    };
}

public sealed record WifiNetworks(WifiState State, IReadOnlyList<WifiNetwork> Items);

/// <param name="Error">What went wrong, or null after connecting.</param>
public sealed record WifiConnectResult(string? Error, bool WrongPassword);

/// <summary>Finds, joins and leaves Wi-Fi networks through the public Windows WLAN API.</summary>
public static class WifiService
{
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(30);

    public static Task<WifiNetworks> ReadAsync() => Task.Run(() =>
    {
        using var session = WlanSession.Open();
        if (session is null) return new WifiNetworks(WifiState.Unavailable, []);
        return session.GetNetworks(out var found) switch
        {
            Success => new WifiNetworks(WifiState.Ready, Merge(found)),
            AccessDenied => new WifiNetworks(WifiState.NeedsLocation, []),
            RadioIsOff => new WifiNetworks(WifiState.Off, []),
            _ => new WifiNetworks(WifiState.Unavailable, []),
        };
    });

    /// <summary>Looks for networks nearby. Ends when Windows is done, or after 5 seconds.</summary>
    public static Task ScanAsync() => Task.Run(() =>
    {
        using var done = new ManualResetEventSlim();
        using var session = WlanSession.Open();
        if (session is null) return;
        session.Listen((code, _) => { if (code is ScanComplete or ScanFailed) done.Set(); });
        if (session.Scan() == Success) done.Wait(TimeSpan.FromSeconds(5));
    });

    public static Task DisconnectAsync() => Task.Run(() =>
    {
        using var done = new ManualResetEventSlim();
        using var session = WlanSession.Open();
        if (session is null) return;
        session.Listen((code, _) => { if (code == Disconnected) done.Set(); });
        session.Disconnect();
        done.Wait(TimeSpan.FromSeconds(5));
    });

    /// <param name="password">Null to use the saved settings, or for an open network.</param>
    public static Task<WifiConnectResult> ConnectAsync(WifiNetwork network, string? password) => Task.Run(() =>
    {
        using var session = WlanSession.Open();
        if (session is null) return new WifiConnectResult("Wi-Fi isn't available.", false);

        string profile = network.ProfileName ?? UnusedProfileName(session, network.Name);
        bool changesProfile = password is not null || network.ProfileName is null;
        string? previous = null;
        try
        {
            if (changesProfile)
            {
                previous = session.GetProfile(profile);
                session.SetProfile(WifiProfile.Create(profile, network, password));
            }
        }
        catch (Win32Exception e)
        {
            return new WifiConnectResult($"Windows couldn't save this network: {e.Message}", false);
        }

        var result = Join(session, network, profile);
        if (result.Error is not null && changesProfile) Undo(session, profile, previous);
        return result;
    });

    private static WifiConnectResult Join(WlanSession session, WifiNetwork network, string profile)
    {
        using var done = new ManualResetEventSlim();
        uint reason = 0;
        bool wrongPassword = false;
        session.Listen((code, connection) =>
        {
            if (connection is not { } about || !SsidOf(about.Ssid).SequenceEqual(network.SsidBytes)) return;
            // The first event about a failure often says more than the last one.
            wrongPassword |= IsPasswordError(about.ReasonCode);
            if (code != ConnectionComplete) return;
            reason = about.ReasonCode;
            done.Set();
        });

        try { session.Connect(profile); }
        catch (Win32Exception e) { return new WifiConnectResult($"Couldn't connect: {e.Message}", false); }

        if (!done.Wait(ConnectTimeout))
            return wrongPassword ? WrongPassword() : new WifiConnectResult("The network didn't answer.", false);
        if (reason == 0) return new WifiConnectResult(null, false);
        if (wrongPassword) return WrongPassword();
        string hint = network.Security == WifiSecurity.Password ? " Check the password too." : "";
        return new WifiConnectResult($"Couldn't connect: {Describe(reason)}{hint}", false);

        static WifiConnectResult WrongPassword() => new("Wrong password. Try again.", true);
    }

    // A failed attempt must not leave a wrong password behind, or replace one that worked.
    private static void Undo(WlanSession session, string profile, string? previous)
    {
        try
        {
            if (previous is null) session.DeleteProfile(profile);
            else session.SetProfile(previous);
        }
        catch (Win32Exception)
        {
            // Nothing more to do; the error of the attempt itself is the one worth showing.
        }
    }

    private static string UnusedProfileName(WlanSession session, string name)
    {
        string candidate = name;
        for (int i = 2; session.GetProfile(candidate) is not null; i++) candidate = $"{name} {i}";
        return candidate;
    }

    // Windows lists a network once for each saved profile and once more without one.
    private static IReadOnlyList<WifiNetwork> Merge(WLAN_AVAILABLE_NETWORK[] found) =>
    [
        .. found
            .Where(n => n.Ssid.Length > 0) // hidden networks have no name to show
            .GroupBy(n => Convert.ToHexString(SsidOf(n.Ssid)))
            .Select(group =>
            {
                var best = group.OrderByDescending(n => n.Flags & NetworkIsConnected)
                    .ThenByDescending(n => n.Flags & NetworkHasProfile)
                    .ThenByDescending(n => n.SignalQuality).First();
                byte[] ssid = SsidOf(best.Ssid);
                return new WifiNetwork(Encoding.UTF8.GetString(ssid), ssid, group.Max(n => n.SignalQuality),
                    best.AuthAlgorithm, best.CipherAlgorithm,
                    best.ProfileName.Length > 0 ? best.ProfileName : null,
                    (best.Flags & NetworkIsConnected) != 0);
            }),
    ];

    private static byte[] SsidOf(DOT11_SSID ssid) => ssid.Bytes[..Math.Clamp(ssid.Length, 0, 32)];

    // PSK mismatch, and the two ways a key exchange times out.
    private static bool IsPasswordError(uint reason) => reason is 0x48014 or 0x48004 or 0x48005;

    private static string Describe(uint reason)
    {
        var text = new StringBuilder(512);
        return WlanReasonCodeToString(reason, text.Capacity, text, IntPtr.Zero) == Success && text.Length > 0
            ? text.ToString().Trim().TrimEnd('.') + "."
            : "unknown reason.";
    }
}
