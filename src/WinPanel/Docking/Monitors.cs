using System.Runtime.InteropServices;
using static WinPanel.Docking.DockingNative;

namespace WinPanel.Docking;

/// <param name="Name">The name Windows gives the display, such as \\.\DISPLAY1.</param>
/// <param name="Area">In pixels.</param>
public sealed record MonitorDetails(IntPtr Handle, string Name, bool IsMain, RECT Area);

/// <summary>Lists the displays that show the desktop.</summary>
public static class Monitors
{
    public static IReadOnlyList<MonitorDetails> List()
    {
        var found = new List<MonitorDetails>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (handle, _, _, _) =>
        {
            var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            const uint primary = 1;
            if (GetMonitorInfo(handle, ref info))
                found.Add(new MonitorDetails(handle, info.szDevice, (info.dwFlags & primary) != 0, info.rcMonitor));
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static MonitorDetails? Find(string name) => List().FirstOrDefault(m => m.Name == name);

    public static MonitorDetails? AtPointer() => GetCursorPos(out var point)
        ? List().FirstOrDefault(m => point.X >= m.Area.Left && point.X < m.Area.Right && point.Y >= m.Area.Top && point.Y < m.Area.Bottom)
        : null;

    private delegate bool MonitorCallback(IntPtr monitor, IntPtr dc, IntPtr area, IntPtr data);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT point);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorCallback callback, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFOEX info);
}
