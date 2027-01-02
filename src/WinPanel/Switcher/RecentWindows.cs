using System.Runtime.InteropServices;
using WinPanel.AppDock;

namespace WinPanel.Switcher;

/// <summary>
/// Remembers in which order people used windows. Windows only tells how windows lie on top of each other, and there the ones that
/// always stay on top come first.
/// </summary>
internal sealed class RecentWindows : IDisposable
{
    private readonly EventCallback _callback; // kept here, because Windows only has a pointer to it
    private readonly IntPtr _hook;
    private readonly List<IntPtr> _order = AppWindows.List(); // the one used last comes first

    /// <summary>Raised when another window gets the focus.</summary>
    public event Action? Changed;

    public RecentWindows()
    {
        const uint foreground = 0x3;
        _callback = OnEvent;
        _hook = SetWinEventHook(foreground, foreground, IntPtr.Zero, _callback, 0, 0, 0);
    }

    /// <summary>The one used last comes first, and minimized ones come last, as in Windows' own Alt + Tab.</summary>
    public List<IntPtr> Sort(IEnumerable<IntPtr> windows)
    {
        _order.RemoveAll(window => !IsWindow(window));
        Use(AppWindows.Foreground()); // Windows may not have told yet
        var places = _order.Select((window, place) => (window, place)).ToDictionary(item => item.window, item => item.place);
        return [.. windows.OrderBy(AppWindows.IsMinimized).ThenBy(window => places.GetValueOrDefault(window, int.MaxValue))];
    }

    private void OnEvent(IntPtr hook, uint kind, IntPtr window, int part, int child, uint thread, uint time)
    {
        if (part != 0 || child != 0 || window == IntPtr.Zero) return;
        Use(window);
        Changed?.Invoke();
    }

    private void Use(IntPtr window)
    {
        if (window == IntPtr.Zero) return;
        MoveToFront(AppWindows.Owner(window)); // a dialog counts for the window it belongs to
        MoveToFront(window);

        void MoveToFront(IntPtr used)
        {
            _order.Remove(used);
            _order.Insert(0, used);
        }
    }

    public void Dispose() => UnhookWinEvent(_hook);

    private delegate void EventCallback(IntPtr hook, uint kind, IntPtr window, int part, int child, uint thread, uint time);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, EventCallback callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
}
