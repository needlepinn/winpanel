using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WinPanel.Flyouts;
using WinPanel.Services;

namespace WinPanel.AppDock;

/// <summary>The right-click menus of the dock.</summary>
internal sealed class DockMenu : StackPanel
{
    private const int MaxTitle = 38, MaxWindows = 12;

    private readonly FlyoutHost _host;

    private DockMenu(FlyoutHost host)
    {
        _host = host;
        MinWidth = 190;
        KeyboardNavigation.SetDirectionalNavigation(this, KeyboardNavigationMode.Cycle);
    }

    /// <summary>Only the open windows of an app, to choose one.</summary>
    public static DockMenu ForWindows(FlyoutHost host, DockApp app, DockService service)
    {
        var menu = new DockMenu(host);
        menu.AddWindows(app, service);
        return menu;
    }

    public static DockMenu ForApp(FlyoutHost host, DockApp app, DockService service)
    {
        var menu = new DockMenu(host);
        bool isRunning = app.Windows.Count > 0;
        if (isRunning)
        {
            menu.AddWindows(app, service);
            menu.AddLine();
        }
        menu.Add("\uE8A7", "Open New Instance", () => service.Open(app));
        if (app.IsPinned) menu.Add("\uE77A", "Remove from Dock", () => service.SetPinned(app, false));
        else menu.Add("\uE718", "Keep in Dock", () => service.SetPinned(app, true));
        if (!isRunning) return menu;

        menu.AddLine();
        var windows = app.Windows;
        if (windows.Any(window => !AppWindows.IsMinimized(window)))
            menu.Add("\uE921", windows.Count == 1 ? "Minimize" : "Minimize All", () => ForEach(AppWindows.Minimize));
        menu.Add("\uE711", windows.Count == 1 ? "Close Window" : $"Close {windows.Count} Windows",
            () => ForEach(AppWindows.Close), "RedMenuButton");

        var programs = AppProcesses.Of(windows);
        if (programs.Count == 0) return menu; // File Explorer
        bool canEnd = programs.All(AppProcesses.CanEnd);
        var end = menu.Add("\uE71A", "End Task", () => { foreach (uint program in programs) AppProcesses.End(program); }, "RedMenuButton");
        end.IsEnabled = canEnd;
        end.ToolTip = canEnd ? "Ends the app right away, without saving" : "This app runs as administrator. Use Task Manager to end it.";
        ToolTipService.SetShowOnDisabled(end, true);
        return menu;

        void ForEach(Action<IntPtr> action)
        {
            foreach (IntPtr window in windows) action(window);
        }
    }

    public static DockMenu ForBin(FlyoutHost host, bool hasItems)
    {
        var menu = new DockMenu(host);
        menu.Add("\uE8A7", "Open", RecycleBin.Open);
        menu.AddLine();
        menu.Add("\uE74D", "Empty Recycle Bin…", () => _ = RecycleBin.EmptyAsync(), "RedMenuButton").IsEnabled = hasItems;
        return menu;
    }

    public static DockMenu ForDock(FlyoutHost host, SettingsStore settings, Action openSettings)
    {
        var menu = new DockMenu(host);
        var current = settings.Current;
        menu.Add(current.DockAutoHide ? "\uE7B3" : "\uED1A", current.DockAutoHide ? "Turn Hiding Off" : "Turn Hiding On", () =>
        {
            current.DockAutoHide = !current.DockAutoHide;
            settings.Save();
        });
        menu.AddLine();
        menu.Add("\uE713", "Dock Settings…", openSettings);
        return menu;
    }

    private void AddWindows(DockApp app, DockService service)
    {
        IntPtr front = AppWindows.Foreground();
        foreach (IntPtr window in app.Windows.Take(MaxWindows))
        {
            string title = AppWindows.Title(window);
            if (title.Length > MaxTitle) title = title[..(MaxTitle - 1)].TrimEnd() + "…";
            string icon = window == front ? "\uE73E" : AppWindows.IsMinimized(window) ? "\uE921" : "\uE737";
            Add(icon, title, () => service.Activate(window));
        }
    }

    private void AddLine() => Children.Add(new Separator
    {
        Background = (Brush)Application.Current.FindResource("CardBorderBrush"),
        Margin = new Thickness(8, 4, 8, 4),
    });

    private Button Add(string icon, string text, Action action, string style = "IconMenuButton")
    {
        var button = new Button { Tag = icon, Content = text, Style = (Style)Application.Current.FindResource(style) };
        button.Click += (_, _) => { _host.Close(); action(); };
        Children.Add(button);
        return button;
    }
}
