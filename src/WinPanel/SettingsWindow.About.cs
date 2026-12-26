using System.ComponentModel;
using System.Reflection;
using System.Windows.Navigation;
using WinPanel.Services;

namespace WinPanel;

/// <summary>The About page.</summary>
public partial class SettingsWindow
{
    private void ShowAbout()
    {
        // The version, then a plus and the commit that it was built from.
        string full = typeof(SettingsWindow).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";
        var parts = full.Split('+');
        AppVersion.Text = parts is [var version, { Length: >= 7 } commit] ? $"{version} (build {commit[..7]})" : parts[0];
        Platform.Text = $"Windows build {Environment.OSVersion.Version.Build}, .NET {Environment.Version}";
    }

    private void OnLink(object sender, RequestNavigateEventArgs e)
    {
        e.Handled = true;
        try { WindowsSettings.OpenLink(e.Uri); }
        catch (Win32Exception) { ShowError($"Your browser couldn't be opened. The address is {e.Uri.OriginalString}."); }
    }
}
