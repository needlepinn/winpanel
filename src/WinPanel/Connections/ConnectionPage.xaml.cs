using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using WinPanel.Appearance;

namespace WinPanel.Connections;

/// <summary>Lists networks or devices, and connects, pairs and disconnects them in place.</summary>
public partial class ConnectionPage : UserControl
{
    private readonly IConnectionSource _source;
    private readonly Action _closeFlyout;
    private readonly ObservableCollection<ConnectionItem> _items = [];
    private readonly HashSet<ConnectionItem> _appeared = [];
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool _reading, _searching, _searchedOnce;
    private Func<Task>? _noticeAction;

    public event Action? BackRequested;

    public ConnectionPage(IConnectionSource source, Action closeFlyout)
    {
        _source = source;
        _closeFlyout = closeFlyout;
        InitializeComponent();
        Title.Text = source.Title;
        SettingsButton.Content = source.SettingsText;
        Rows.ItemsSource = _items;

        _timer.Tick += (_, _) => Refresh();
        Loaded += (_, _) =>
        {
            BackButton.Focus();
            _timer.Start();
            Refresh();
            Search();
        };
        Unloaded += (_, _) =>
        {
            _timer.Stop();
            foreach (var item in _items) item.Answer(null);
            _source.Dispose();
        };
    }

    private async void Refresh() => await RefreshAsync();

    private async Task RefreshAsync()
    {
        if (_reading) return;
        _reading = true;
        try { Show(await _source.ReadAsync()); }
        finally { _reading = false; }
    }

    private void Show(ConnectionList list)
    {
        MinHeight = 0;
        var entries = list.Entries.OrderBy(e => e.Rank)
            .ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

        // Rows in use stay, also when a scan misses them for a moment.
        foreach (var gone in _items.Where(i => !i.IsBusy && !i.IsExpanded && entries.All(e => e.Id != i.Entry.Id)).ToList())
            _items.Remove(gone);

        // Rows would jump away from under the pointer, so they only move when none is open.
        bool canMove = !_items.Any(i => i.IsExpanded || i.IsBusy);
        for (int i = 0; i < entries.Count; i++)
        {
            var item = _items.FirstOrDefault(x => x.Entry.Id == entries[i].Id);
            if (item is null) _items.Insert(canMove ? Math.Min(i, _items.Count) : _items.Count, new ConnectionItem(entries[i]));
            else
            {
                item.Update(entries[i]);
                int from = _items.IndexOf(item);
                if (canMove && from != i && i < _items.Count) _items.Move(from, i);
            }
        }

        var notice = list.Notice;
        if (notice is null && _items.Count == 0)
            notice = new ConnectionNotice(_searching || !_searchedOnce ? "Looking nearby…" : "Nothing found nearby.");
        Notice.Visibility = notice is null ? Visibility.Collapsed : Visibility.Visible;
        NoticeText.Text = notice?.Text;
        NoticeButton.Content = notice?.Action;
        NoticeButton.Visibility = notice?.Action is null ? Visibility.Collapsed : Visibility.Visible;
        _noticeAction = notice?.RunAsync;
    }

    private async void Search()
    {
        if (_searching) return;
        _searching = true;
        SearchButton.IsEnabled = false;
        Searching.Visibility = Visibility.Visible;
        try { await _source.SearchAsync(); }
        finally
        {
            (_searching, _searchedOnce) = (false, true);
            SearchButton.IsEnabled = true;
            Searching.Visibility = Visibility.Collapsed;
        }
        await RefreshAsync();
    }

    private static ConnectionItem ItemOf(object sender) => (ConnectionItem)((FrameworkElement)sender).DataContext;

    // Rows load again when they move, so only new ones fade in.
    private void OnRowLoaded(object sender, RoutedEventArgs e)
    {
        if (_appeared.Add(ItemOf(sender))) Motion.Appear((UIElement)sender, fromY: 8);
    }

    private void OnRowClick(object sender, RoutedEventArgs e)
    {
        var clicked = ItemOf(sender);
        bool expand = !clicked.IsExpanded;
        foreach (var item in _items.Where(i => i.IsExpanded && i != clicked)) item.SetExpanded(false);
        clicked.SetExpanded(expand);
    }

    private void OnActionClick(object sender, RoutedEventArgs e) =>
        Act(ItemOf(sender), (PasswordBox)((Button)sender).Tag);

    private void OnInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        Act(ItemOf(sender), (PasswordBox)sender);
    }

    private async void Act(ConnectionItem item, PasswordBox input)
    {
        string text = input.Password;
        if (item.WantsInput && text.Length == 0)
        {
            input.Focus();
            return;
        }
        if (item.IsPrompting)
        {
            input.Clear();
            item.Answer(text);
            return;
        }
        if (item.IsBusy) return;

        string? password = item.WantsInput ? text : null;
        item.Begin();
        ConnectionResult result;
        try { result = await _source.ActAsync(item.Entry.Id, password, item); }
        catch (Exception e) { result = new ConnectionResult(e.Message); } // show it here instead of ending the panel
        input.Clear();
        item.End(result);
        await RefreshAsync();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => ItemOf(sender).Answer(null);

    private void OnInputVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => { ((PasswordBox)sender).Focus(); });
    }

    private async void OnNoticeClick(object sender, RoutedEventArgs e)
    {
        if (_noticeAction is not { } run) return;
        NoticeButton.IsEnabled = false;
        try { await run(); }
        finally { NoticeButton.IsEnabled = true; }
        await RefreshAsync();
        Search();
    }

    private void OnBackClick(object sender, RoutedEventArgs e) => BackRequested?.Invoke();
    private void OnSearchClick(object sender, RoutedEventArgs e) => Search();

    private void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        _closeFlyout();
        _source.OpenSettings();
    }
}
