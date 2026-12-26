using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace WinPanel.Services;

/// <summary>Windows + Alt + O, from any app.</summary>
public sealed class Hotkey : IDisposable
{
    private const int Id = 1, WM_HOTKEY = 0x312;
    private static readonly IntPtr MessageOnly = new(-3);

    private readonly HwndSource _source = new(new HwndSourceParameters("WinPanel hotkey") { ParentWindow = MessageOnly });
    private bool _isOn;

    public event Action? Pressed;

    public Hotkey() => _source.AddHook(WndProc);

    /// <summary>Stays false when another app already uses the keys.</summary>
    public bool IsOn
    {
        get => _isOn;
        set
        {
            if (_isOn == value) return;
            const uint alt = 0x1, win = 0x8, noRepeat = 0x4000, letterO = 0x4F;
            if (value) _isOn = RegisterHotKey(_source.Handle, Id, alt | win | noRepeat, letterO);
            else
            {
                UnregisterHotKey(_source.Handle, Id);
                _isOn = false;
            }
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WM_HOTKEY) return IntPtr.Zero;
        handled = true;
        Pressed?.Invoke();
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        IsOn = false;
        _source.Dispose();
    }

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
