using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace WinPanel.Services;

/// <summary>
/// Takes shortcuts over that Windows uses itself: Win + number, which opens apps from the taskbar, Win + Space, which switches
/// the keyboard language, and Alt + Tab. It can also stop the Windows key from opening Start. Windows has no setting for these, and
/// doesn't let two programs register the same shortcut, so this filters the keys before Windows acts on them. It only looks for the
/// number keys, Space, Tab and the Windows key, whether any other key was pressed with that one, and for the keys that people press
/// while the app switcher is open. It keeps nothing.
/// Windows doesn't show it the keys that go to a program running as administrator, so those still do what they always did.
/// </summary>
public sealed class WindowsKeys : IDisposable
{
    /// <summary>No keyboard has this key. Win + Space becomes Win + this one, which the panel can register as a shortcut.</summary>
    public const byte SearchKey = 0x88;

    private const int Space = 0x20, Zero = 0x30, Nine = 0x39, LeftWin = 0x5B, RightWin = 0x5C;
    private static readonly IntPtr FromPanel = 0x57504E4C; // tells the presses of the dock's Start button from those of people

    private readonly HookProc _onKey;
    private Dispatcher? _thread;
    private int _held;
    private bool _isWinAlone;
    private volatile bool _takesNumbers, _takesSpace, _keepsStartClosed;

    public WindowsKeys() => _onKey = OnKey;

    /// <summary>The keys of the app switcher.</summary>
    public SwitcherKeys Switcher { get; } = new(IsHeld, () => Press(SwitcherKeys.Unused));

    /// <summary>Raised on another thread, with 1 to 10. The 0 key is 10.</summary>
    public event Action<int>? Pressed;

    /// <summary>True when Windows refused.</summary>
    public bool IsBlocked { get; private set; }

    /// <param name="numbers">Take Win + number.</param>
    /// <param name="space">Take Win + Space.</param>
    /// <param name="start">Stop the Windows key from opening Start when it is pressed by itself.</param>
    /// <param name="switcher">Take Alt + Tab.</param>
    public void Take(bool numbers, bool space, bool start, bool switcher)
    {
        (_takesNumbers, _takesSpace, _keepsStartClosed, Switcher.IsOn) = (numbers, space, start, switcher);
        bool isNeeded = numbers || space || start || switcher;
        if (isNeeded == _thread is not null) return;
        if (isNeeded) Start();
        else Stop();
    }

    // Every key press waits for this, so it has its own thread that nothing else keeps busy.
    private void Start()
    {
        using var isReady = new ManualResetEventSlim();
        new Thread(() =>
        {
            const int lowLevelKeyboard = 13;
            IntPtr hook = SetWindowsHookEx(lowLevelKeyboard, _onKey, GetModuleHandle(null), 0);
            IsBlocked = hook == IntPtr.Zero;
            _thread = Dispatcher.CurrentDispatcher;
            isReady.Set();
            Dispatcher.Run();
            if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
        }) { IsBackground = true, Name = "Windows keys", Priority = ThreadPriority.AboveNormal }.Start();
        isReady.Wait();
    }

    private void Stop()
    {
        _thread?.InvokeShutdown();
        _thread = null;
        _held = 0;
        IsBlocked = false;
    }

    private IntPtr OnKey(int code, IntPtr message, ref KBDLLHOOKSTRUCT key)
    {
        const int keyDown = 0x100, altKeyDown = 0x104;
        bool isDown = message == keyDown || message == altKeyDown;
        if (code == 0 && key.Extra != FromPanel) WatchStart((int)key.Code, isDown);
        if (code == 0 && Switcher.Takes((int)key.Code, isDown)) return 1;
        return code == 0 && key.Code is Space or (>= Zero and <= Nine) && Takes((int)key.Code, isDown, isDown && IsOnlyWinHeld())
            ? 1 : CallNextHookEx(IntPtr.Zero, code, message, ref key);
    }

    // Start only opens when nothing else was pressed with the Windows key. After a real shortcut there is nothing to stop, and
    // another key would close what the shortcut opened, such as the clipboard history or the emoji panel.
    private void WatchStart(int key, bool isDown)
    {
        if (key is not (LeftWin or RightWin))
        {
            if (isDown) _isWinAlone = false;
        }
        else if (isDown)
        {
            if (!IsHeld(key)) _isWinAlone = true; // not a repeat
        }
        else if (_isWinAlone && _keepsStartClosed)
        {
            PressNothing(); // comes before the release, so to Windows this looks like a shortcut
        }
    }

    /// <summary>Returns true to keep the key from everything else.</summary>
    private bool Takes(int key, bool isDown, bool isOnlyWinHeld)
    {
        if (!isDown)
        {
            // The release belongs to the press, also when Win was released first.
            if (key != _held) return false;
            _held = 0;
            return true;
        }
        if (key == _held) return true; // repeats while held
        if (!isOnlyWinHeld || !(key == Space ? _takesSpace : _takesNumbers)) return false;
        _held = key;
        PressNothing(); // to Windows, Win now seems pressed by itself, which would open Start
        if (key == Space) Press(SearchKey); // Windows lets a program take the focus when its registered shortcut is pressed
        else Pressed?.Invoke(key == Zero ? 10 : key - Zero);
        return true;
    }

    private static bool IsOnlyWinHeld()
    {
        const int shift = 0x10, control = 0x11, alt = 0x12;
        return (IsHeld(LeftWin) || IsHeld(RightWin)) && !IsHeld(shift) && !IsHeld(control) && !IsHeld(alt);
    }

    private static bool IsHeld(int key) => GetAsyncKeyState(key) < 0;

    /// <summary>Opens or closes Start, also when the Windows key itself doesn't.</summary>
    public static void PressStart()
    {
        const uint up = 0x2;
        keybd_event(LeftWin, 0, 0, FromPanel);
        keybd_event(LeftWin, 0, up, FromPanel);
    }

    /// <summary>Presses a key that does nothing.</summary>
    public static void PressNothing()
    {
        const byte unassigned = 0xE8;
        Press(unassigned);
    }

    private static void Press(byte key)
    {
        const uint up = 0x2;
        keybd_event(key, 0, 0, IntPtr.Zero);
        keybd_event(key, 0, up, IntPtr.Zero);
    }

    public void Dispose() => Stop();

    private delegate IntPtr HookProc(int code, IntPtr message, ref KBDLLHOOKSTRUCT key);

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT
    {
        public uint Code, ScanCode, Flags, Time;
        public IntPtr Extra;
    }

    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW")]
    private static extern IntPtr SetWindowsHookEx(int kind, HookProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, ref KBDLLHOOKSTRUCT key);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, IntPtr extra);
    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
}
