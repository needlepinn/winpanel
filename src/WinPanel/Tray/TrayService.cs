using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Threading;

namespace WinPanel.Tray;

/// <summary>Keeps the list of tray icons. Everything here happens on the UI thread.</summary>
public sealed class TrayService : IDisposable
{
    // Windows' own icons for sound and power. The status icons on the bar already show both.
    private static readonly Guid[] LeftOut =
        [new("7820AE73-23E3-4229-82C1-E41CB67D5B9C"), new("7820AE75-23E3-4229-82C1-E41CB67D5B9C")];

    private readonly WindowPlacer _placer = new();
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    // Apps that crash don't remove their icons.
    private readonly DispatcherTimer _cleanUp = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly List<TrayIcon> _all = [];
    private TrayListener? _listener;

    /// <summary>The icons that their apps want to show.</summary>
    public ObservableCollection<TrayIcon> Icons { get; } = [];

    public TrayService() => _cleanUp.Tick += (_, _) => RemoveWhere(icon => !icon.Exists);

    public bool IsRunning
    {
        set
        {
            if (value == _listener is not null) return;
            if (value)
            {
                _listener = new TrayListener(message => _dispatcher.BeginInvoke(() => Receive(message)));
                _cleanUp.Start();
                TrayListener.AskForIcons();
            }
            else
            {
                _listener!.Dispose();
                _listener = null;
                _cleanUp.Stop();
                RemoveWhere(_ => true);
            }
        }
    }

    /// <summary>Passes a click on to the app, and keeps what it opens in sight.</summary>
    /// <param name="popup">Where the panel's popup is, in pixels, if it stays open.</param>
    public void Click(TrayIcon icon, TrayClick click, Int32Rect? popup = null)
    {
        _placer.Watch(icon.Process, popup);
        icon.Send(click);
    }

    private void Receive(TrayMessage message)
    {
        if (_listener is null) return; // it was still on its way when this stopped
        if (LeftOut.Contains(message.Guid)) return;
        var icon = _all.Find(i => i.Window == message.Window && i.Id == message.Id);
        switch (message.Action)
        {
            case TrayAction.Remove when icon is not null:
                RemoveWhere(i => i == icon);
                break;
            case TrayAction.SetVersion when icon is not null:
                icon.Version = message.Version;
                break;
            // An app that was already running may only mention changes.
            case TrayAction.Add or TrayAction.Change:
                if (icon is null) _all.Add(icon = new TrayIcon(message.Window, message.Id));
                icon.CallbackMessage = message.Callback ?? icon.CallbackMessage;
                // Adding an icon again, some apps leave out the text that they already gave.
                bool keepsTip = message is { Action: TrayAction.Add, Tip: "" };
                icon.Update(keepsTip ? null : message.Tip, message.Image, message.IsHidden);
                Sort(icon);
                break;
        }
    }

    private void Sort(TrayIcon icon)
    {
        bool isShown = !icon.IsHidden && icon.Image is not null;
        if (isShown && !Icons.Contains(icon)) Icons.Add(icon);
        else if (!isShown) Icons.Remove(icon);
    }

    private void RemoveWhere(Predicate<TrayIcon> matches)
    {
        foreach (var icon in _all.FindAll(matches)) Icons.Remove(icon);
        _all.RemoveAll(matches);
    }

    public void Dispose()
    {
        IsRunning = false;
        _placer.Dispose();
    }
}
