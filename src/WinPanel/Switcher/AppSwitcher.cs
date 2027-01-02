using System.Runtime.InteropServices;
using System.Windows.Threading;
using WinPanel.AppDock;
using WinPanel.Docking;
using WinPanel.Notifications;
using WinPanel.Services;

namespace WinPanel.Switcher;

/// <summary>Switches between apps with Alt + Tab, in place of Windows' own switcher.</summary>
public sealed class AppSwitcher : IDisposable
{
    private readonly SettingsStore _settings;
    private readonly SwitcherKeys _keys;
    private readonly AppDirectory _apps;
    private readonly NotificationCenter _notifications;
    private readonly Action<IntPtr> _activate;
    private readonly DispatcherTimer _showSoon = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(100) }; // not for a quick press
    private readonly DispatcherTimer _altWatch = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _previewSoon = new(DispatcherPriority.Input);
    private readonly DispatcherTimer _pointSoon = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(120) };
    private RecentWindows? _recent;
    private SwitcherWindow? _window;
    private PreviewsWindow? _previews;
    private MonitorDetails? _monitor;
    private List<SwitcherEntry> _entries = [];
    private int _chosen, _pointed;
    private int _chosenPreview = -1; // none
    private bool _isOpen, _isPrepared, _hadPreviews;

    /// <param name="activate">Brings a window to the front.</param>
    public AppSwitcher(SettingsStore settings, SwitcherKeys keys, AppDirectory apps, NotificationCenter notifications, Action<IntPtr> activate)
    {
        (_settings, _keys, _apps, _notifications, _activate) = (settings, keys, apps, notifications, activate);
        var dispatcher = Dispatcher.CurrentDispatcher;
        keys.Pressed += (step, isRepeat) => dispatcher.BeginInvoke(DispatcherPriority.Send, () => OnPressed(step, isRepeat));
        _showSoon.Tick += (_, _) => Show();
        _altWatch.Tick += (_, _) => CheckAlt();
        _previewSoon.Tick += (_, _) => ShowPreviews();
        _pointSoon.Tick += (_, _) => Choose(_pointed);
    }

    public bool IsRunning
    {
        set
        {
            if (value == _recent is not null) return;
            if (value)
            {
                _recent = new RecentWindows();
                _recent.Changed += PrepareSoon;
                _apps.AppsRead += PrepareSoon;
                _apps.IconLoaded += ShowIcons;
                PrepareSoon();
                return;
            }
            Close();
            _apps.AppsRead -= PrepareSoon;
            _apps.IconLoaded -= ShowIcons;
            _recent!.Dispose();
            _recent = null;
        }
    }

    public void Dispose() => IsRunning = false;

    // Finding apps and loading their icons takes a moment, so it happens before someone needs them.
    private void PrepareSoon() => Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
    {
        foreach (var windows in _apps.Group(AppWindows.List())) _apps.Get(windows.Key);
        if (!_isPrepared && _apps.IsRead && !_isOpen) PrepareWindow();
    });

    // The first window takes several times as long as the next ones, so nobody gets to see that one.
    private void PrepareWindow()
    {
        if (Monitors.List().FirstOrDefault(monitor => monitor.IsMain) is not { } monitor) return;
        _isPrepared = true;
        var window = new SwitcherWindow(FindEntries(AppWindows.List(), out _), _settings.Current, monitor) { Opacity = 0, IsHitTestVisible = false };
        window.ContentRendered += (_, _) => window.Close();
        window.Show();
    }

    private void ShowIcons() => _window?.ShowIcons();

    private void OnPressed(SwitcherStep step, bool isRepeat)
    {
        if (_recent is null) return;
        switch (step)
        {
            case SwitcherStep.Choose: Finish(); break;
            case SwitcherStep.Cancel: Close(); break;
            case SwitcherStep.Left or SwitcherStep.Right when _chosenPreview >= 0:
                int next = _chosenPreview + (step == SwitcherStep.Right ? 1 : -1);
                if (next >= 0 && next < _previews!.Count) ChoosePreview(next);
                break;
            case SwitcherStep.Up or SwitcherStep.Down when _settings.Current.SwitcherShowsPreviews:
                MoveRow(step == SwitcherStep.Down ? 1 : -1);
                break;
            default:
                int by = step is SwitcherStep.Next or SwitcherStep.Right or SwitcherStep.Down ? 1 : -1;
                if (_isOpen) Move(by, isRepeat);
                else Open(by);
                break;
        }
    }

    // Down goes from the icon to the previews, and up goes back.
    private void MoveRow(int by)
    {
        if (_window is null) return;
        if (_chosenPreview >= 0)
        {
            int beside = _previews!.FindBeside(_chosenPreview, by);
            if (beside >= 0 || by < 0) ChoosePreview(beside);
        }
        else if (by > 0)
        {
            if (_previews is null) ShowPreviews();
            ChoosePreview(0);
        }
    }

    private void Open(int by)
    {
        _isOpen = true;
        _altWatch.Start();
        var windows = _recent!.Sort(AppWindows.List());
        _entries = FindEntries(windows, out int current);
        if (_entries.Count == 0) return;
        _chosen = current >= 0 ? Wrap(current + by) : by > 0 ? 0 : _entries.Count - 1;
        _showSoon.Start();
    }

    /// <param name="windows">The one used last comes first.</param>
    /// <param name="current">Which one people are using, or -1.</param>
    private List<SwitcherEntry> FindEntries(List<IntPtr> windows, out int current)
    {
        IntPtr front = AppWindows.Foreground();
        if (!windows.Contains(front)) front = AppWindows.Owner(front); // a dialog
        if (AppWindows.IsMinimized(front)) front = IntPtr.Zero; // it keeps the focus when nothing else takes it

        bool showsWindows = _settings.Current.SwitcherShowsWindows;
        var found = new List<(SwitcherEntry Entry, int Place)>();
        current = -1;
        IntPtr currentWindow = IntPtr.Zero;
        foreach (var group in _apps.Group(windows))
        {
            if (_apps.Get(group.Key) is not { } app) continue;
            int badge = _settings.Current.SwitcherShowsBadges ? _notifications.CountNew(app.Address) : 0;
            foreach (IntPtr[] shown in showsWindows ? group.Select(window => new[] { window }) : [[.. group]])
            {
                found.Add((new SwitcherEntry(app, showsWindows ? AppWindows.Title(shown[0]) : app.Name, shown, badge), windows.IndexOf(shown[0])));
                badge = 0; // once for each app
            }
            if (group.Contains(front)) currentWindow = showsWindows ? front : group.First();
        }
        var entries = found.OrderBy(item => item.Place).Select(item => item.Entry).ToList();
        if (currentWindow != IntPtr.Zero) current = entries.FindIndex(entry => entry.Windows[0] == currentWindow);
        return entries;
    }

    private void Move(int by, bool isRepeat)
    {
        if (_entries.Count == 0) return;
        // Holding the key stops at the end, so that nobody rushes past it.
        int next = isRepeat ? Math.Clamp(_chosen + by, 0, _entries.Count - 1) : Wrap(_chosen + by);
        Choose(next);
    }

    private int Wrap(int index) => (index + _entries.Count) % _entries.Count;

    private void Choose(int index)
    {
        _pointSoon.Stop();
        if (index == _chosen) return;
        _chosen = index;
        ClosePreviews();
        _window?.Choose(index);
        if (_window is not null) PreviewSoon();
    }

    // The way from an icon to a preview can cross other icons, so once there are previews, the pointer has to stay on an icon.
    private void OnPointed(int index)
    {
        if (index == _chosen && _chosenPreview >= 0) ChoosePreview(-1);
        if (index < 0 || index == _chosen) _pointSoon.Stop();
        else if (_previews is null) Choose(index);
        else if (!_pointSoon.IsEnabled || index != _pointed)
        {
            _pointed = index;
            _pointSoon.Stop();
            _pointSoon.Start();
        }
    }

    private void OnPreviewPointed(int index)
    {
        _pointSoon.Stop();
        if (index >= 0) ChoosePreview(index);
    }

    /// <param name="index">-1 for the icon itself.</param>
    private void ChoosePreview(int index)
    {
        if (index == _chosenPreview || _previews is null) return;
        _chosenPreview = index;
        _previews.Choose(index);
    }

    // Someone who already waited for previews wants to see those of the next app sooner.
    private void PreviewSoon()
    {
        if (!_settings.Current.SwitcherShowsPreviews) return;
        _previewSoon.Stop();
        _previewSoon.Interval = TimeSpan.FromMilliseconds(_hadPreviews ? 150 : 400);
        _previewSoon.Start();
    }

    private void ShowPreviews()
    {
        _previewSoon.Stop();
        if (_window is null || _monitor is null) return;
        _hadPreviews = true;
        _previews = new PreviewsWindow(_entries[_chosen], _window, _chosen, _settings.Current, _monitor);
        _previews.Pointed += OnPreviewPointed;
        _previews.Clicked += index =>
        {
            ChoosePreview(index);
            _keys.Close();
            Finish();
        };
        _previews.Show();
    }

    private void ClosePreviews()
    {
        _previewSoon.Stop();
        _pointSoon.Stop();
        _chosenPreview = -1;
        _previews?.Close();
        _previews = null;
    }

    private void Show()
    {
        _showSoon.Stop();
        if ((AppWindows.Display() ?? Monitors.List().FirstOrDefault(monitor => monitor.IsMain)) is not { } monitor) return;
        _monitor = monitor;
        _window = new SwitcherWindow(_entries, _settings.Current, monitor);
        _window.Pointed += OnPointed;
        _window.Clicked += index =>
        {
            Choose(index);
            _keys.Close();
            Finish();
        };
        _window.Choose(_chosen);
        _window.Show();
        PreviewSoon();
    }

    private void Finish()
    {
        if (!_isOpen) return;
        if (_pointSoon.IsEnabled) Choose(_pointed);
        var chosen = _entries.ElementAtOrDefault(_chosen);
        int window = Math.Max(_chosenPreview, 0);
        Close();
        if (chosen is null) return;
        WindowsKeys.PressNothing(); // only the program with the latest input may move the focus
        _activate(AppWindows.LastPopup(chosen.Windows[window]));
    }

    private void Close()
    {
        _isOpen = _hadPreviews = false;
        ClosePreviews();
        _showSoon.Stop();
        _altWatch.Stop();
        _window?.Close();
        _window = null;
        _entries = [];
    }

    // Windows keeps keys to itself while it asks for permission or is locked, so the release of Alt can get lost.
    private void CheckAlt()
    {
        const int alt = 0x12;
        if (GetAsyncKeyState(alt) < 0) return;
        _keys.Close();
        Close();
    }

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
}
