using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Networking.Connectivity;
using Windows.Networking.NetworkOperators;

namespace WinPanel.Services;

/// <param name="Name">The network name that other devices see.</param>
public sealed record HotspotStatus(bool IsOn, int Devices, string Name);

/// <summary>Shares the internet connection through the Windows mobile hotspot.</summary>
public static class HotspotService
{
    /// <summary>Returns null when Windows can't share a connection now, for example without internet.</summary>
    public static HotspotStatus? Read()
    {
        try
        {
            return GetManager() is { } manager
                ? new HotspotStatus(manager.TetheringOperationalState == TetheringOperationalState.On,
                    (int)manager.ClientCount, manager.GetCurrentAccessPointConfiguration().Ssid)
                : null;
        }
        catch (Exception e) when (IsExpected(e))
        {
            Debug.WriteLine($"Hotspot: {e.Message}");
            return null;
        }
    }

    /// <summary>Returns what went wrong, or null after success.</summary>
    public static async Task<string?> SetAsync(bool on)
    {
        string failed = on ? "Couldn't Turn On" : "Couldn't Turn Off";
        try
        {
            if (GetManager() is not { } manager) return failed;
            var result = on ? await manager.StartTetheringAsync() : await manager.StopTetheringAsync();
            return result.Status switch
            {
                TetheringOperationStatus.Success => null,
                TetheringOperationStatus.WiFiDeviceOff => "Turn On Wi-Fi First",
                _ => failed,
            };
        }
        catch (Exception e) when (IsExpected(e))
        {
            Debug.WriteLine($"Hotspot: {e.Message}");
            return failed;
        }
    }

    private static NetworkOperatorTetheringManager? GetManager() =>
        NetworkInformation.GetInternetConnectionProfile() is { } profile
        && NetworkOperatorTetheringManager.GetTetheringCapabilityFromConnectionProfile(profile) == TetheringCapability.Enabled
            ? NetworkOperatorTetheringManager.CreateFromConnectionProfile(profile) : null;

    private static bool IsExpected(Exception e) =>
        e is COMException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or NotImplementedException;
}
