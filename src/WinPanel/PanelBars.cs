using System.Windows.Threading;
using Microsoft.Win32;
using WinPanel.Docking;

namespace WinPanel;

/// <summary>Keeps a bar on every monitor, or only on the main one, as monitors come and go.</summary>
public sealed class PanelBars : IDisposable
{
    private readonly PanelServices _services;
    private readonly Dictionary<string, PanelWindow> _bars = [];
    // Windows reports several changes in a row while it rearranges the monitors.
    private readonly DispatcherTimer _settle = new() { Interval = TimeSpan.FromMilliseconds(500) };

    public PanelBars(PanelServices services)
    {
        _services = services;
        _settle.Tick += (_, _) => Update();
        services.Settings.Changed += Update;
        services.OverviewKey.Pressed += OnOverviewKey;
        SystemEvents.DisplaySettingsChanged += OnDisplaysChanged;
        Update();
    }

    private void Update()
    {
        _settle.Stop();
        var monitors = Monitors.List();
        if (monitors.Count == 0) return; // for a moment, such as while the PC wakes up

        bool everywhere = _services.Settings.Current.ShowOnAllMonitors;
        var wanted = monitors.Where(m => everywhere || m.IsMain).Select(m => m.Name).ToHashSet();
        foreach (string name in _bars.Keys.Except(wanted).ToList())
        {
            _bars[name].Close();
            _bars.Remove(name);
        }
        foreach (string name in wanted.Except(_bars.Keys).ToList())
        {
            var bar = new PanelWindow(_services, name);
            _bars.Add(name, bar);
            bar.Show();
        }
    }

    // The keys belong to no bar, so use the monitor with the pointer.
    private void OnOverviewKey()
    {
        var bar = _bars.GetValueOrDefault(Monitors.AtPointer()?.Name ?? "") ?? _bars.Values.FirstOrDefault();
        bar?.ToggleOverview();
    }

    private void OnDisplaysChanged(object? sender, EventArgs e) => _settle.Dispatcher.BeginInvoke(() =>
    {
        _settle.Stop();
        _settle.Start();
    });

    /// <summary>Closes every bar, which gives its strip of the screen back to Windows.</summary>
    public void Dispose()
    {
        _settle.Stop();
        SystemEvents.DisplaySettingsChanged -= OnDisplaysChanged;
        _services.Settings.Changed -= Update;
        _services.OverviewKey.Pressed -= OnOverviewKey;
        foreach (var bar in _bars.Values) bar.Close();
        _bars.Clear();
    }
}
