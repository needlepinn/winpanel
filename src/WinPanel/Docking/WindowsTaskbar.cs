using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using static WinPanel.Docking.DockingNative;

namespace WinPanel.Docking;

/// <summary>
/// Hides and shows the Windows taskbar on every display. Windows has no official way to do this, so it turns on
/// "Automatically hide the taskbar", which frees the space, and then hides the taskbar's windows.
/// </summary>
internal static class WindowsTaskbar
{
    private const int ABM_GETSTATE = 4, ABM_SETSTATE = 10, AutoHide = 1;
    private const int SW_HIDE = 0, SW_SHOWNA = 8;

    /// <param name="stateFile">Keeps what the taskbar was like before, until it is shown again.</param>
    public static void Hide(string stateFile)
    {
        if (!File.Exists(stateFile))
        {
            if (Windows().Count == 0) return; // Explorer is not running
            Directory.CreateDirectory(Path.GetDirectoryName(stateFile)!);
            File.WriteAllText(stateFile, GetState().ToString());
        }
        int state = GetState();
        if ((state & AutoHide) == 0) SetState(state | AutoHide);
        foreach (IntPtr window in Windows()) ShowWindowAsync(window, SW_HIDE);
    }

    /// <summary>True if people can see the taskbar, or if it takes space.</summary>
    public static bool IsThere()
    {
        var windows = Windows();
        return windows.Any(IsWindowVisible) || (windows.Count > 0 && (GetState() & AutoHide) == 0);
    }

    /// <summary>Explorer hides it a moment later. Stops waiting if it takes unusually long.</summary>
    public static void WaitUntilHidden()
    {
        for (int i = 0; i < 50 && Windows().Any(IsWindowVisible); i++) Thread.Sleep(10);
    }

    /// <summary>Does nothing if the taskbar was not hidden, or was shown again already.</summary>
    public static void Show(string stateFile)
    {
        if (!File.Exists(stateFile)) return;
        var windows = Windows();
        if (windows.Count == 0) return; // keeps the file for the next start
        foreach (IntPtr window in windows) ShowWindowAsync(window, SW_SHOWNA);
        SetState(int.TryParse(File.ReadAllText(stateFile), out int before) ? before : 0);
        File.Delete(stateFile);
    }

    public static bool IsTaskbar(IntPtr window)
    {
        var name = new StringBuilder(64);
        GetClassName(window, name, name.Capacity);
        if (name.ToString() is not ("Shell_TrayWnd" or "Shell_SecondaryTrayWnd")) return false;
        // The panel's tray listener has a window of the same class.
        GetWindowThreadProcessId(window, out uint owner);
        GetWindowThreadProcessId(GetShellWindow(), out uint explorer);
        return owner == explorer && explorer != 0;
    }

    private static List<IntPtr> Windows()
    {
        var found = new List<IntPtr>();
        EnumWindows((window, _) =>
        {
            if (IsTaskbar(window)) found.Add(window);
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static int GetState()
    {
        var data = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>() };
        return (int)SHAppBarMessage(ABM_GETSTATE, ref data);
    }

    private static void SetState(int state)
    {
        var data = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), lParam = new IntPtr(state) };
        SHAppBarMessage(ABM_SETSTATE, ref data);
    }

    private delegate bool WindowCallback(IntPtr window, IntPtr data);

    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetClassNameW")]
    private static extern int GetClassName(IntPtr window, StringBuilder name, int size);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr window, int command);
}
