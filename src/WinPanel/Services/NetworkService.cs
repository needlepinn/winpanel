using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace WinPanel.Services;

public enum NetworkKind { Offline, Wifi, Ethernet, Other }

public sealed record NetworkStatus(NetworkKind Kind, string Name);

public static class NetworkService
{
    private static readonly NetworkStatus Offline = new(NetworkKind.Offline, "Not connected");

    /// <summary>Describes the interface that Windows routes internet traffic through.</summary>
    public static NetworkStatus Read()
    {
        // Looks up the local routing table only; no traffic is sent. 1.1.1.1 stands for "the internet".
        if (GetBestInterface(0x01010101, out int index) != 0) return Offline;
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up
                    || !nic.Supports(NetworkInterfaceComponent.IPv4)
                    || nic.GetIPProperties().GetIPv4Properties()?.Index != index) continue;
                return nic.NetworkInterfaceType switch
                {
                    NetworkInterfaceType.Loopback => Offline,
                    NetworkInterfaceType.Wireless80211 => new(NetworkKind.Wifi, nic.Name),
                    NetworkInterfaceType.Ethernet => new(NetworkKind.Ethernet, nic.Name),
                    _ => new(NetworkKind.Other, nic.Name),
                };
            }
        }
        catch (NetworkInformationException)
        {
            // Adapters can disappear while they are being listed; the next refresh corrects it.
        }
        return Offline;
    }

    [DllImport("iphlpapi.dll")]
    private static extern int GetBestInterface(uint destinationAddress, out int interfaceIndex);
}
