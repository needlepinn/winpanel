using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace WinPanel.Services;

public sealed record VirtualDesktop(Guid Id, string Name, bool IsCurrent);

/// <summary>
/// Lists and switches virtual desktops. Windows has no public API for either, so this reads
/// the list Explorer keeps in the registry and switches with the built-in Ctrl+Win+Arrow
/// shortcut. That avoids the undocumented COM interfaces, whose ids change between builds.
/// Everything that depends on Windows internals here stays in this one class.
/// </summary>
public sealed class VirtualDesktopService : IDisposable
{
    private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops";
    private static readonly TimeSpan StepTimeout = TimeSpan.FromMilliseconds(1500);

    private readonly RegistryKey? _watchedKey = Registry.CurrentUser.OpenSubKey(KeyPath);
    private bool _switching;
    private Guid _target;
    private volatile bool _disposed;

    /// <summary>Raised on a background thread when desktops are added, removed, renamed or switched.</summary>
    public event Action? Changed;

    public VirtualDesktopService()
    {
        if (_watchedKey is null) return;
        new Thread(Watch) { IsBackground = true, Name = "Virtual desktop watcher" }.Start();
    }

    public IReadOnlyList<VirtualDesktop> GetDesktops()
    {
        using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
        var ids = key?.GetValue("VirtualDesktopIDs") as byte[] ?? [];
        var current = key?.GetValue("CurrentVirtualDesktop") is byte[] { Length: 16 } bytes
            ? new Guid(bytes) : Guid.Empty;

        var desktops = new List<VirtualDesktop>();
        for (int i = 0; i + 16 <= ids.Length; i += 16)
        {
            var id = new Guid(ids.AsSpan(i, 16));
            using var details = key!.OpenSubKey($@"Desktops\{id:B}");
            string name = details?.GetValue("Name") as string is { Length: > 0 } custom
                ? custom : $"Desktop {desktops.Count + 1}";
            desktops.Add(new VirtualDesktop(id, name, id == current));
        }

        // Windows writes no list until a second desktop has been made.
        if (desktops.Count == 0) desktops.Add(new VirtualDesktop(Guid.Empty, "Desktop 1", true));
        return desktops;
    }

    /// <summary>Moves one desktop at a time, waiting for Windows to confirm each step.</summary>
    public async Task SwitchToAsync(Guid target)
    {
        _target = target; // also changes where a switch that is still going on ends
        if (_switching) return;
        _switching = true;
        try
        {
            while (true)
            {
                var (from, to) = Locate(_target);
                if (from < 0 || to < 0 || from == to) return;
                SendDesktopShortcut(right: to > from);

                var deadline = DateTime.UtcNow + StepTimeout;
                while (Locate(_target).From == from)
                {
                    if (DateTime.UtcNow > deadline) return;
                    await Task.Delay(30);
                }
            }
        }
        finally { _switching = false; }
    }

    private (int From, int To) Locate(Guid target)
    {
        var all = GetDesktops().ToList();
        return (all.FindIndex(d => d.IsCurrent), all.FindIndex(d => d.Id == target));
    }

    private void Watch()
    {
        const int nameOrValueChanged = 0x1 | 0x4;
        while (!_disposed)
        {
            try
            {
                if (RegNotifyChangeKeyValue(_watchedKey!.Handle, true, nameOrValueChanged, IntPtr.Zero, false) != 0)
                    return;
            }
            catch (ObjectDisposedException) { return; }
            if (!_disposed) Changed?.Invoke();
        }
    }

    private static void SendDesktopShortcut(bool right)
    {
        const ushort control = 0x11, win = 0x5B, rightWin = 0x5C, leftArrow = 0x25, rightArrow = 0x27;
        ushort arrow = right ? rightArrow : leftArrow;
        // Releasing a Win key that someone holds would turn their next number into typed text.
        bool isWinHeld = GetAsyncKeyState(win) < 0 || GetAsyncKeyState(rightWin) < 0;
        INPUT[] inputs = isWinHeld
            ? [Key(control, false), Key(arrow, false), Key(arrow, true), Key(control, true)]
            :
            [
                Key(control, false), Key(win, false), Key(arrow, false),
                Key(arrow, true), Key(win, true), Key(control, true),
            ];
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());

        static INPUT Key(ushort vk, bool up)
        {
            const uint extended = 0x1, keyUp = 0x2;
            uint flags = (vk == control ? 0 : extended) | (up ? keyUp : 0);
            return new INPUT { type = 1, ki = new KEYBDINPUT { wVk = vk, dwFlags = flags } };
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _watchedKey?.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk, wScan;
        public uint dwFlags, time;
        public IntPtr dwExtraInfo;
    }

    // The native union is as large as MOUSEINPUT, so the size is set for 64-bit Windows.
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct INPUT
    {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public KEYBDINPUT ki;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, INPUT[] inputs, int size);

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);

    [DllImport("advapi32.dll")]
    private static extern int RegNotifyChangeKeyValue(
        SafeRegistryHandle key, bool subtree, int filter, IntPtr eventHandle, bool asynchronous);
}
