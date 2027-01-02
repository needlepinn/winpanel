using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using WinPanel.Search;
using WinPanel.Services;

namespace WinPanel;

/// <summary>The page that lists every shortcut.</summary>
public partial class SettingsWindow
{
    /// <param name="Keys">Keys to press together have a plus between them. Other words, such as "or", are shown as text.</param>
    private sealed record Keymap(string Name, string Keys, string? About = null);

    private static readonly (string Title, Keymap[] Keymaps)[] FixedKeymaps =
    [
        ("In search",
        [
            new("Choose a result", "↑ or ↓", "Page Up and Page Down move further."),
            new("Open it", "Enter"),
            new("Show a file in its folder", "Ctrl + Enter"),
            new("Only apps", "Ctrl + 1"),
            new("Only files", "Ctrl + 2"),
            new("Only settings and actions", "Ctrl + 3"),
            new("Clear the field, then close search", "Esc"),
        ]),
        ("In the app switcher, while you hold Alt",
        [
            new("Next app", "Tab or →"),
            new("Previous app", "Shift + Tab or ←", "You can also point at an app."),
            new("See the windows of an app", "↓", "Then ← and → choose a window, and ↑ goes back to the apps."),
            new("Switch to it", "Enter", "Letting go of Alt or clicking the app does the same."),
            new("Close it without switching", "Esc"),
        ]),
        ("In popups and menus",
        [
            new("Move to the next or previous item", "↓ or ↑"),
            new("Press a button or turn a switch on or off", "Space"),
            new("Close the popup", "Esc"),
        ]),
        ("With the mouse",
        [
            new("Next or previous desktop", "Scroll", "Over the desktop dots on the bar."),
            new("New window of an app", "Middle-click", "On its icon in the dock."),
            new("More actions", "Right-click", "On the bar, or on an icon in the dock."),
        ]),
        ("Desktops, from Windows itself",
        [
            new("Next or previous desktop", "Ctrl + Win + → or ←"),
            new("New desktop", "Ctrl + Win + D"),
            new("Close this desktop", "Ctrl + Win + F4", "Its windows move to the desktop beside it."),
            new("See all windows and desktops", "Win + Tab"),
        ]),
    ];

    private void ShowKeymaps()
    {
        AddSwitch(KeymapOptions, "Switch desktops with Win + number", s => s.SwitchDesktopsWithNumbers, (s, on) => s.SwitchDesktopsWithNumbers = on,
            "Instead of opening apps from the Windows taskbar. While an app that runs as administrator is in front, Windows keeps these keys.");
        AddSwitch(KeymapOptions, "Windows key opens Start", s => s.WindowsKeyOpensStart, (s, on) => s.WindowsKeyOpensStart = on,
            "Turn off so that pressing it by itself does nothing. Shortcuts such as Win + E keep working, and Ctrl + Esc still opens Start.");
        var everywhere = AddKeymapCard("In every app");
        var taken = AddKeymapCard("Taken over from Windows", "What these keys normally do, and what WinPanel does with them instead.");
        ShowChosen();
        _switches.Add(ShowChosen); // someone chose other ones
        foreach (var (title, keymaps) in FixedKeymaps)
        {
            var card = AddKeymapCard(title);
            foreach (var keymap in keymaps) card.Children.Add(CreateKeymap(keymap));
        }

        void ShowChosen()
        {
            var current = _settings.Current;
            everywhere.Children.Clear();
            everywhere.Children.Add(CreateKeymap(
                !current.SwitchDesktopsWithNumbers ? new Keymap("Go to a desktop", "Off")
                : _keys.IsBlocked ? new Keymap("Go to a desktop", "Off", "Windows didn't allow the panel to use these keys.")
                : new Keymap("Go to a desktop", "Win + 1 to 9", "The 0 key goes to the tenth one.")));
            everywhere.Children.Add(CreateKeymap(new Keymap("Open or close Start", current.WindowsKeyOpensStart ? "Win" : "Ctrl + Esc")));
            bool hasSearch = current.HasSearch && current.SearchShortcut != GlobalShortcut.None;
            everywhere.Children.Add(CreateKeymap(new Keymap("Open or close search", hasSearch ? current.SearchShortcut : "Off",
                hasSearch && _search.IsShortcutTaken ? "Another app already uses this shortcut. Choose a different one on the Search page."
                : "Change it on the Search page.")));

            everywhere.Children.Add(CreateKeymap(!current.HasSwitcher ? new Keymap("Switch between apps", "Off", "Alt + Tab opens Windows' own switcher.")
                : _keys.IsBlocked ? new Keymap("Switch between apps", "Off", "Windows didn't allow the panel to use these keys.")
                : new Keymap("Switch between apps", "Alt + Tab", "Change what it shows on the App Switcher page.")));

            taken.Children.Clear();
            foreach (var keymap in FindTaken()) taken.Children.Add(CreateKeymap(keymap));
            if (taken.Children.Count == 0) taken.Children.Add(CreateRow("Nothing right now", "Windows and your apps have all their keys.", new TextBlock()));
        }
    }

    /// <summary>Shortcuts that do something else in Windows or in apps while the panel has them.</summary>
    private IEnumerable<Keymap> FindTaken()
    {
        var current = _settings.Current;
        if (current.SwitchDesktopsWithNumbers && !_keys.IsBlocked)
            yield return new("Open an app from the taskbar", "Win + 0 to 9", "Now goes to a desktop. To give the keys back, turn off Switch desktops with Win + number.");
        if (current.HasSearch && current.SearchShortcut != GlobalShortcut.None && !_search.IsShortcutTaken)
        {
            string normally = current.SearchShortcut switch
            {
                GlobalShortcut.WinSpace => "Switch the keyboard language",
                GlobalShortcut.AltSpace => "Open the menu of a window",
                _ => "Whatever an app uses it for",
            };
            yield return new(normally, current.SearchShortcut, "Now opens search. To give it back, choose another shortcut on the Search page.");
        }
        if (current.HasSwitcher && !_keys.IsBlocked)
            yield return new("Switch between windows", "Alt + Tab", "Now opens WinPanel's app switcher. To give it back, turn off Replace Alt + Tab on the App Switcher page.");
        if (!current.WindowsKeyOpensStart && !_keys.IsBlocked)
            yield return new("Open Start", "Win", "Now does nothing by itself. To give it back, turn on Windows key opens Start.");
    }

    private StackPanel AddKeymapCard(string title, string? about = null)
    {
        KeymapLists.Children.Add(new TextBlock { Text = title, Style = (Style)FindResource("GroupTitle"), Margin = new Thickness(0, 24, 0, about is null ? 8 : 2) });
        if (about is not null)
            KeymapLists.Children.Add(new TextBlock { Text = about, FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        var rows = new StackPanel { Style = (Style)FindResource("Rows") };
        KeymapLists.Children.Add(new Border { Style = (Style)FindResource("Card"), Child = rows });
        return rows;
    }

    private HeaderedContentControl CreateKeymap(Keymap keymap)
    {
        var keys = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (string part in keymap.Keys.Split(' '))
        {
            if (part == "+") continue; // caps side by side already mean together
            bool isWord = part is "or" or "to" or "Off";
            var text = new TextBlock { Text = part, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            if (isWord) (text.Opacity, text.Margin) = (0.65, new Thickness(6, 0, 2, 0));
            keys.Children.Add(isWord ? text : new Border { Style = (Style)FindResource("KeyCap"), Child = text });
        }
        var row = CreateRow(keymap.Name, keymap.About, keys);
        AutomationProperties.SetName(row, $"{keymap.Name}: {keymap.Keys}");
        return row;
    }
}
