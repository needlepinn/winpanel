using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;
using static WinPanel.Docking.DockingNative;

namespace WinPanel.Docking;

/// <summary>
/// Knows which monitors a fullscreen app covers. Windows also tells docked windows about fullscreen apps, but not
/// about all of them, and not for every monitor.
/// </summary>
public sealed class FullscreenWatcher : IDisposable
{
    private readonly WinEventCallback _callback; // kept here, because Windows only has a pointer to it
    private readonly List<IntPtr> _hooks = [];
    private readonly DispatcherTimer _soon = new() { Interval = TimeSpan.FromMilliseconds(60) };
    private IntPtr _moves;
    private uint _movesOf;

    /// <summary>Raised when a window came to the front, moved or closed, so the answer may be different now.</summary>
    public event Action? Changed;

    public FullscreenWatcher()
    {
        _callback = OnEvent;
        _soon.Tick += (_, _) =>
        {
            _soon.Stop();
            Changed?.Invoke();
        };
        const uint foreground = 0x3, minimized = 0x16, restored = 0x17, destroyed = 0x8001, hidden = 0x8003,
            cloaked = 0x8017, uncloaked = 0x8018;
        foreach (var (first, last) in new[]
                 { (foreground, foreground), (minimized, restored), (destroyed, hidden), (cloaked, uncloaked) })
        {
            _hooks.Add(SetWinEventHook(first, last, IntPtr.Zero, _callback, 0, 0, 0));
        }
        FollowMoves(GetForegroundWindow());
    }

    private void OnEvent(IntPtr hook, uint kind, IntPtr window, int part, int child, uint thread, uint time)
    {
        const uint foreground = 0x3;
        if (part != 0 || child != 0 || window == IntPtr.Zero) return;
        if (kind == foreground) FollowMoves(window);
        CheckSoon();
    }

    public void CheckSoon()
    {
        if (!_soon.IsEnabled) _soon.Start();
    }

    // Windows reports every move of every window, so only listen to the app in front.
    private void FollowMoves(IntPtr window)
    {
        const uint moved = 0x800B;
        GetWindowThreadProcessId(window, out uint process);
        if (process == _movesOf || process == 0) return;
        if (_moves != IntPtr.Zero) UnhookWinEvent(_moves);
        _movesOf = process;
        _moves = SetWinEventHook(moved, moved, IntPtr.Zero, _callback, process, 0, 0);
    }

    /// <summary>True if the front window of a monitor covers all of it. A maximized window doesn't count.</summary>
    public static bool IsCovered(IntPtr monitor)
    {
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(monitor, ref info)) return false;
        bool isCovered = false;
        EnumWindows((window, _) =>
        {
            const int style = -16;
            const long passive = 0x20 | WS_EX_NOACTIVATE, topmost = 0x8; // overlays let clicks through
            const long maximized = 0x01000000, frame = 0x00C40000;
            if (!IsWindowVisible(window) || IsIconic(window) || IsCloaked(window)) return true;
            long extended = GetWindowLongPtr(window, GWL_EXSTYLE).ToInt64();
            if ((extended & passive) != 0 || IsOurs(window) || !GetWindowRect(window, out var at)) return true;

            var all = info.Monitor;
            if (at.Left <= all.Left && at.Top <= all.Top && at.Right >= all.Right && at.Bottom >= all.Bottom)
            {
                if (IsDesktop(window)) return false;
                // Some are only there to draw something. The Snipping Tool shows what is below it.
                if ((extended & WS_EX_TOOLWINDOW) != 0 && (!IsAppInFront(window) || IsSnippingTool(window))) return true;
                // Without a docked bar, a maximized window is just as large.
                bool isUsual = info.Work.Equals(all) && (GetWindowLongPtr(window, style).ToInt64() & maximized) != 0
                    && (GetWindowLongPtr(window, style).ToInt64() & frame) != 0;
                isCovered = !isUsual;
                return false;
            }
            // A small window that always stays on top, such as a floating video, can be over a fullscreen app.
            bool isInFront = (extended & (topmost | WS_EX_TOOLWINDOW)) == 0 && GetWindowTextLength(window) > 0
                && MonitorFromWindow(window, MONITOR_DEFAULTTONEAREST) == monitor;
            return !isInFront;
        }, IntPtr.Zero);
        return isCovered;
    }

    /// <summary>The window that the Snipping Tool covers a monitor with, or zero.</summary>
    public static IntPtr FindSnippingTool(IntPtr monitor)
    {
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        IntPtr found = IntPtr.Zero;
        if (!GetMonitorInfo(monitor, ref info)) return found;
        EnumWindows((window, _) =>
        {
            const long kind = 0x8 | WS_EX_TOOLWINDOW; // always on top
            if ((GetWindowLongPtr(window, GWL_EXSTYLE).ToInt64() & kind) != kind || !IsWindowVisible(window)
                || !GetWindowRect(window, out var at) || at.Left > info.Monitor.Left || at.Top > info.Monitor.Top
                || at.Right < info.Monitor.Right || at.Bottom < info.Monitor.Bottom || IsCloaked(window) || !IsSnippingTool(window)) return true;
            found = window;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>
    /// The Snipping Tool closes by itself when the focus moves to another window than its own, so it gets the focus from a popup.
    /// </summary>
    public static void HandFocusTo(IntPtr snippingTool)
    {
        if (IsOurs(GetForegroundWindow())) SetForegroundWindow(snippingTool);
    }
    /// <summary>True if a maximized window is open on a monitor, on the current desktop.</summary>
    public static bool HasMaximized(IntPtr monitor)
    {
        bool isFound = false;
        EnumWindows((window, _) =>
        {
            const int style = -16;
            const long maximized = 0x01000000;
            isFound = (GetWindowLongPtr(window, style).ToInt64() & maximized) != 0 && IsWindowVisible(window) && !IsIconic(window)
                && MonitorFromWindow(window, MONITOR_DEFAULTTONEAREST) == monitor && !IsCloaked(window)
                && (GetWindowLongPtr(window, GWL_EXSTYLE).ToInt64() & (WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE)) == 0;
            return !isFound;
        }, IntPtr.Zero);
        return isFound;
    }

    private static bool IsCloaked(IntPtr window)
    {
        const int cloaked = 14;
        return DwmGetWindowAttribute(window, cloaked, out int reason, sizeof(int)) == 0 && reason != 0;
    }

    private static bool IsAppInFront(IntPtr window)
    {
        GetWindowThreadProcessId(window, out uint process);
        GetWindowThreadProcessId(GetForegroundWindow(), out uint front);
        return process == front;
    }

    public static bool IsSnippingTool(IntPtr window)
    {
        GetWindowThreadProcessId(window, out uint process);
        try
        {
            using var app = Process.GetProcessById((int)process);
            return app.ProcessName == "SnippingTool";
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; } // it just ended
    }

    private static bool IsOurs(IntPtr window)
    {
        GetWindowThreadProcessId(window, out uint process);
        return process == Environment.ProcessId;
    }

    private static bool IsDesktop(IntPtr window)
    {
        var name = new StringBuilder(64);
        GetClassName(window, name, name.Capacity);
        return name.ToString() is "Progman" or "WorkerW";
    }

    public void Dispose()
    {
        _soon.Stop();
        foreach (IntPtr hook in _hooks.Append(_moves)) UnhookWinEvent(hook);
    }

    private delegate void WinEventCallback(IntPtr hook, uint kind, IntPtr window, int part, int child, uint thread, uint time);
    private delegate bool WindowCallback(IntPtr window, IntPtr data);

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, WinEventCallback callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, IntPtr data);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out RECT area);
    [DllImport("user32.dll", EntryPoint = "GetWindowTextLengthW")] private static extern int GetWindowTextLength(IntPtr window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetClassNameW")]
    private static extern int GetClassName(IntPtr window, StringBuilder name, int length);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);
}
