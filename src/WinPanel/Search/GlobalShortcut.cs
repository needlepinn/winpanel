using System.Runtime.InteropServices;
using System.Windows.Interop;
using WinPanel.Services;

namespace WinPanel.Search;

/// <summary>A keyboard shortcut that works in every app.</summary>
public sealed class GlobalShortcut : IDisposable
{
    /// <summary>Windows has this one itself, so <see cref="WindowsKeys"/> turns it into a key that nobody else uses.</summary>
    public const string WinSpace = "Win + Space";

    public const string Default = WinSpace, AltSpace = "Alt + Space", None = "None";

    private const uint Alt = 1, Ctrl = 2, Shift = 4, Win = 8, NoRepeat = 0x4000;
    private const uint Space = 0x20;
    private const int Id = 1;

    private static readonly Dictionary<string, (uint Modifiers, uint Key)> Known = new()
    {
        [WinSpace] = (Win, WindowsKeys.SearchKey),
        [AltSpace] = (Alt, Space),
        ["Ctrl + Space"] = (Ctrl, Space),
        ["Ctrl + Shift + Space"] = (Ctrl | Shift, Space),
        ["Alt + Shift + Space"] = (Alt | Shift, Space),
        ["Win + Alt + Space"] = (Win | Alt, Space),
    };

    public static IEnumerable<string> Names => Known.Keys.Append(None);

    private readonly HwndSource _window;
    private string? _name;
    private bool _isRegistered;

    public GlobalShortcut()
    {
        var messagesOnly = new IntPtr(-3);
        _window = new HwndSource(new HwndSourceParameters("WinPanel shortcut") { ParentWindow = messagesOnly });
        _window.AddHook(WndProc);
    }

    public event Action? Pressed;

    /// <summary>True when another app already has the shortcut.</summary>
    public bool IsTaken => _name is not null && !_isRegistered;

    /// <param name="name">One of <see cref="Names"/>, or null for no shortcut.</param>
    public void Set(string? name)
    {
        if (name is null || !Known.TryGetValue(name, out var keys)) (name, keys) = (null, default);
        if (name == _name && !IsTaken) return;
        if (_isRegistered) UnregisterHotKey(_window.Handle, Id);
        _name = name;
        _isRegistered = name is not null && RegisterHotKey(_window.Handle, Id, keys.Modifiers | NoRepeat, keys.Key);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int hotkey = 0x312;
        if (msg != hotkey) return IntPtr.Zero;
        handled = true;
        Pressed?.Invoke();
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        Set(null);
        _window.Dispose();
    }

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr window, int id);
}
