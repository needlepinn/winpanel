using System.Runtime.InteropServices;
using System.Text;
using WinPanel.Docking;

namespace WinPanel.AppDock;

/// <summary>Lists and controls the windows that Alt+Tab shows on the current desktop.</summary>
public static class AppWindows
{
    /// <summary>The one used last comes first.</summary>
    public static List<IntPtr> List()
    {
        var found = new List<IntPtr>();
        EnumWindows((window, _) =>
        {
            if (IsAppWindow(window)) found.Add(window);
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static bool IsAppWindow(IntPtr window)
    {
        const int extendedStyle = -20, owner = 4, cloaked = 14;
        const long toolWindow = 0x80, appWindow = 0x40000, noActivate = 0x08000000;
        if (!IsWindowVisible(window) || GetWindowTextLength(window) == 0) return false;
        long style = GetWindowLongPtr(window, extendedStyle).ToInt64();
        if ((style & appWindow) == 0 && ((style & (toolWindow | noActivate)) != 0 || GetWindow(window, owner) != IntPtr.Zero)) return false;
        // Windows on other desktops and suspended Store apps are cloaked.
        return DwmGetWindowAttribute(window, cloaked, out int reason, sizeof(int)) != 0 || reason == 0;
    }

    public static string Title(IntPtr window)
    {
        var text = new StringBuilder(GetWindowTextLength(window) + 1);
        GetWindowText(window, text, text.Capacity);
        return text.ToString();
    }

    public static bool IsMinimized(IntPtr window) => IsIconic(window);

    public static IntPtr Foreground() => GetForegroundWindow();

    /// <summary>The window that a dialog belongs to, or the window itself.</summary>
    public static IntPtr Owner(IntPtr window)
    {
        // Windows can look for this itself, but then it misses the dialogs of some apps.
        const uint root = 2, owner = 4;
        for (IntPtr next = GetAncestor(window, root); next != IntPtr.Zero; next = GetWindow(window, owner)) window = next;
        return window;
    }

    /// <summary>The dialog of a window that was used last, or the window itself.</summary>
    public static IntPtr LastPopup(IntPtr window) => GetLastActivePopup(window) is var popup && IsWindowVisible(popup) ? popup : window;

    /// <summary>The display with the window that people are using, or null when they use the desktop.</summary>
    public static MonitorDetails? Display()
    {
        IntPtr front = Foreground();
        return front == IntPtr.Zero || IsDesktop(front) ? null : Monitors.List().FirstOrDefault(m => m.Handle == Monitors.Of(front));
    }

    public static bool IsDesktop(IntPtr window) => ClassName(window) is "Progman" or "WorkerW";

    public static string ClassName(IntPtr window)
    {
        var name = new StringBuilder(64);
        GetClassName(window, name, name.Capacity);
        return name.ToString();
    }

    public static void Activate(IntPtr window)
    {
        const int restore = 9;
        if (IsIconic(window)) ShowWindowAsync(window, restore);
        SetForegroundWindow(window);
    }

    public static void Minimize(IntPtr window)
    {
        const int minimize = 6;
        ShowWindowAsync(window, minimize);
    }

    /// <summary>Asks the app to close the window. It can still ask to save something.</summary>
    public static void Close(IntPtr window)
    {
        const int close = 0x10;
        PostMessage(window, close, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>The program that a window belongs to, and the AppUserModelID it has if it came from the Store.</summary>
    public static (string? Path, string? AppId) Program(IntPtr window)
    {
        const uint queryLimited = 0x1000;
        GetWindowThreadProcessId(window, out uint id);
        IntPtr process = OpenProcess(queryLimited, false, id);
        if (process == IntPtr.Zero) return (null, null);
        try
        {
            var text = new StringBuilder(1024);
            int length = text.Capacity;
            string? path = QueryFullProcessImageName(process, 0, text, ref length) ? text.ToString() : null;
            length = text.Capacity;
            return (path, GetApplicationUserModelId(process, ref length, text) == 0 ? text.ToString() : null);
        }
        finally { CloseHandle(process); }
    }

    /// <summary>The AppUserModelID that an app gave its window. Store apps and web apps always have one.</summary>
    public static string? AppId(IntPtr window)
    {
        Guid type = typeof(IPropertyStore).GUID;
        if (SHGetPropertyStoreForWindow(window, ref type, out var store) != 0) return null;
        var key = new PROPERTYKEY { Set = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 5 };
        var value = new PROPVARIANT();
        try
        {
            const ushort text = 31;
            return store.GetValue(ref key, out value) == 0 && value.Type == text ? Marshal.PtrToStringUni(value.Value) : null;
        }
        finally
        {
            PropVariantClear(ref value);
            Marshal.ReleaseComObject(store);
        }
    }

    private delegate bool WindowCallback(IntPtr window, IntPtr data);

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct PROPERTYKEY { public Guid Set; public int Id; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROPVARIANT { public ushort Type, A, B, C; public IntPtr Value, More; }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        void GetCount(out uint count);
        void GetAt(uint index, out PROPERTYKEY key);
        [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT value);
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetPropertyStoreForWindow(IntPtr window, ref Guid type, out IPropertyStore store);
    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PROPVARIANT value);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint id);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")]
    private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int length);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetApplicationUserModelId(IntPtr process, ref int length, StringBuilder id);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, IntPtr data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint kind);
    [DllImport("user32.dll")] private static extern IntPtr GetLastActivePopup(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetClassNameW")]
    private static extern int GetClassName(IntPtr window, StringBuilder name, int length);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint relation);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    private static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", EntryPoint = "GetWindowTextLengthW")] private static extern int GetWindowTextLength(IntPtr window);
    [DllImport("user32.dll", EntryPoint = "GetWindowTextW", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr window, StringBuilder text, int length);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);
}
