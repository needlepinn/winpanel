using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Threading;

namespace WinPanel.Tray;

/// <summary>
/// Moves the small windows that apps open from their tray icon out from under the panel. Many expect the taskbar at the
/// bottom, so they open upward from the pointer and end up behind the bar.
/// </summary>
public sealed class WindowPlacer : IDisposable
{
    private const int Gap = 6, MaxMoves = 10;

    private readonly DispatcherTimer _stop = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly EventCallback _callback; // kept here, because Windows holds a pointer to it
    private readonly List<IntPtr> _hooks = [];
    private readonly Dictionary<IntPtr, int> _moves = []; // an app that insists on its place gets it
    private HashSet<IntPtr> _before = [];
    private uint _process;
    private Int32Rect? _popup;

    public WindowPlacer()
    {
        _callback = OnEvent;
        _stop.Tick += (_, _) => Stop();
    }

    /// <summary>Looks after the windows that a process shows in the next seconds.</summary>
    /// <param name="popup">An area to keep free, in pixels.</param>
    public void Watch(uint process, Int32Rect? popup)
    {
        const uint show = 0x8002, move = 0x800B;
        Stop();
        if (process == 0) return;
        _process = process;
        _popup = popup;
        _before = VisibleWindows();
        foreach (uint kind in new[] { show, move })
            _hooks.Add(SetWinEventHook(kind, kind, IntPtr.Zero, _callback, process, 0, 0));
        _stop.Start();
    }

    private void Stop()
    {
        _stop.Stop();
        foreach (IntPtr hook in _hooks) UnhookWinEvent(hook);
        _hooks.Clear();
        _moves.Clear();
    }

    public void Dispose() => Stop();

    private void OnEvent(IntPtr hook, uint kind, IntPtr window, int part, int child, uint thread, uint time)
    {
        if (window != IntPtr.Zero && part == 0 && child == 0 && _hooks.Count > 0 && !_before.Contains(window)) Place(window);
    }

    private void Place(IntPtr window)
    {
        if (!IsFlyout(window) || _moves.GetValueOrDefault(window) >= MaxMoves || !GetWindowRect(window, out var area)) return;
        var monitor = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(MonitorFromWindow(window, 2), ref monitor)) return;

        var target = FindPlace(area, monitor.Work, IsTopmost(window) ? null : _popup); // topmost ones show over the popup
        int right = target.Left - area.Left, down = target.Top - area.Top;
        if (right == 0 && down == 0) return;
        _moves[window] = _moves.GetValueOrDefault(window) + 1;

        // A menu that is already open moves along with its window, but not the other way around.
        foreach (IntPtr other in VisibleWindows())
        {
            if (other != window && !_before.Contains(other) && IsFlyout(other) && GetWindowRect(other, out var menu)
                && Overlap(menu, area) && Size(menu) < Size(area))
            {
                _moves[other] = MaxMoves;
                Move(other, menu.Left + right, menu.Top + down);
            }
        }
        Move(window, target.Left, target.Top);
    }

    private static RECT FindPlace(RECT area, RECT work, Int32Rect? popup)
    {
        int width = area.Right - area.Left, height = area.Bottom - area.Top;
        int left = area.Left, top = area.Top;
        if (top < work.Top) top = work.Top + Gap + height <= work.Bottom ? work.Top + Gap : work.Top;

        if (popup is { } p && Overlap(At(left, top), new RECT { Left = p.X, Top = p.Y, Right = p.X + p.Width, Bottom = p.Y + p.Height }))
        {
            if (p.Y + p.Height + Gap + height <= work.Bottom) top = p.Y + p.Height + Gap;
            else if (p.X - Gap - width >= work.Left) left = p.X - Gap - width;
            else if (p.X + p.Width + Gap + width <= work.Right) left = p.X + p.Width + Gap;
        }
        return At(left, top);

        RECT At(int x, int y) => new() { Left = x, Top = y, Right = x + width, Bottom = y + height };
    }

    private static long Size(RECT area) => (long)(area.Right - area.Left) * (area.Bottom - area.Top);

    private static bool Overlap(RECT a, RECT b) => a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;

    /// <summary>Not an ordinary window, which the user places, nor a classic menu, which Windows places.</summary>
    private static bool IsFlyout(IntPtr window) => IsWindowVisible(window) && !IsOrdinary(window) && ClassName(window) != "#32768"
        && GetWindowRect(window, out var area) && area.Right - area.Left > 40 && area.Bottom - area.Top > 20;

    /// <summary>Whether a window has a title bar.</summary>
    public static bool IsOrdinary(IntPtr window)
    {
        const int style = -16, caption = 0xC00000;
        return (GetWindowLong(window, style) & caption) == caption;
    }

    private static bool IsTopmost(IntPtr window)
    {
        const int extendedStyle = -20, topmost = 0x8;
        return (GetWindowLong(window, extendedStyle) & topmost) != 0;
    }

    public static string ClassName(IntPtr window)
    {
        var name = new StringBuilder(256);
        GetClassName(window, name, name.Capacity);
        return name.ToString();
    }

    private HashSet<IntPtr> VisibleWindows()
    {
        var found = new HashSet<IntPtr>();
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out uint process);
            if (process == _process && IsWindowVisible(window)) found.Add(window);
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static void Move(IntPtr window, int x, int y)
    {
        const uint noSize = 0x1, noOrder = 0x4, noActivate = 0x10, dontWait = 0x4000;
        SetWindowPos(window, IntPtr.Zero, x, y, 0, 0, noSize | noOrder | noActivate | dontWait);
    }

    private delegate void EventCallback(IntPtr hook, uint kind, IntPtr window, int part, int child, uint thread, uint time);
    private delegate bool WindowCallback(IntPtr window, IntPtr data);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, EventCallback callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out RECT area);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, StringBuilder name, int length);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, IntPtr data);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
}
