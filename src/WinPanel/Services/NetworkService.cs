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

    /// <summary>Returns the name of the connected Wi-Fi network, or null when there is none.</summary>
    public static string? ReadWifiName()
    {
        // The Wi-Fi API would need location permission to tell the name. Windows' own list of
        // networks doesn't, and it names a Wi-Fi network after its SSID.
        try
        {
            var wifiAdapters = NetworkInterface.GetAllNetworkInterfaces()
                .Where(nic => nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211
                    && nic.OperationalStatus == OperationalStatus.Up)
                .Select(nic => Guid.Parse(nic.Id)).ToHashSet();
            if (wifiAdapters.Count == 0) return null;

            var listManager = new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B");
            dynamic manager = Activator.CreateInstance(Type.GetTypeFromCLSID(listManager, true)!)!;
            foreach (object item in (System.Collections.IEnumerable)manager.GetNetworkConnections())
            {
                var connection = (INetworkConnection)item;
                if (connection.IsConnected && wifiAdapters.Contains(connection.GetAdapterId()))
                    return ((dynamic)connection.GetNetwork()).GetName();
            }
        }
        catch (Exception e) when (e is COMException or NetworkInformationException)
        {
            // The connection can go away while it is being read; the next refresh corrects it.
        }
        return null;
    }

    // Every method up to the last one used must be declared, in this order.
    [ComImport, Guid("DCB00005-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface INetworkConnection
    {
        [return: MarshalAs(UnmanagedType.IDispatch)] object GetNetwork();
        bool IsConnectedToInternet { [return: MarshalAs(UnmanagedType.VariantBool)] get; }
        bool IsConnected { [return: MarshalAs(UnmanagedType.VariantBool)] get; }
        int GetConnectivity();
        Guid GetConnectionId();
        Guid GetAdapterId();
    }

    [DllImport("iphlpapi.dll")]
    private static extern int GetBestInterface(uint destinationAddress, out int interfaceIndex);
}
