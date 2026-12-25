using System.ComponentModel;
using System.Runtime.InteropServices;
using static WinPanel.Wifi.WlanNative;

namespace WinPanel.Wifi;

/// <summary>An open connection to the Windows WLAN service for the first Wi-Fi adapter.</summary>
internal sealed class WlanSession : IDisposable
{
    private readonly IntPtr _handle;
    private readonly Guid _adapter;
    private NotificationCallback? _callback; // keeps the delegate alive while Windows can call it

    private WlanSession(IntPtr handle, Guid adapter)
    {
        _handle = handle;
        _adapter = adapter;
    }

    /// <summary>Returns null when the PC has no Wi-Fi adapter or its service isn't running.</summary>
    public static WlanSession? Open()
    {
        if (WlanOpenHandle(2, IntPtr.Zero, out _, out IntPtr handle) != Success) return null;
        if (WlanEnumInterfaces(handle, IntPtr.Zero, out IntPtr list) == Success)
        {
            try
            {
                if (Marshal.ReadInt32(list) > 0)
                    return new WlanSession(handle, Marshal.PtrToStructure<WLAN_INTERFACE_INFO>(list + 8).InterfaceGuid);
            }
            finally { WlanFreeMemory(list); }
        }
        WlanCloseHandle(handle, IntPtr.Zero);
        return null;
    }

    public int GetNetworks(out WLAN_AVAILABLE_NETWORK[] networks)
    {
        networks = [];
        int result = WlanGetAvailableNetworkList(_handle, in _adapter, 0, IntPtr.Zero, out IntPtr list);
        if (result != Success) return result;
        try
        {
            int size = Marshal.SizeOf<WLAN_AVAILABLE_NETWORK>();
            networks = [.. Enumerable.Range(0, Marshal.ReadInt32(list))
                .Select(i => Marshal.PtrToStructure<WLAN_AVAILABLE_NETWORK>(list + 8 + i * size))];
        }
        finally { WlanFreeMemory(list); }
        return Success;
    }

    /// <summary>Reports connection events. The callback runs on a Windows thread.</summary>
    public void Listen(Action<int, WLAN_CONNECTION_NOTIFICATION_DATA?> onEvent)
    {
        _callback = (ref WLAN_NOTIFICATION_DATA data, IntPtr _) =>
        {
            bool aboutConnection = data.Code is ConnectionComplete or ConnectionAttemptFailed
                && data.DataSize >= Marshal.SizeOf<WLAN_CONNECTION_NOTIFICATION_DATA>();
            onEvent(data.Code, aboutConnection
                ? Marshal.PtrToStructure<WLAN_CONNECTION_NOTIFICATION_DATA>(data.Data) : null);
        };
        Check(WlanRegisterNotification(_handle, SourceConnectionManager, false, _callback,
            IntPtr.Zero, IntPtr.Zero, out _));
    }

    public int Scan() => WlanScan(_handle, in _adapter, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);

    public void Connect(string profile)
    {
        var parameters = new WLAN_CONNECTION_PARAMETERS { Profile = profile, BssType = 1 };
        Check(WlanConnect(_handle, in _adapter, in parameters, IntPtr.Zero));
    }

    public void Disconnect() => Check(WlanDisconnect(_handle, in _adapter, IntPtr.Zero));

    /// <summary>Returns the saved network's settings with its password still encrypted, or null.</summary>
    public string? GetProfile(string name)
    {
        int flags = 0;
        int result = WlanGetProfile(_handle, in _adapter, name, IntPtr.Zero, out IntPtr xml, ref flags, out _);
        if (result == NotFound) return null;
        Check(result);
        try { return Marshal.PtrToStringUni(xml); }
        finally { WlanFreeMemory(xml); }
    }

    public void SetProfile(string xml) =>
        Check(WlanSetProfile(_handle, in _adapter, 0, xml, null, true, IntPtr.Zero, out _));

    public void DeleteProfile(string name) => Check(WlanDeleteProfile(_handle, in _adapter, name, IntPtr.Zero));

    private static void Check(int result)
    {
        if (result != Success) throw new Win32Exception(result);
    }

    public void Dispose()
    {
        // Unregistering waits for a running callback, so none can arrive after this.
        if (_callback is not null)
            WlanRegisterNotification(_handle, SourceNone, false, null, IntPtr.Zero, IntPtr.Zero, out _);
        WlanCloseHandle(_handle, IntPtr.Zero);
        GC.KeepAlive(_callback);
    }
}
