using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using WinPanel.AppDock;
using WinPanel.Appearance;

namespace WinPanel.Services;

public sealed record VirtualDesktop(Guid Id, string Name, bool IsCurrent);

/// <summary>
/// Lists and switches virtual desktops. Windows has no public API for either, so this reads
/// the list Explorer keeps in the registry. To switch, it activates an invisible window on the
/// other desktop, because Windows then goes straight there. If that fails, it uses the built-in
/// Ctrl+Win+Arrow shortcut, which passes every desktop in between.
/// That avoids the undocumented COM interfaces, whose ids change between builds.
/// Everything that depends on Windows internals here stays in this one class.
/// </summary>
public sealed class VirtualDesktopService : IDisposable
{
    private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops";
    private static readonly TimeSpan StepTimeout = TimeSpan.FromMilliseconds(1500), JumpTimeout = TimeSpan.FromMilliseconds(500);

    private readonly RegistryKey? _watchedKey = Registry.CurrentUser.OpenSubKey(KeyPath);
    private bool _switching, _isAnimated;
    private Guid _target;
    private readonly DesktopSlide _slide = new();
    private readonly Wallpapers _wallpapers = new();
    private readonly DispatcherTimer _wallpaperTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private TaskCompletionSource _retargeted = new();
    private volatile bool _disposed;

    /// <summary>Slides to the other desktop. Without it, the switch is immediate.</summary>
    public bool IsAnimated
    {
        get => _isAnimated;
        set
        {
            if (_isAnimated == value) return;
            _isAnimated = value;
            if (value) RefreshWallpaperSoon();
            else _wallpapers.Clear();
        }
    }

    /// <summary>Raised on a background thread when desktops are added, removed, renamed or switched.</summary>
    public event Action? Changed;

    public VirtualDesktopService()
    {
        _wallpaperTimer.Tick += (_, _) => RefreshWallpaper();
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplaysChanged;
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

    /// <summary>Goes straight to a desktop, or one at a time if Windows refuses that.</summary>
    public async Task SwitchToAsync(Guid target)
    {
        _target = target; // also changes where a switch that is still going on ends
        _retargeted.TrySetResult();
        if (_switching) return;
        _switching = true;
        try
        {
            bool canJump = true;
            while (true)
            {
                var (from, to) = Locate(_target);
                if (from < 0 || to < 0 || from == to) return;
                if (canJump)
                {
                    canJump = await SlideAsync(_target, from, to);
                    continue;
                }
                SendDesktopShortcut(right: to > from);
                if (!await LeavesAsync(from, StepTimeout)) return;
            }
        }
        finally { _switching = false; }
    }

    private async Task<bool> SlideAsync(Guid target, int from, int to)
    {
        _retargeted = new TaskCompletionSource();
        bool isSliding = IsAnimated && Motion.IsOn && _slide.Start(GetDesktops()[from].Id, target, toRight: to > from, _wallpapers);
        try
        {
            if (!await JumpAsync(target, from)) return false;
            if (isSliding) await _slide.FinishAsync(_retargeted.Task);
            return true;
        }
        finally
        {
            if (isSliding) await _slide.EndAsync();
        }
    }

    private void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.Desktop) RefreshWallpaperSoon();
    }

    private void OnDisplaysChanged(object? sender, EventArgs e) => RefreshWallpaperSoon();

    // Waits a moment, because wallpapers fade in.
    private void RefreshWallpaperSoon() => _wallpaperTimer.Dispatcher.BeginInvoke(() =>
    {
        _wallpaperTimer.Stop();
        if (_isAnimated && !_disposed) _wallpaperTimer.Start();
    });

    private async void RefreshWallpaper()
    {
        if (_switching) return; // tries again a second later
        _wallpaperTimer.Stop();
        var desktops = GetDesktops();
        if (desktops.FirstOrDefault(desktop => desktop.IsCurrent) is not { } current) return;
        await _wallpapers.RefreshAsync(current.Id, desktops.Select(desktop => desktop.Id).ToList(),
            () => _isAnimated && !_disposed && !_switching && GetDesktops().Any(desktop => desktop.IsCurrent && desktop.Id == current.Id));
    }

    private async Task<bool> JumpAsync(Guid target, int from)
    {
        const int popup = unchecked((int)0x80000000), layered = 0x80000, showWithoutActivating = 4;
        const uint useAlpha = 0x2;
        // Without a title, the dock leaves it out.
        using var window = new HwndSource(new HwndSourceParameters("")
        {
            WindowStyle = popup, ExtendedWindowStyle = layered, PositionX = 0, PositionY = 0, Width = 1, Height = 1,
        });
        SetLayeredWindowAttributes(window.Handle, 0, 0, useAlpha);
        ShowWindow(window.Handle, showWithoutActivating); // only windows that were shown belong to a desktop
        IVirtualDesktopManager manager;
        try
        {
            manager = (IVirtualDesktopManager)new VirtualDesktopManager();
            if (manager.MoveWindowToDesktop(window.Handle, ref target) != 0) return false;
        }
        catch (COMException) { return false; }

        WindowsKeys.PressNothing(); // Windows only lets the program with the latest input activate a window
        if (!SetForegroundWindow(window.Handle) || !await LeavesAsync(from, JumpTimeout)) return false;
        await Task.Delay(20); // until Windows shows the windows there
        ScreenPicture.WaitForScreen();

        // Closing this one would activate the bar, so go to the window that was used last, or to the desktop itself.
        if (GetForegroundWindow() == window.Handle)
        {
            var last = AppWindows.List().Find(app => !AppWindows.IsMinimized(app)
                && manager.IsWindowOnCurrentVirtualDesktop(app, out int isOn) == 0 && isOn != 0);
            SetForegroundWindow(last != IntPtr.Zero ? last : GetShellWindow());
        }
        return true;
    }

    private async Task<bool> LeavesAsync(int from, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (Locate(_target).From == from)
        {
            if (DateTime.UtcNow > deadline) return false;
            await Task.Delay(5);
        }
        return true;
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
            if (_disposed) return;
            RefreshWallpaperSoon();
            Changed?.Invoke();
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
        _wallpaperTimer.Stop();
        SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
        SystemEvents.DisplaySettingsChanged -= OnDisplaysChanged;
        _slide.Dispose();
        _wallpapers.Dispose();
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
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr window, uint key, byte alpha, uint flags);

    [DllImport("advapi32.dll")]
    private static extern int RegNotifyChangeKeyValue(
        SafeRegistryHandle key, bool subtree, int filter, IntPtr eventHandle, bool asynchronous);
}
