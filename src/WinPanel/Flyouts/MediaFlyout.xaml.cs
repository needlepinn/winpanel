using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using WinPanel.Media;

namespace WinPanel.Flyouts;

/// <summary>Shows what is playing, with its controls.</summary>
public partial class MediaFlyout : UserControl
{
    private readonly MediaService _media;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly DispatcherTimer _seekSoon = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private bool _showing;

    public MediaFlyout(MediaService media)
    {
        _media = media;
        InitializeComponent();
        _clock.Tick += (_, _) => ShowPosition();
        _seekSoon.Tick += (_, _) => Seek();
        Loaded += (_, _) =>
        {
            _media.Changed += Show;
            _clock.Start();
        };
        Unloaded += (_, _) =>
        {
            _media.Changed -= Show;
            _clock.Stop();
            _seekSoon.Stop();
        };
        Show();
    }

    private void Show()
    {
        var track = _media.Track;
        Title.Text = track?.Title ?? "Nothing Playing";
        Artist.Text = track?.Artist;
        Artist.Visibility = string.IsNullOrWhiteSpace(track?.Artist) ? Visibility.Collapsed : Visibility.Visible;
        Art.Background = _media.Art is null ? null : new ImageBrush(_media.Art) { Stretch = Stretch.UniformToFill };
        Controls.Visibility = track is null ? Visibility.Collapsed : Visibility.Visible;
        Timeline.Visibility = track?.Length > TimeSpan.Zero ? Visibility.Visible : Visibility.Collapsed; // live streams have none
        if (track is null) return;

        PlayIcon.Text = track.IsPlaying ? "\uE769" : "\uE768";
        PlayButton.ToolTip = track.IsPlaying ? "Pause" : "Play";
        AutomationProperties.SetName(PlayButton, track.IsPlaying ? "Pause" : "Play");
        PlayButton.IsEnabled = track.CanToggle;
        BackButton.IsEnabled = track.CanGoBack;
        NextButton.IsEnabled = track.CanGoNext;
        Position.IsEnabled = track.CanSeek;
        ShowPosition();
    }

    private void ShowPosition()
    {
        if (_media.Track is not { } track || _seekSoon.IsEnabled) return;
        _showing = true;
        Position.Maximum = track.Length.TotalSeconds;
        Position.Value = track.PositionNow.TotalSeconds;
        _showing = false;
        Length.Text = Format(track.Length);
        Elapsed.Text = Format(track.PositionNow);
    }

    private static string Format(TimeSpan time) => time.ToString(time.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss");

    // Waits for the slider to rest, because players stutter when every step of a drag moves them.
    private void OnPositionChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_showing) return;
        Elapsed.Text = Format(TimeSpan.FromSeconds(e.NewValue));
        _seekSoon.Stop();
        _seekSoon.Start();
    }

    private void Seek()
    {
        _seekSoon.Stop();
        _ = _media.SeekAsync(TimeSpan.FromSeconds(Position.Value));
    }

    private async void OnToggle(object sender, RoutedEventArgs e) => await _media.ToggleAsync();
    private async void OnBack(object sender, RoutedEventArgs e) => await _media.GoBackAsync();
    private async void OnNext(object sender, RoutedEventArgs e) => await _media.GoNextAsync();
}
