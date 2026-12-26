using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace WinPanel.Media;

/// <summary>
/// Follows and controls whatever Windows considers the current player, as the media keys do.
/// Raises its event on the UI thread.
/// </summary>
public sealed class MediaService : IDisposable
{
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private bool _isRunning;
    private int _reading; // numbers the reads, so that a slow old one doesn't replace a newer one

    public MediaTrack? Track { get; private set; }
    public ImageSource? Art { get; private set; }

    public event Action? Changed;

    public bool IsRunning
    {
        set
        {
            if (_isRunning == value) return;
            _isRunning = value;
            if (value) _ = StartAsync();
            else Stop();
        }
    }

    public Task ToggleAsync() => SendAsync(session => session.TryTogglePlayPauseAsync().AsTask());
    public Task GoBackAsync() => SendAsync(session => session.TrySkipPreviousAsync().AsTask());
    public Task GoNextAsync() => SendAsync(session => session.TrySkipNextAsync().AsTask());

    public Task SeekAsync(TimeSpan position)
    {
        // Players take a moment to report the new position, and the slider would jump back until then.
        if (Track is not null) Track = Track with { Position = position, ReadAt = DateTimeOffset.Now };
        return SendAsync(session => session.TryChangePlaybackPositionAsync(position.Ticks).AsTask());
    }

    private async Task SendAsync(Func<GlobalSystemMediaTransportControlsSession, Task<bool>> command)
    {
        if (_session is null) return;
        try { await command(_session); }
        catch (Exception e) when (IsExpected(e)) { } // the player just closed
    }

    private async Task StartAsync()
    {
        try
        {
            var manager = _manager ?? await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            if (!_isRunning || _manager is not null) return;
            _manager = manager;
            _manager.CurrentSessionChanged += OnSessionChanged;
            Follow();
        }
        catch (Exception e) when (IsExpected(e)) { }
    }

    private void Stop()
    {
        if (_manager is not null) _manager.CurrentSessionChanged -= OnSessionChanged;
        _manager = null;
        Unfollow();
        Show(null, null);
    }

    private void Follow()
    {
        if (_manager is null) return;
        Unfollow();
        _session = _manager.GetCurrentSession();
        if (_session is null)
        {
            Show(null, null);
            return;
        }
        _session.MediaPropertiesChanged += OnPropertiesChanged;
        _session.PlaybackInfoChanged += OnPlaybackChanged;
        _session.TimelinePropertiesChanged += OnTimelineChanged;
        _ = ReadAsync();
    }

    private void Unfollow()
    {
        _reading++;
        if (_session is null) return;
        _session.MediaPropertiesChanged -= OnPropertiesChanged;
        _session.PlaybackInfoChanged -= OnPlaybackChanged;
        _session.TimelinePropertiesChanged -= OnTimelineChanged;
        _session = null;
    }

    // These arrive on background threads.
    private void OnSessionChanged(object sender, object e) => _dispatcher.BeginInvoke(Follow);
    private void OnPropertiesChanged(object sender, object e) => _dispatcher.BeginInvoke(() => _ = ReadAsync());
    private void OnPlaybackChanged(object sender, object e) => _dispatcher.BeginInvoke(ReadPlayback);
    private void OnTimelineChanged(object sender, object e) => _dispatcher.BeginInvoke(ReadPlayback);

    private async Task ReadAsync()
    {
        if (_session is not { } session) return;
        int reading = ++_reading;
        try
        {
            var details = await session.TryGetMediaPropertiesAsync();
            var art = details?.Thumbnail is { } picture ? await LoadAsync(picture) : null;
            if (reading != _reading || details is null) return;
            if (string.IsNullOrWhiteSpace(details.Title)) Show(null, art);
            else if (Describe(session, details.Title, details.Artist) is { } track) Show(track, art);
        }
        catch (Exception e) when (IsExpected(e)) { }
    }

    private void ReadPlayback()
    {
        if (_session is null || Track is null) return;
        try
        {
            if (Describe(_session, Track.Title, Track.Artist) is { } track) Show(track, Art);
        }
        catch (Exception e) when (IsExpected(e)) { }
    }

    /// <summary>Returns null while the player closes. Windows then has no details anymore, although it doesn't say that they can be missing.</summary>
    private static MediaTrack? Describe(GlobalSystemMediaTransportControlsSession session, string title, string artist)
    {
        var playback = session.GetPlaybackInfo();
        if (playback?.Controls is not { } can || session.GetTimelineProperties() is not { } times) return null;
        return new MediaTrack(title, artist,
            playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
            can.IsPlayPauseToggleEnabled || can.IsPlayEnabled || can.IsPauseEnabled,
            can.IsPreviousEnabled, can.IsNextEnabled, can.IsPlaybackPositionEnabled,
            times.EndTime - times.StartTime, times.Position - times.StartTime, times.LastUpdatedTime);
    }

    private static async Task<ImageSource?> LoadAsync(IRandomAccessStreamReference picture)
    {
        try
        {
            using var source = await picture.OpenReadAsync();
            var copy = new MemoryStream();
            await source.AsStreamForRead().CopyToAsync(copy);
            copy.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelHeight = 192;
            image.StreamSource = copy;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception e) when (IsExpected(e) || e is NotSupportedException or IOException or ArgumentException)
        {
            return null; // no usable picture
        }
    }

    private void Show(MediaTrack? track, ImageSource? art)
    {
        if (track == Track && art == Art) return;
        Track = track;
        Art = art;
        Changed?.Invoke();
    }

    private static bool IsExpected(Exception e) =>
        e is COMException or UnauthorizedAccessException or InvalidOperationException or FileNotFoundException;

    public void Dispose() => IsRunning = false;
}
