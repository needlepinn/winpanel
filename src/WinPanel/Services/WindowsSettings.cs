using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace WinPanel.Services;

public static class WindowsSettings
{
    /// <summary>Opens a Settings page, such as "sound"; an empty page opens the start page.</summary>
    public static void Open(string page) =>
        Process.Start(new ProcessStartInfo($"ms-settings:{page}") { UseShellExecute = true });

    /// <param name="link">Address of an installed app, in shell:AppsFolder.</param>
    public static void OpenApp(string link) =>
        Process.Start(new ProcessStartInfo(link) { UseShellExecute = true });

    public static void OpenProgram(string path, string arguments = "") =>
        Process.Start(new ProcessStartInfo(path, arguments) { UseShellExecute = true });

    /// <summary>Opens a web page in the default browser.</summary>
    public static void OpenLink(Uri link) =>
        Process.Start(new ProcessStartInfo(link.OriginalString) { UseShellExecute = true });

    /// <summary>Opens the classic About Windows box.</summary>
    public static void OpenAbout() =>
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "winver.exe")) { UseShellExecute = true });

    public static void OpenTaskManager()
    {
        const int cancelled = 1223;
        try { Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "Taskmgr.exe")) { UseShellExecute = true }); }
        catch (Win32Exception e) when (e.NativeErrorCode == cancelled) { } // the user said no to Windows' permission prompt
    }
}
