using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace WinPanel.AppDock;

/// <summary>Tells when windows open, close, minimize or get the focus, and when one asks for attention.</summary>
internal sealed class WindowWatcher : IDisposable
{
    private readonly EventCallback _callback; // kept here, because Windows only has a pointer to it
    private readonly List<IntPtr> _hooks = [];
    private readonly HwndSource _listener;
    private readonly uint _shellMessage;
    private readonly DispatcherTimer _soon = new() { Interval = Normal };
    private static readonly TimeSpan Normal = TimeSpan.FromMilliseconds(80), AtOnce = TimeSpan.FromMilliseconds(10);

    /// <summary>Raised once for changes that come right after each other.</summary>
    public event Action? Changed;

    /// <summary>Raised with a window that flashes its taskbar button.</summary>
    public event Action<IntPtr>? AttentionWanted;

    public WindowWatcher()
    {
        _callback = OnEvent;
        _soon.Tick += (_, _) =>
        {
            _soon.Stop();
            _soon.Interval = Normal;
            Changed?.Invoke();
        };
        const uint foreground = 0x3, moved = 0xB, minimized = 0x16, restored = 0x17, destroyed = 0x8001, hidden = 0x8003, cloaked = 0x8017, uncloaked = 0x8018;
        foreach (var (first, last) in new[]
                 {
                     (foreground, foreground), (moved, moved), (minimized, restored), (destroyed, hidden), (cloaked, uncloaked),
                 })
        {
            _hooks.Add(SetWinEventHook(first, last, IntPtr.Zero, _callback, 0, 0, 0));
        }

        _listener = new HwndSource(new HwndSourceParameters("WinPanel window watcher") { WindowStyle = 0, Width = 0, Height = 0 });
        _listener.AddHook(OnMessage);
        _shellMessage = RegisterWindowMessage("SHELLHOOK");
        RegisterShellHookWindow(_listener.Handle);
    }

    private void OnEvent(IntPtr hook, uint kind, IntPtr window, int part, int child, uint thread, uint time)
    {
        const uint destroyed = 0x8001, rootWindow = 2;
        if (part != 0 || child != 0 || window == IntPtr.Zero) return;
        // Most of these are about controls inside windows. One that is gone can't be asked anymore.
        if (kind != destroyed && GetAncestor(window, rootWindow) != window) return;
        const uint foreground = 0x3;
        if (kind == foreground) _soon.Interval = AtOnce; // people see this one, so don't wait for more
        if (kind == foreground || !_soon.IsEnabled) _soon.Start();
    }

    private IntPtr OnMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int flash = 0x8006;
        if ((uint)message == _shellMessage && wParam.ToInt32() == flash) AttentionWanted?.Invoke(lParam);
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        _soon.Stop();
        foreach (IntPtr hook in _hooks) UnhookWinEvent(hook);
        DeregisterShellHookWindow(_listener.Handle);
        _listener.Dispose();
    }

    private delegate void EventCallback(IntPtr hook, uint kind, IntPtr window, int part, int child, uint thread, uint time);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, EventCallback callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint kind);
    [DllImport("user32.dll")] private static extern bool RegisterShellHookWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool DeregisterShellHookWindow(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "RegisterWindowMessageW")]
    private static extern uint RegisterWindowMessage(string name);
}
