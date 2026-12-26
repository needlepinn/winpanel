using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WinPanel.Overview;

/// <summary>A window that Alt+Tab would show, on the current desktop.</summary>
public sealed record OpenWindow(IntPtr Handle, string Title, ImageSource? Icon, bool IsMinimized)
{
    public static List<OpenWindow> List()
    {
        var found = new List<OpenWindow>();
        EnumWindows((handle, _) =>
        {
            if (IsAppWindow(handle)) found.Add(new OpenWindow(handle, ReadTitle(handle), LoadIcon(handle), IsIconic(handle)));
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public void Activate()
    {
        const int restore = 9;
        if (IsIconic(Handle)) ShowWindow(Handle, restore);
        SetForegroundWindow(Handle);
    }

    /// <summary>Asks the app to close the window. It can still ask to save something.</summary>
    public void Close()
    {
        const int close = 0x10;
        PostMessage(Handle, close, IntPtr.Zero, IntPtr.Zero);
    }

    public bool Exists => IsWindow(Handle) && IsWindowVisible(Handle);

    private static bool IsAppWindow(IntPtr handle)
    {
        const int extendedStyle = -20, owner = 4, cloaked = 14;
        const long toolWindow = 0x80, appWindow = 0x40000;
        if (!IsWindowVisible(handle) || GetWindowTextLength(handle) == 0) return false;
        long style = GetWindowLongPtr(handle, extendedStyle).ToInt64();
        if ((style & toolWindow) != 0) return false;
        if (GetWindow(handle, owner) != IntPtr.Zero && (style & appWindow) == 0) return false;
        // Windows on other desktops and suspended Store apps are cloaked.
        return DwmGetWindowAttribute(handle, cloaked, out int reason, sizeof(int)) != 0 || reason == 0;
    }

    private static string ReadTitle(IntPtr handle)
    {
        var text = new StringBuilder(GetWindowTextLength(handle) + 1);
        GetWindowText(handle, text, text.Capacity);
        return text.ToString();
    }

    private static ImageSource? LoadIcon(IntPtr handle)
    {
        const int getIcon = 0x7F, big = 1, small = 2, abortIfHung = 2, classIcon = -14;
        IntPtr icon = Ask(big);
        if (icon == IntPtr.Zero) icon = GetClassLongPtr(handle, classIcon);
        if (icon == IntPtr.Zero) icon = Ask(small);
        if (icon == IntPtr.Zero) return null;
        try
        {
            var image = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is COMException or ArgumentException) { return null; } // the window just closed

        // An app that hangs must not hang the overview.
        IntPtr Ask(int size)
        {
            SendMessageTimeout(handle, getIcon, new IntPtr(size), IntPtr.Zero, abortIfHung, 50, out IntPtr result);
            return result;
        }
    }

    private delegate bool WindowCallback(IntPtr handle, IntPtr data);

    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, IntPtr data);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int command);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint relation);
    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    private static extern bool PostMessage(IntPtr hWnd, int message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", EntryPoint = "GetWindowTextLengthW")] private static extern int GetWindowTextLength(IntPtr hWnd);
    [DllImport("user32.dll", EntryPoint = "GetWindowTextW", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int length);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);
    [DllImport("user32.dll", EntryPoint = "GetClassLongPtrW")] private static extern IntPtr GetClassLongPtr(IntPtr hWnd, int index);
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    private static extern IntPtr SendMessageTimeout(IntPtr hWnd, int message, IntPtr wParam, IntPtr lParam, int flags, int timeout, out IntPtr result);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hWnd, int attribute, out int value, int size);
}
