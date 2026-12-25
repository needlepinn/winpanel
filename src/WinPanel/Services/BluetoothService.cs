using System.Runtime.InteropServices;

namespace WinPanel.Services;

/// <summary>Finds connected Bluetooth devices, both classic and low energy, in the Windows device list.</summary>
public static class BluetoothService
{
    private static readonly DEVPROPKEY FriendlyName = new("a45c254e-df1c-4efd-8020-67d146a850e0", 14);
    private static readonly DEVPROPKEY IsConnected = new("83da6326-97a6-4088-9453-a1923f573b29", 15);

    public static IReadOnlyList<string> ReadConnectedNames()
    {
        var names = new List<string>();
        foreach (string enumerator in new[] { "BTHENUM", "BTHLE" })
        {
            foreach (string id in DeviceIds(enumerator))
            {
                // Each device also lists its services; only DEV_ entries are the device itself.
                if (!id.Contains(@"\DEV_", StringComparison.OrdinalIgnoreCase)) continue;
                if (CM_Locate_DevNode(out uint device, id, 0) != 0) continue;
                if (Property(device, IsConnected) is not [not 0, ..]) continue;
                if (Property(device, FriendlyName) is not { } name) continue;
                names.Add(MemoryMarshal.Cast<byte, char>(name).TrimEnd('\0').ToString());
            }
        }
        // A device that uses both kinds of Bluetooth is listed twice.
        return [.. names.Where(n => n.Length > 0).Distinct()];
    }

    private static string[] DeviceIds(string enumerator)
    {
        const uint byEnumerator = 0x1, present = 0x100;
        if (CM_Get_Device_ID_List_Size(out uint length, enumerator, byEnumerator | present) != 0) return [];
        var buffer = new char[length];
        if (CM_Get_Device_ID_List(enumerator, buffer, length, byEnumerator | present) != 0) return [];
        return new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }

    private static byte[]? Property(uint device, DEVPROPKEY key)
    {
        var buffer = new byte[1024];
        uint size = (uint)buffer.Length;
        return CM_Get_DevNode_Property(device, in key, out _, buffer, ref size, 0) == 0 ? buffer[..(int)size] : null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct DEVPROPKEY(string category, uint id)
    {
        private readonly Guid _category = new(category);
        private readonly uint _id = id;
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, EntryPoint = "CM_Get_Device_ID_List_SizeW")]
    private static extern int CM_Get_Device_ID_List_Size(out uint length, string filter, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, EntryPoint = "CM_Get_Device_ID_ListW")]
    private static extern int CM_Get_Device_ID_List(string filter, [Out] char[] buffer, uint length, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, EntryPoint = "CM_Locate_DevNodeW")]
    private static extern int CM_Locate_DevNode(out uint device, string id, uint flags);

    [DllImport("cfgmgr32.dll", EntryPoint = "CM_Get_DevNode_PropertyW")]
    private static extern int CM_Get_DevNode_Property(uint device, in DEVPROPKEY key, out uint type,
        [Out] byte[] buffer, ref uint size, uint flags);
}
