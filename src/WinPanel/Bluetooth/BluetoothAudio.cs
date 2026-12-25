using System.Runtime.InteropServices;
using static WinPanel.Services.CoreAudio;

namespace WinPanel.Bluetooth;

/// <summary>
/// Connects and disconnects paired headphones and speakers. Windows has no general call for this;
/// Bluetooth audio drivers accept a request through the sound device that belongs to the headphones.
/// </summary>
internal static class BluetoothAudio
{
    private const int Reconnect = 0, Disconnect = 1; // KSPROPERTY_BTAUDIO
    private static readonly Guid BtAudioProperties = new("7FA06C40-B8F6-4C7E-8556-E8C33A12E54D");

    /// <summary>Containers (physical devices) that have Bluetooth sound.</summary>
    public static IReadOnlySet<Guid> ReadContainers()
    {
        var containers = new HashSet<Guid>();
        ForEachBluetoothDevice((container, _, _) => containers.Add(container));
        return containers;
    }

    /// <summary>Asks the driver. It answers at once, and connecting itself takes a few seconds more.</summary>
    public static void Request(Guid container, bool connect) => ForEachBluetoothDevice((owner, enumerator, driverId) =>
    {
        if (owner != container || enumerator.GetDevice(driverId, out var driver) < 0) return;
        var controlId = typeof(IKsControl).GUID;
        if (driver.Activate(ref controlId, AnyContext, IntPtr.Zero, out object control) < 0) return;
        var property = new KSPROPERTY { Set = BtAudioProperties, Id = connect ? Reconnect : Disconnect, Flags = 1 };
        ((IKsControl)control).KsProperty(ref property, Marshal.SizeOf<KSPROPERTY>(), IntPtr.Zero, 0, out _);
    });

    private static void ForEachBluetoothDevice(Action<Guid, IMMDeviceEnumerator, string> action)
    {
        const int all = 2, activeOrUnplugged = 0x1 | 0x8;
        var enumerator = CreateEnumerator();
        if (enumerator.EnumAudioEndpoints(all, activeOrUnplugged, out var endpoints) < 0
            || endpoints.GetCount(out int count) < 0) return;
        for (int i = 0; i < count; i++)
        {
            if (endpoints.Item(i, out var endpoint) < 0) continue;
            if (DriverOf(endpoint) is not { } driverId
                || !driverId.Contains("bth", StringComparison.OrdinalIgnoreCase)) continue;
            if (ContainerOf(endpoint) is { } container) action(container, enumerator, driverId);
        }
    }

    // The sound device users see is wired to the driver's device, which takes the request.
    internal static string? DriverOf(IMMDevice endpoint)
    {
        var topologyId = typeof(IDeviceTopology).GUID;
        if (endpoint.Activate(ref topologyId, AnyContext, IntPtr.Zero, out object topology) < 0) return null;
        if (((IDeviceTopology)topology).GetConnector(0, out var connector) < 0) return null;
        return connector.GetDeviceIdConnectedTo(out string id) < 0 ? null : id;
    }

    internal static Guid? ContainerOf(IMMDevice endpoint)
    {
        var key = new PROPERTYKEY { Category = new Guid("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"), Id = 2 };
        if (endpoint.OpenPropertyStore(0, out var store) < 0 || store.GetValue(ref key, out var value) < 0) return null;
        const short guidType = 72; // VT_CLSID
        try { return value.Type == guidType ? Marshal.PtrToStructure<Guid>(value.Pointer) : null; }
        finally { PropVariantClear(ref value); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KSPROPERTY { public Guid Set; public int Id; public int Flags; }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PROPVARIANT value);

    // In each interface, every method up to the last one used must be declared, in this order.

    [ComImport, Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceTopology
    {
        [PreserveSig] int GetConnectorCount(out int count);
        [PreserveSig] int GetConnector(int index, out IConnector connector);
    }

    [ComImport, Guid("9C2C4058-23F5-41DE-877A-DF3AF236A09E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IConnector
    {
        [PreserveSig] int GetConnectorType(out int type);
        [PreserveSig] int GetDataFlow(out int flow);
        [PreserveSig] int ConnectTo(IConnector other);
        [PreserveSig] int Disconnect();
        [PreserveSig] int IsConnected([MarshalAs(UnmanagedType.Bool)] out bool connected);
        [PreserveSig] int GetConnectedTo(out IConnector other);
        [PreserveSig] int GetConnectorIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetDeviceIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("28F54685-06FD-11D2-B27A-00A0C9223196"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IKsControl
    {
        [PreserveSig] int KsProperty(ref KSPROPERTY property, int propertyLength, IntPtr data, int dataLength, out int returned);
    }
}
