using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using WinPanel.AppDock;
using WinPanel.Docking;

namespace WinPanel;

/// <summary>Keeps bars and docks on every monitor, or only on the main one, as monitors come and go.</summary>
public sealed class PanelBars : IDisposable
{
    private readonly PanelServices _services;
    private readonly Dictionary<string, Window> _bars = [], _docks = [];
    // Windows reports several changes in a row while it rearranges the monitors.
    private readonly DispatcherTimer _settle = new() { Interval = TimeSpan.FromMilliseconds(500) };

    public PanelBars(PanelServices services)
    {
        _services = services;
        _settle.Tick += (_, _) => Update();
        services.Settings.Changed += Update;
        services.Search.Requested += ToggleSearch;
        SystemEvents.DisplaySettingsChanged += OnDisplaysChanged;
        Update();
    }

    private void Update()
    {
        _settle.Stop();
        var monitors = Monitors.List();
        if (monitors.Count == 0) return; // for a moment, such as while the PC wakes up

        var current = _services.Settings.Current;
        Keep(_bars, m => current.ShowOnAllMonitors || m.IsMain, name => new PanelWindow(_services, name));
        Keep(_docks, m => current.HasDock && (current.DockOnAllMonitors || m.IsMain), name => new DockWindow(_services, name));

        void Keep(Dictionary<string, Window> windows, Func<MonitorDetails, bool> isWanted, Func<string, Window> create)
        {
            var wanted = monitors.Where(isWanted).Select(m => m.Name).ToHashSet();
            foreach (string name in windows.Keys.Except(wanted).ToList())
            {
                windows[name].Close();
                windows.Remove(name);
            }
            foreach (string name in wanted.Except(windows.Keys).ToList())
            {
                var window = create(name);
                windows.Add(name, window);
                window.Show();
            }
        }
    }

    /// <summary>Opens search on the display that people are using, or closes it wherever it is.</summary>
    private void ToggleSearch()
    {
        var bars = _bars.Values.OfType<PanelWindow>().ToList();
        IntPtr front = AppWindows.Foreground();
        var monitors = Monitors.List();
        var active = front == IntPtr.Zero || AppWindows.IsDesktop(front) ? null : monitors.FirstOrDefault(m => m.Handle == Monitors.Of(front));
        var main = monitors.FirstOrDefault(m => m.IsMain);
        var bar = bars.FirstOrDefault(b => b.IsSearching) ?? Find(active) ?? Find(main) ?? bars.FirstOrDefault();
        bar?.ToggleSearch();

        PanelWindow? Find(MonitorDetails? monitor) => monitor is null ? null : _bars.GetValueOrDefault(monitor.Name) as PanelWindow;
    }

    private void OnDisplaysChanged(object? sender, EventArgs e) => _settle.Dispatcher.BeginInvoke(() =>
    {
        _settle.Stop();
        _settle.Start();
    });

    /// <summary>Closes every bar and dock, which gives their strips of the screen back to Windows.</summary>
    public void Dispose()
    {
        _settle.Stop();
        SystemEvents.DisplaySettingsChanged -= OnDisplaysChanged;
        _services.Settings.Changed -= Update;
        _services.Search.Requested -= ToggleSearch;
        foreach (var window in _bars.Values.Concat(_docks.Values)) window.Close();
        _bars.Clear();
        _docks.Clear();
    }
}
