using System.Windows;
using System.Windows.Controls;
using WinPanel.Extensions;
using WinPanel.Services;

namespace WinPanel;

/// <summary>The Extensions page.</summary>
public partial class SettingsWindow
{
    private string? _shownExtensions;

    private void ShowExtensions()
    {
        var found = ExtensionFolder.Find();
        var on = _settings.Current.Extensions;
        string shown = string.Join('\n', found.Select(e => $"{e.Id}|{e.Name}|{e.Description}|{e.CommandLine}|{on.Contains(e.Id)}"));
        if (shown == _shownExtensions) return;
        _shownExtensions = shown;

        ExtensionOptions.Children.Clear();
        foreach (var extension in found)
        {
            var box = new CheckBox { Style = (Style)FindResource("Switch"), IsChecked = on.Contains(extension.Id) };
            box.Checked += (_, _) => TurnOn(extension, box);
            box.Unchecked += (_, _) => TurnOff(extension);
            ExtensionOptions.Children.Add(CreateRow(extension.Name,
                extension.Description.Length > 0 ? extension.Description : $"From the folder {extension.Id}.", box));
        }

        var open = new Button { Content = "Open Folder" };
        open.Click += (_, _) => Try(() =>
        {
            ExtensionFolder.Prepare();
            WindowsSettings.OpenApp(ExtensionFolder.Path);
        });
        ExtensionOptions.Children.Add(CreateRow(found.Count > 0 ? "Add more" : "No extensions yet",
            found.Count > 0 ? "Each one has its own folder." : "The folder starts with an example, Disk Space.", open));
    }

    private void TurnOn(Extension extension, CheckBox box)
    {
        if (_settings.Current.Extensions.Contains(extension.Id)) return;
        var answer = MessageBox.Show(this,
            $"It will run this, every {Describe(extension.Interval)} and when you start the panel:\n\n{extension.CommandLine}\n\n"
            + "It can read and change your files. Only turn it on if you trust where it came from.",
            $"Turn on {extension.Name}?", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes)
        {
            box.IsChecked = false;
            return;
        }
        _settings.Current.Extensions.Add(extension.Id);
        Try(_settings.Save);
    }

    private void TurnOff(Extension extension)
    {
        if (_settings.Current.Extensions.Remove(extension.Id)) Try(_settings.Save);
    }

    private static string Describe(TimeSpan time) => time.TotalSeconds < 120 ? $"{time.TotalSeconds:0} seconds"
        : time.TotalMinutes < 120 ? $"{time.TotalMinutes:0} minutes" : $"{time.TotalHours:0} hours";
}
