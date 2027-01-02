using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace WinPanel.Switcher;

/// <summary>
/// Catches clicks on the app switcher before other programs see them. Programs that move windows with Alt and the mouse, such as
/// AltDrag, keep every click for themselves while Alt is down, and it is always down here. Windows asks the newest filter first, so
/// this one starts when the switcher opens. It ignores clicks beside the switcher.
/// </summary>
internal sealed class SwitcherClicks : IDisposable
{
    private const int LeftDown = 0x201, RightDown = 0x204, MiddleDown = 0x207; // a release is the number after it

    private readonly Int32Rect _area;
    private readonly Action<Point, Point> _clicked;
    private readonly HookProc _onMouse;
    private readonly HashSet<int> _held = []; // their releases belong to the presses
    private readonly Dispatcher _thread;
    private Point _pressed;
    private bool _isClosed;

    /// <param name="area">Where the switcher is, in pixels of the desktop.</param>
    /// <param name="clicked">Gets where the left button went down and up, in the same pixels, on another thread.</param>
    public SwitcherClicks(Int32Rect area, Action<Point, Point> clicked)
    {
        (_area, _clicked, _onMouse) = (area, clicked, OnMouse);
        // Every movement of the pointer waits for this, so it has its own thread that nothing else keeps busy.
        var isReady = new TaskCompletionSource<Dispatcher>();
        new Thread(() =>
        {
            const int lowLevelMouse = 14;
            IntPtr hook = SetWindowsHookEx(lowLevelMouse, _onMouse, GetModuleHandle(null), 0);
            isReady.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
            if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
        }) { IsBackground = true, Name = "Switcher clicks", Priority = ThreadPriority.AboveNormal }.Start();
        _thread = isReady.Task.Result;
    }

    // While a button is down, this stays for its release. Otherwise the app below would get a release without a press.
    public void Dispose() => _thread.BeginInvoke(() =>
    {
        _isClosed = true;
        StopWhenReleased();
    });

    private void StopWhenReleased()
    {
        if (_isClosed && _held.Count == 0) _thread.InvokeShutdown();
    }

    private IntPtr OnMouse(int code, IntPtr message, ref MSLLHOOKSTRUCT mouse) =>
        code == 0 && Takes((int)message, mouse.X, mouse.Y) ? 1 : CallNextHookEx(IntPtr.Zero, code, message, ref mouse);

    /// <summary>Returns true to keep the press or release from everything else.</summary>
    private bool Takes(int message, int x, int y)
    {
        bool isInside = x >= _area.X && x < _area.X + _area.Width && y >= _area.Y && y < _area.Y + _area.Height;
        switch (message)
        {
            case LeftDown or RightDown or MiddleDown:
                _held.Remove(message); // its release got lost
                StopWhenReleased();
                if (_isClosed || !isInside) return false;
                if (message == LeftDown) _pressed = new Point(x, y);
                return _held.Add(message);
            case LeftDown + 1 or RightDown + 1 or MiddleDown + 1:
                if (!_held.Remove(message - 1)) return false;
                if (message == LeftDown + 1 && !_isClosed) _clicked(_pressed, new Point(x, y));
                StopWhenReleased();
                return true;
            default:
                return false;
        }
    }

    private delegate IntPtr HookProc(int code, IntPtr message, ref MSLLHOOKSTRUCT mouse);

    [StructLayout(LayoutKind.Sequential)]
    private struct MSLLHOOKSTRUCT
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public IntPtr Extra;
    }

    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW")]
    private static extern IntPtr SetWindowsHookEx(int kind, HookProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, ref MSLLHOOKSTRUCT mouse);
    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
}
