using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WinPanel.Tray;

/// <summary>
/// Hears what apps tell the taskbar about their icons. Windows has no API for that, so this does what other
/// replacement bars do: it makes a window with the taskbar's class name in front of the real one, and passes every
/// message on. The real taskbar keeps working. Closing the window undoes all of it.
/// It has its own thread, so that a busy panel never makes other apps wait.
/// </summary>
public sealed class TrayListener : IDisposable
{
    private const string TaskbarClass = "Shell_TrayWnd";
    private const int WM_CLOSE = 0x10, WM_DESTROY = 0x2, WM_COPYDATA = 0x4A, WM_TIMER = 0x113, WM_USER = 0x400;
    private const uint NoMoveSizeOrFocus = 0x1 | 0x2 | 0x10;

    private readonly Action<TrayMessage> _received;
    private readonly WindowProcedure _procedure; // kept here, because Windows holds a pointer to it
    private readonly ManualResetEventSlim _ready = new();
    private readonly Thread _thread;
    private readonly Dictionary<(IntPtr Window, uint Id), int> _refusals = [];
    private IntPtr _window;
    private IntPtr _taskbar;

    /// <param name="received">Called on another thread.</param>
    public TrayListener(Action<TrayMessage> received)
    {
        _received = received;
        _procedure = WndProc;
        _thread = new Thread(Run) { IsBackground = true, Name = "Tray icons" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _ready.Wait();
    }

    /// <summary>Asks running apps to add their icons again, as Windows does when the taskbar restarts.</summary>
    public static void AskForIcons()
    {
        uint created = RegisterWindowMessage("TaskbarCreated");
        var own = Process.GetCurrentProcess().Id;
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out uint process);
            if (process != own) PostMessage(window, created, IntPtr.Zero, IntPtr.Zero);
            return true;
        }, IntPtr.Zero);
    }

    private void Run()
    {
        IntPtr module = GetModuleHandle(null);
        try
        {
            var details = new WNDCLASS { Procedure = _procedure, Instance = module, ClassName = TaskbarClass };
            RegisterClass(ref details);
            const uint toolWindow = 0x80, topmost = 0x8, noActivate = 0x08000000, popup = 0x80000000;
            _window = CreateWindowEx(toolWindow | topmost | noActivate, TaskbarClass, "", popup, 0, 0, 0, 0,
                IntPtr.Zero, IntPtr.Zero, module, IntPtr.Zero);
            if (_window != IntPtr.Zero)
            {
                StayInFront();
                SetTimer(_window, new IntPtr(1), 250, IntPtr.Zero);
            }
        }
        finally { _ready.Set(); }
        if (_window == IntPtr.Zero) return;

        while (GetMessage(out var message, IntPtr.Zero, 0, 0) > 0) DispatchMessage(ref message);
        UnregisterClass(TaskbarClass, module);
    }

    // Apps send to the first window with this class name, and the taskbar moves itself to the front now and then.
    private void StayInFront()
    {
        if (FindWindow(TaskbarClass, null) != _window) SetWindowPos(_window, new IntPtr(-1), 0, 0, 0, 0, NoMoveSizeOrFocus);
    }

    private IntPtr WndProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam)
    {
        switch (message)
        {
            case WM_TIMER:
                StayInFront();
                return IntPtr.Zero;
            case WM_CLOSE:
                DestroyWindow(window);
                return IntPtr.Zero;
            case WM_DESTROY:
                PostQuitMessage(0);
                return IntPtr.Zero;
            case WM_COPYDATA:
                return OnData(message, wParam, lParam);
            case >= WM_USER:
                return PassOn(message, wParam, lParam);
            default:
                return DefWindowProc(window, message, wParam, lParam);
        }
    }

    private IntPtr OnData(uint message, IntPtr wParam, IntPtr lParam)
    {
        const int aboutAnAppBar = 0, aboutAnIcon = 1;
        var data = Marshal.PtrToStructure<COPYDATA>(lParam);
        if (data.Kind == aboutAnAppBar) return PassOnAppBar(message, wParam, data);

        TrayMessage? icon = null;
        try
        {
            if (data.Kind == aboutAnIcon) icon = TrayMessages.Read(data.Data, data.Size);
            if (icon is not null) _received(icon);
        }
        catch (Exception e) when (e is ArgumentException or ExternalException) { } // not what we know; still pass it on

        IntPtr result = PassOn(message, wParam, lParam);
        // Asked to add its icon again, an app would hear that it failed, because the taskbar still has it.
        bool mustAddAgain = icon is not null && MustAddAgain(icon);
        if (icon?.Action == TrayAction.Add) return new IntPtr(1);
        return mustAddAgain ? IntPtr.Zero : result;
    }

    /// <summary>
    /// Some apps, such as Windows Security, only add their icon again after a change to it fails. Without that, there is
    /// no telling where their clicks go, because a change doesn't mention it.
    /// </summary>
    private bool MustAddAgain(TrayMessage icon)
    {
        const int maxRefusals = 3; // not every app adds its icon again
        var key = (icon.Window, icon.Id);
        if (icon.Action == TrayAction.Remove) _refusals.Remove(key);
        else if (icon.Action == TrayAction.Add || icon.Callback is not null) _refusals[key] = maxRefusals;
        if (icon.Action != TrayAction.Change) return false;

        int refusals = _refusals.GetValueOrDefault(key);
        if (refusals >= maxRefusals) return false;
        _refusals[key] = refusals + 1;
        return true;
    }

    private IntPtr PassOnAppBar(uint message, IntPtr wParam, COPYDATA data)
    {
        if (!IsWindow(_taskbar)) _taskbar = FindTaskbar();
        return AppBarRelay.Send(data.Data, data.Size, _taskbar, request =>
        {
            var changed = data with { Data = request };
            IntPtr memory = Marshal.AllocHGlobal(Marshal.SizeOf<COPYDATA>());
            try
            {
                Marshal.StructureToPtr(changed, memory, false);
                return PassOn(message, wParam, memory);
            }
            finally { Marshal.FreeHGlobal(memory); }
        });
    }

    private IntPtr PassOn(uint message, IntPtr wParam, IntPtr lParam)
    {
        if (!IsWindow(_taskbar)) _taskbar = FindTaskbar(); // Explorer can restart
        if (_taskbar == IntPtr.Zero) return IntPtr.Zero;
        const uint abortIfHung = 0x2;
        SendMessageTimeout(_taskbar, message, wParam, lParam, abortIfHung, 3000, out IntPtr result);
        return result;
    }

    private IntPtr FindTaskbar()
    {
        IntPtr found = IntPtr.Zero;
        do found = FindWindowEx(IntPtr.Zero, found, TaskbarClass, null);
        while (found == _window && found != IntPtr.Zero);
        return found;
    }

    public void Dispose()
    {
        if (_window != IntPtr.Zero) PostMessage(_window, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        _thread.Join(1000);
    }

    private delegate IntPtr WindowProcedure(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    private delegate bool WindowCallback(IntPtr window, IntPtr data);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASS
    {
        public uint Style;
        public WindowProcedure Procedure;
        public int ClassExtra, WindowExtra;
        public IntPtr Instance, Icon, Cursor, Background;
        public string? MenuName;
        public string ClassName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct COPYDATA { public nint Kind; public int Size; public IntPtr Data; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG { public IntPtr Window; public uint Message; public IntPtr WParam, LParam; public uint Time; public int X, Y; }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetModuleHandleW")]
    private static extern IntPtr GetModuleHandle(string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "RegisterClassW")]
    private static extern ushort RegisterClass(ref WNDCLASS details);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "UnregisterClassW")]
    private static extern bool UnregisterClass(string name, IntPtr module);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateWindowExW")]
    private static extern IntPtr CreateWindowEx(uint extendedStyle, string className, string title, uint style,
        int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr module, IntPtr data);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern void PostQuitMessage(int code);
    [DllImport("user32.dll", EntryPoint = "DefWindowProcW")]
    private static extern IntPtr DefWindowProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", EntryPoint = "GetMessageW")]
    private static extern int GetMessage(out MSG message, IntPtr window, uint first, uint last);
    [DllImport("user32.dll", EntryPoint = "DispatchMessageW")] private static extern IntPtr DispatchMessage(ref MSG message);
    [DllImport("user32.dll")] private static extern IntPtr SetTimer(IntPtr window, IntPtr id, uint milliseconds, IntPtr callback);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "FindWindowW")]
    private static extern IntPtr FindWindow(string className, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "FindWindowExW")]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? title);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr wParam, IntPtr lParam,
        uint flags, uint milliseconds, out IntPtr result);
    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "RegisterWindowMessageW")]
    private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, IntPtr data);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
}
