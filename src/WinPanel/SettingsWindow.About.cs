using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Navigation;
using WinPanel.Crashes;
using WinPanel.Services;

namespace WinPanel;

/// <summary>The About page.</summary>
public partial class SettingsWindow
{
    private void ShowAbout()
    {
        AppVersion.Text = AppInfo.Version;
        Platform.Text = AppInfo.Platform;
        AddSwitch(CrashOptions, "Ask to report crashes", s => s.AskAfterCrash, (s, on) => s.AskAfterCrash = on,
            "At the next start, if WinPanel closed unexpectedly. Nothing is sent by itself.");
    }

    private void OnOpenLogs(object sender, RoutedEventArgs e)
    {
        try { WindowsSettings.OpenProgram(_log.Folder); }
        catch (Exception error) when (error is Win32Exception or IOException) { ShowError("The folder couldn't be opened."); }
    }

    private void OnLink(object sender, RequestNavigateEventArgs e)
    {
        e.Handled = true;
        try { WindowsSettings.OpenLink(e.Uri); }
        catch (Win32Exception) { ShowError($"Your browser couldn't be opened. The address is {e.Uri.OriginalString}."); }
    }
}
