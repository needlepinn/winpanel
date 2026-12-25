using System.Diagnostics;
using System.IO;

namespace WinPanel.Services;

public static class WindowsSettings
{
    /// <summary>Opens a Settings page, such as "sound"; an empty page opens the start page.</summary>
    public static void Open(string page) =>
        Process.Start(new ProcessStartInfo($"ms-settings:{page}") { UseShellExecute = true });

    /// <summary>Opens the taskbar's list of Wi-Fi networks.</summary>
    public static void OpenWifiNetworks() =>
        Process.Start(new ProcessStartInfo("ms-availablenetworks:") { UseShellExecute = true });

    /// <summary>Opens the classic About Windows box.</summary>
    public static void OpenAbout() =>
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "winver.exe")) { UseShellExecute = true });
}
