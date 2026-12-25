using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace WinPanel.Services;

public static class PowerService
{
    public static void Lock() => LockWorkStation();

    public static void Sleep() => SetSuspendState(false, false, false);

    // Without /f, Windows still lets apps ask about unsaved work.
    public static void Restart() => RunShutdown("/r /t 0");

    public static void ShutDown() => RunShutdown("/s /hybrid /t 0");

    private static void RunShutdown(string arguments) =>
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        });

    [DllImport("user32.dll")]
    private static extern bool LockWorkStation();

    [DllImport("powrprof.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool SetSuspendState(
        [MarshalAs(UnmanagedType.U1)] bool hibernate,
        [MarshalAs(UnmanagedType.U1)] bool force,
        [MarshalAs(UnmanagedType.U1)] bool wakeupEventsDisabled);
}
