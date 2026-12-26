using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using WinPanel.Crashes;

namespace WinPanel.Docking;

/// <summary>
/// Keeps the Windows taskbar hidden while the panel runs. A second, windowless WinPanel process waits for this one to
/// end, and brings the taskbar back if a crash or a forced stop kept this one from doing it.
/// </summary>
public sealed class TaskbarHider : IDisposable
{
    public const string GuardArgument = "--show-taskbar-after";

    private readonly string _stateFile;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    // When someone signs in, the panel can start before Explorer has a taskbar, or is ready to hide it.
    private readonly DispatcherTimer _check = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly WinEventCallback _onShown; // kept here, because Windows only has a pointer to it
    private IntPtr _hook;
    private Process? _guard;

    public TaskbarHider(string stateFile)
    {
        _stateFile = stateFile;
        _onShown = OnShown;
        _check.Tick += (_, _) =>
        {
            if (WindowsTaskbar.IsThere()) WindowsTaskbar.Hide(_stateFile);
        };
    }

    public bool IsHidden
    {
        set
        {
            if (value) Hide();
            else Show();
        }
    }

    private void Hide()
    {
        if (_hook != IntPtr.Zero) return;
        // Without the guard, nothing would bring the taskbar back after a crash.
        _guard = Process.Start(new ProcessStartInfo(Environment.ProcessPath!,
            [GuardArgument, Environment.ProcessId.ToString(), _stateFile]) { UseShellExecute = false });
        const uint shown = 0x8002, skipOwnProcess = 0x2;
        _hook = SetWinEventHook(shown, shown, IntPtr.Zero, _onShown, 0, 0, skipOwnProcess);
        WindowsTaskbar.Hide(_stateFile);
        WindowsTaskbar.WaitUntilHidden();
        _check.Start();
    }

    // Also runs at the start when the switch is off, in case the PC lost power while the taskbar was hidden.
    private void Show()
    {
        _check.Stop();
        if (_hook != IntPtr.Zero) UnhookWinEvent(_hook);
        _hook = IntPtr.Zero;
        WindowsTaskbar.Show(_stateFile);
        _guard?.Kill();
        _guard?.Dispose();
        _guard = null;
    }

    // Explorer shows the taskbar again at times, such as after it restarts.
    private void OnShown(IntPtr hook, uint type, IntPtr window, int item, int child, uint thread, uint time)
    {
        if (item != 0 || !WindowsTaskbar.IsTaskbar(window)) return;
        _dispatcher.BeginInvoke(() =>
        {
            if (_hook != IntPtr.Zero) WindowsTaskbar.Hide(_stateFile);
        });
    }

    public void Dispose() => Show();

    /// <summary>What the second process does.</summary>
    public static void Guard(int panel, string stateFile)
    {
        int? exitCode = null;
        try
        {
            using var process = Process.GetProcessById(panel);
            _ = process.SafeHandle; // without it, Windows forgets the exit code
            process.WaitForExit();
            exitCode = process.ExitCode;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception) { } // it has ended already
        WindowsTaskbar.Show(stateFile);
        CrashLog.RecordExit(Path.GetDirectoryName(stateFile)!, panel, exitCode);
    }

    private delegate void WinEventCallback(IntPtr hook, uint type, IntPtr window, int item, int child, uint thread, uint time);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, WinEventCallback callback,
        uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
}
