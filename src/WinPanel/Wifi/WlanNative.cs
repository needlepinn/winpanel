using System.Runtime.InteropServices;

namespace WinPanel.Wifi;

/// <summary>The parts of the Windows WLAN API that the panel uses.</summary>
internal static class WlanNative
{
    public const int Success = 0, AccessDenied = 5, NotFound = 1168;
    public const int RadioIsOff = unchecked((int)0x80342002);

    public const int SourceNone = 0, SourceConnectionManager = 8;
    public const int ScanComplete = 7, ScanFailed = 8, ConnectionComplete = 10, ConnectionAttemptFailed = 11,
        Disconnected = 21;

    public const int NetworkIsConnected = 1, NetworkHasProfile = 2;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct WLAN_INTERFACE_INFO
    {
        public Guid InterfaceGuid;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Description;
        public int State;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DOT11_SSID
    {
        public int Length;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] Bytes;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct WLAN_AVAILABLE_NETWORK
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string ProfileName;
        public DOT11_SSID Ssid;
        public int BssType;
        public int NumberOfBssids;
        public int IsConnectable;
        public int NotConnectableReason;
        public int NumberOfPhyTypes;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)] public int[] PhyTypes;
        public int MorePhyTypes;
        public int SignalQuality;
        public int SecurityEnabled;
        public int AuthAlgorithm;
        public int CipherAlgorithm;
        public int Flags;
        public int Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct WLAN_NOTIFICATION_DATA
    {
        public int Source;
        public int Code;
        public Guid InterfaceGuid;
        public int DataSize;
        public IntPtr Data;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct WLAN_CONNECTION_NOTIFICATION_DATA
    {
        public int ConnectionMode;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string ProfileName;
        public DOT11_SSID Ssid;
        public int BssType;
        public int SecurityEnabled;
        public uint ReasonCode;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct WLAN_CONNECTION_PARAMETERS
    {
        public int ConnectionMode;
        public string Profile;
        public IntPtr Ssid;
        public IntPtr DesiredBssids;
        public int BssType;
        public int Flags;
    }

    public delegate void NotificationCallback(ref WLAN_NOTIFICATION_DATA data, IntPtr context);

    [DllImport("wlanapi.dll")]
    public static extern int WlanOpenHandle(int clientVersion, IntPtr reserved, out int version, out IntPtr handle);

    [DllImport("wlanapi.dll")]
    public static extern int WlanCloseHandle(IntPtr handle, IntPtr reserved);

    [DllImport("wlanapi.dll")]
    public static extern void WlanFreeMemory(IntPtr memory);

    [DllImport("wlanapi.dll")]
    public static extern int WlanEnumInterfaces(IntPtr handle, IntPtr reserved, out IntPtr list);

    [DllImport("wlanapi.dll")]
    public static extern int WlanGetAvailableNetworkList(
        IntPtr handle, in Guid adapter, int flags, IntPtr reserved, out IntPtr list);

    [DllImport("wlanapi.dll")]
    public static extern int WlanScan(IntPtr handle, in Guid adapter, IntPtr ssid, IntPtr data, IntPtr reserved);

    [DllImport("wlanapi.dll")]
    public static extern int WlanConnect(
        IntPtr handle, in Guid adapter, in WLAN_CONNECTION_PARAMETERS parameters, IntPtr reserved);

    [DllImport("wlanapi.dll")]
    public static extern int WlanDisconnect(IntPtr handle, in Guid adapter, IntPtr reserved);

    [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)]
    public static extern int WlanGetProfile(IntPtr handle, in Guid adapter, string name, IntPtr reserved,
        out IntPtr xml, ref int flags, out int access);

    [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)]
    public static extern int WlanSetProfile(IntPtr handle, in Guid adapter, int flags, string xml,
        string? security, bool overwrite, IntPtr reserved, out uint reasonCode);

    [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)]
    public static extern int WlanDeleteProfile(IntPtr handle, in Guid adapter, string name, IntPtr reserved);

    [DllImport("wlanapi.dll")]
    public static extern int WlanRegisterNotification(IntPtr handle, int source, bool ignoreDuplicate,
        NotificationCallback? callback, IntPtr context, IntPtr reserved, out int previousSource);

    [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)]
    public static extern int WlanReasonCodeToString(
        uint reasonCode, int length, System.Text.StringBuilder text, IntPtr reserved);
}
