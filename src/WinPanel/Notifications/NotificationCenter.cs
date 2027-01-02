using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.ApplicationModel;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace WinPanel.Notifications;

/// <param name="AppLink">Shell address that opens the app, or null when it can't be opened.</param>
public sealed record PanelNotification(
    uint Id, string App, string? AppLink, ImageSource? Icon, string Title, string Body, DateTime Time)
{
    public string TimeText => Time.Date == DateTime.Today ? Time.ToString("t") : Time.ToString("ddd d MMM");
    public Visibility BodyVisibility => Body.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility IconVisibility => Icon is null ? Visibility.Collapsed : Visibility.Visible;
    public bool CanOpen => AppLink is not null;
    public string FullName => $"{App}: {Title}";
}

/// <summary>
/// Follows the notifications in the Windows notification center. Windows only tells packaged apps
/// about new ones, so this looks every few seconds. Use it on the UI thread.
/// </summary>
public sealed class NotificationCenter : IDisposable
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly HashSet<uint> _seen = [];
    private readonly HashSet<uint> _dismissed = []; // a reading that started earlier can still have these
    private bool _reading, _hasRead;

    /// <summary>Newest first.</summary>
    public ObservableCollection<PanelNotification> Items { get; } = [];

    /// <summary>False when Windows' privacy settings keep notifications from desktop apps.</summary>
    public bool IsAllowed { get; private set; } = true;

    public int NewCount => Items.Count(item => !_seen.Contains(item.Id));

    /// <param name="appLink">Shell address of an app.</param>
    public int CountNew(string appLink) =>
        Items.Count(item => !_seen.Contains(item.Id) && string.Equals(item.AppLink, appLink, StringComparison.OrdinalIgnoreCase));

    /// <summary>Raised after every reading and change.</summary>
    public event Action? Changed;

    public NotificationCenter() => _timer.Tick += (_, _) => Refresh();

    public bool IsRunning
    {
        get => _timer.IsEnabled;
        set
        {
            if (value == _timer.IsEnabled) return;
            _timer.IsEnabled = value;
            if (value) Refresh();
        }
    }

    public async void Refresh()
    {
        if (_reading) return;
        _reading = true;
        try
        {
            var found = await Task.Run(ReadAsync);
            IsAllowed = found is not null;
            Show(found ?? []);
        }
        catch (Exception e) when (IsExpected(e))
        {
            Debug.WriteLine($"Notifications: {e.Message}"); // keep what is shown and try again
        }
        finally { _reading = false; }
    }

    public void MarkAllSeen()
    {
        foreach (var item in Items) _seen.Add(item.Id);
        Changed?.Invoke();
    }

    /// <summary>Removes notifications here and from Windows.</summary>
    public void Dismiss(params PanelNotification[] items)
    {
        foreach (var item in items)
        {
            _dismissed.Add(item.Id);
            Items.Remove(item);
            try { UserNotificationListener.Current.RemoveNotification(item.Id); }
            catch (Exception e) when (IsExpected(e)) { Debug.WriteLine($"Notification {item.Id}: {e.Message}"); }
        }
        Changed?.Invoke();
    }

    public void Dispose() => _timer.Stop();

    private void Show(IReadOnlyList<PanelNotification> found)
    {
        var ids = found.Select(item => item.Id).ToHashSet();
        _dismissed.IntersectWith(ids);
        _seen.IntersectWith(ids);
        // Windows already showed the ones from before the panel started.
        if (!_hasRead) _seen.UnionWith(ids);
        _hasRead = true;

        // Only touch what changed, so an open list keeps its place and focus.
        var wanted = found.Where(item => !_dismissed.Contains(item.Id)).OrderByDescending(item => item.Time).ToList();
        foreach (var gone in Items.Where(item => wanted.All(w => w.Id != item.Id)).ToList()) Items.Remove(gone);
        for (int i = 0; i < wanted.Count; i++)
        {
            if (i < Items.Count && Items[i].Id == wanted[i].Id)
            {
                if (Items[i] != wanted[i]) Items[i] = wanted[i];
                continue;
            }
            if (Items.FirstOrDefault(item => item.Id == wanted[i].Id) is { } moved) Items.Remove(moved);
            Items.Insert(i, wanted[i]);
        }
        Changed?.Invoke();
    }

    // The rest runs in the background, one reading at a time.

    private sealed record AppDetails(string Name, string? Link, ImageSource? Icon);

    private static readonly Dictionary<string, AppDetails> Apps = [];

    private static async Task<IReadOnlyList<PanelNotification>?> ReadAsync()
    {
        var listener = UserNotificationListener.Current;
        if (listener.GetAccessStatus() != UserNotificationListenerAccessStatus.Allowed) return null;

        var found = new List<PanelNotification>();
        foreach (var notification in await listener.GetNotificationsAsync(NotificationKinds.Toast))
        {
            try
            {
                var visual = notification.Notification.Visual;
                var binding = visual.GetBinding(KnownNotificationBindings.ToastGeneric) ?? visual.Bindings.FirstOrDefault();
                string[] texts = binding is null ? []
                    : [.. binding.GetTextElements().Select(t => t.Text.Trim()).Where(t => t.Length > 0)];
                var app = await ReadAppAsync(notification);
                found.Add(new PanelNotification(notification.Id, app.Name, app.Link, app.Icon,
                    texts.FirstOrDefault() ?? "New notification", string.Join("\n", texts.Skip(1)),
                    notification.CreationTime.LocalDateTime));
            }
            catch (Exception e) when (IsExpected(e))
            {
                // It can disappear while it is being read. The others still count.
                Debug.WriteLine($"Notification {notification.Id}: {e.Message}");
            }
        }
        return found;
    }

    private static async Task<AppDetails> ReadAppAsync(UserNotification notification)
    {
        AppInfo? info = null;
        try { info = notification.AppInfo; }
        catch (Exception e) when (IsExpected(e)) { Debug.WriteLine($"App: {e.Message}"); }
        if (info is null) return new AppDetails("Unknown app", null, null);

        string id = info.AppUserModelId;
        if (Apps.TryGetValue(id, out var known)) return known;
        string link = $@"shell:AppsFolder\{id}";
        string name = info.DisplayInfo.DisplayName;
        return Apps[id] = new AppDetails(name.Length > 0 ? name : "Unknown app", Exists(link) ? link : null, await ReadIconAsync(info));
    }

    private static async Task<ImageSource?> ReadIconAsync(AppInfo info)
    {
        try
        {
            using var stream = (await info.DisplayInfo.GetLogo(new(48, 48)).OpenReadAsync()).AsStreamForRead();
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy);
            copy.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = copy;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception e) when (IsExpected(e) || e is NullReferenceException) { return null; } // not every app has one
    }

    /// <summary>Checks the address first, because Explorer opens a folder for apps it doesn't know.</summary>
    private static bool Exists(string link)
    {
        if (SHParseDisplayName(link, IntPtr.Zero, out IntPtr item, 0, out _) != 0) return false;
        Marshal.FreeCoTaskMem(item);
        return true;
    }

    private static bool IsExpected(Exception e) =>
        e is COMException or UnauthorizedAccessException or InvalidOperationException or IOException
            or NotSupportedException or ArgumentException or NotImplementedException; // Windows says the last one for some apps

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHParseDisplayName(string name, IntPtr context, out IntPtr item, uint wanted, out uint attributes);
}
