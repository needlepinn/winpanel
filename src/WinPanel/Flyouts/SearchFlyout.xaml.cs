using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using WinPanel.Search;

namespace WinPanel.Flyouts;

/// <summary>One field that finds apps, windows, files, settings and answers.</summary>
public partial class SearchFlyout : UserControl, IHandlesEscape
{
    private const int FilesInAll = 6;

    private readonly SearchService _search;
    private readonly FlyoutHost _host;
    private readonly Action _leave;
    private readonly DispatcherTimer _pause = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private SearchScope _scope;
    private List<SearchResult> _files = [];
    private bool _hasNoIndex, _isFindingFiles, _hasChosen, _opensWhenFound, _isSettingScope;
    private SearchResult? _asked;
    private long _askedAt;

    /// <param name="leave">Closes search without opening anything.</param>
    public SearchFlyout(SearchService search, FlyoutHost host, Action leave, bool hasFiles, bool hasSettings)
    {
        _leave = leave;
        _search = search;
        _host = host;
        InitializeComponent();
        FilesScope.Visibility = hasFiles ? Visibility.Visible : Visibility.Collapsed;
        SettingsScope.Visibility = hasSettings ? Visibility.Visible : Visibility.Collapsed;
        _pause.Tick += (_, _) => _ = FindFilesAsync();
        Loaded += (_, _) =>
        {
            Field.Focus();
            // The windows of acrylic and mica grow with the list. Doing that on every frame makes typed letters wait.
            Body.IsSmooth = Window.GetWindow(this) is { AllowsTransparency: true };
            _search.AppsChanged += Show;
            _ = _search.ReadAppsAsync();
        };
        Unloaded += (_, _) =>
        {
            _pause.Stop();
            _search.AppsChanged -= Show;
        };
        ShowHint();
        Show();
    }

    /// <summary>Clears the field first, as in macOS.</summary>
    public bool OnEscape()
    {
        if (_asked is not null) Show();
        else if (Field.Text.Length > 0) Field.Clear();
        else if (_scope != SearchScope.All) SetScope(SearchScope.All);
        else _leave();
        return true;
    }

    private void OnTyped(object sender, TextChangedEventArgs e)
    {
        _hasChosen = _opensWhenFound = false;
        ShowHint();
        FindFilesSoon();
        Show();
    }

    // Click would miss screen readers.
    private void OnScopeChanged(object sender, RoutedEventArgs e)
    {
        if (_isSettingScope) return;
        var scope = sender == AppsScope ? SearchScope.Apps : sender == FilesScope ? SearchScope.Files : SearchScope.Settings;
        SetScope(((ToggleButton)sender).IsChecked == true ? scope : SearchScope.All);
        Field.Focus(); // typing always searches
    }

    private void SetScope(SearchScope scope)
    {
        _scope = scope;
        _hasChosen = _opensWhenFound = false;
        _isSettingScope = true;
        AppsScope.IsChecked = scope == SearchScope.Apps;
        FilesScope.IsChecked = scope == SearchScope.Files;
        SettingsScope.IsChecked = scope == SearchScope.Settings;
        _isSettingScope = false;
        ShowHint();
        FindFilesSoon();
        Show();
    }

    private void ShowHint()
    {
        Hint.Visibility = Field.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Hint.Text = _scope switch
        {
            SearchScope.Apps => "Search apps",
            SearchScope.Files => "Search files and folders",
            SearchScope.Settings => "Search settings and actions",
            _ => "Search",
        };
    }

    private void FindFilesSoon()
    {
        _pause.Stop();
        _isFindingFiles = _search.CanFindFiles(Field.Text, _scope);
        // The ones that still fit stay until the new ones are there, so that the list doesn't jump.
        _files = _isFindingFiles ? _files.Where(file => SearchMatch.Rank(file.Title, Field.Text) is not null).ToList() : [];
        if (_isFindingFiles) _pause.Start();
    }

    private async Task FindFilesAsync()
    {
        _pause.Stop();
        string typed = Field.Text;
        var scope = _scope;
        var files = await _search.FindFilesAsync(typed);
        if (typed != Field.Text || scope != _scope) return; // someone typed on
        _hasNoIndex = files is null;
        _files = files ?? [];
        _isFindingFiles = false;
        if (_asked is not null) return;
        Show();
        if (_opensWhenFound && List.SelectedItem is SearchResult result) Open(result);
        _opensWhenFound = false;
    }

    private void Show()
    {
        _asked = null;
        string typed = Field.Text.Trim();
        var chosen = _hasChosen ? List.SelectedItem as SearchResult : null;
        var list = _search.Find(typed, _scope);
        bool isOnlyWeb = list.Count == 0;
        foreach (var file in _files) file.Header = null;
        SearchService.AddSection(list, "Files", _files, _scope == SearchScope.All ? FilesInAll : int.MaxValue);
        isOnlyWeb &= list.Count == 0;
        if (_scope == SearchScope.All) list.AddRange(_search.FindWeb(typed));

        List.ItemsSource = list;
        // Something better than the web can still turn up while the files load.
        List.SelectedItem = list.FirstOrDefault(result => chosen is not null && result.Title == chosen.Title && result.Detail == chosen.Detail)
            ?? (typed.Length == 0 || (isOnlyWeb && _isFindingFiles) ? null : list.FirstOrDefault());
        if (list.Count > 0) List.ScrollIntoView(List.SelectedItem ?? list[0]);
        ShowCompletion();

        Message.Text = list.Count > 0 || _isFindingFiles ? ""
            : _scope == SearchScope.Files && _hasNoIndex ? "Files can't be found while the Windows Search service is off."
            : typed.Length > 0 ? $"No Results for “{typed}”"
            : _scope == SearchScope.Files ? "Type a name to find files and folders."
            : _scope == SearchScope.Apps ? "Finding Your Apps…" : "";
        Message.Visibility = Message.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        List.Visibility = list.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Results.Visibility = list.Count > 0 || Message.Text.Length > 0 || (typed.Length > 0 && _isFindingFiles && Results.IsVisible)
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnSelected(object sender, SelectionChangedEventArgs e)
    {
        var result = List.SelectedItem as SearchResult;
        Keys.Visibility = result is null ? Visibility.Collapsed : Visibility.Visible;
        if (result is null) return;
        Keys.Text = _asked is not null ? $"Press Enter to {_asked.Title.ToLower()}, or Esc to go back"
            : $"Enter to {result.Verb}" + (result.Path is null ? "" : "     Ctrl + Enter to show it in its folder");
        ShowCompletion();
        // The field keeps the focus, so screen readers don't notice the selection by themselves.
        UIElementAutomationPeer.FromElement(Field)?.RaiseNotificationEvent(AutomationNotificationKind.Other,
            AutomationNotificationProcessing.MostRecent, result.FullName, "search-selection");
    }

    /// <summary>Shows the rest of the selected name after what was typed.</summary>
    private void ShowCompletion()
    {
        string typed = Field.Text;
        string? rest = _asked is null && Field.CaretIndex == typed.Length && List.SelectedItem is SearchResult result
            ? SearchMatch.Rest(result.Title, typed) : null;
        // A long text scrolls inside the field, and then they would not line up.
        if (typed.Length > 30) rest = null;
        (Typed.Text, Rest.Text) = rest is null ? ("", "") : (typed, rest);
    }

    private void OnCaretMoved(object sender, RoutedEventArgs e) => ShowCompletion();

    private void OnKey(object sender, KeyEventArgs e)
    {
        bool isCtrl = Keyboard.Modifiers == ModifierKeys.Control, isInField = Field.IsKeyboardFocused;
        switch (e.Key)
        {
            case Key.Down: Move(1); break;
            case Key.Up: Move(-1); break;
            case Key.PageDown: Move(8); break;
            case Key.PageUp: Move(-8); break;
            case Key.Enter when !isInField: return; // on one of the buttons
            case Key.Enter when e.IsRepeat: break;
            case Key.Enter when List.SelectedItem is SearchResult { Path: { } path } && isCtrl: ShowInFolder(path); break;
            case Key.Enter when List.SelectedItem is SearchResult result: Open(result); break;
            case Key.Enter: _opensWhenFound = _isFindingFiles; break;
            case Key.Tab or Key.Right when isInField && Rest.Text.Length > 0 && Keyboard.Modifiers == ModifierKeys.None:
                Field.Text = ((SearchResult)List.SelectedItem).Title;
                Field.CaretIndex = Field.Text.Length;
                break;
            case Key.D1 when isCtrl: Toggle(AppsScope, SearchScope.Apps); break;
            case Key.D2 when isCtrl: Toggle(FilesScope, SearchScope.Files); break;
            case Key.D3 when isCtrl: Toggle(SettingsScope, SearchScope.Settings); break;
            default: return;
        }
        e.Handled = true;

        void Toggle(UIElement button, SearchScope scope)
        {
            if (button.IsVisible) SetScope(_scope == scope ? SearchScope.All : scope);
        }
    }

    private void Move(int by)
    {
        if (List.Items.Count == 0) return;
        _hasChosen = true;
        List.SelectedIndex = Math.Clamp(List.SelectedIndex + by, 0, List.Items.Count - 1);
        List.ScrollIntoView(List.SelectedItem);
    }

    // On release, as buttons do.
    private void OnItemClick(object sender, MouseButtonEventArgs e)
    {
        for (var node = e.OriginalSource as DependencyObject; node is not null; node = VisualTreeHelper.GetParent(node))
        {
            if (node is ScrollBar) return;
            if (node is not ListBoxItem { DataContext: SearchResult result }) continue;
            Open(result);
            return;
        }
    }

    private void Open(SearchResult result)
    {
        if (result.Question is not null && _asked is null)
        {
            Ask(result);
            return;
        }
        if (_asked is not null)
        {
            const int doubleClick = 600; // the second click of a double-click is not an answer
            if (Environment.TickCount64 - _askedAt < doubleClick) return;
            result = _asked;
        }
        if (!Try(result.Run, result.Title)) return;
        if (result.Id is { } id) _search.History.Count(id);
        _host.Close();
    }

    private void Ask(SearchResult result)
    {
        _asked = result;
        _askedAt = Environment.TickCount64;
        var question = new SearchResult(result.Question!, result.Verb, result.Run)
        {
            Glyph = result.Glyph, IsRed = true, Detail = "Open apps will close. Save your work first.",
        };
        List.ItemsSource = new[] { question };
        List.SelectedIndex = 0;
        ShowCompletion();
    }

    private void ShowInFolder(string path)
    {
        if (Try(() => Process.Start("explorer.exe", $"/select,\"{path}\""), path)) _host.Close();
    }

    private bool Try(Action action, string name)
    {
        const int cancelled = 1223;
        try
        {
            action();
            return true;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == cancelled) { } // the user said no to Windows' permission prompt
        catch (Exception e) when (e is Win32Exception or COMException or IOException)
        {
            Show();
            Message.Text = $"“{name}” didn't work. {e.Message}";
            Message.Visibility = Visibility.Visible;
        }
        return false;
    }
}
