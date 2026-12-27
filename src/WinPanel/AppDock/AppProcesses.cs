using System.Runtime.InteropServices;

namespace WinPanel.AppDock;

/// <summary>Finds and ends the programs behind windows, the way Task Manager does.</summary>
internal static class AppProcesses
{
    private const uint Terminate = 1;

    /// <summary>The programs that can be ended without harm to Windows or the panel.</summary>
    public static IReadOnlyList<uint> Of(IEnumerable<IntPtr> windows)
    {
        GetWindowThreadProcessId(GetShellWindow(), out uint desktop); // Explorer also draws the desktop and the taskbar
        return windows.Select(Find).Distinct().Where(id => id != 0 && id != desktop && id != Environment.ProcessId).ToList();
    }

    /// <summary>Windows says no for programs that run as administrator.</summary>
    public static bool CanEnd(uint id)
    {
        IntPtr process = OpenProcess(Terminate, false, id);
        if (process == IntPtr.Zero) return false;
        CloseHandle(process);
        return true;
    }

    /// <summary>Ends it right away. It can't save anything first.</summary>
    public static void End(uint id)
    {
        IntPtr process = OpenProcess(Terminate, false, id);
        if (process == IntPtr.Zero) return; // it closed by itself
        TerminateProcess(process, 1);
        CloseHandle(process);
    }

    // Windows puts Store apps inside a window of its own program, which all of them share.
    private static uint Find(IntPtr window)
    {
        GetWindowThreadProcessId(window, out uint host);
        if (AppWindows.ClassName(window) != "ApplicationFrameWindow") return host;
        uint app = 0;
        EnumChildWindows(window, (child, _) =>
        {
            GetWindowThreadProcessId(child, out uint id);
            if (id != host) app = id;
            return app == 0;
        }, IntPtr.Zero);
        return app;
    }

    private delegate bool WindowCallback(IntPtr window, IntPtr data);

    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr window, WindowCallback callback, IntPtr data);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint id);
    [DllImport("kernel32.dll")] private static extern bool TerminateProcess(IntPtr process, uint code);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
}
