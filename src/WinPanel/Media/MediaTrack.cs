namespace WinPanel.Media;

/// <param name="Position">Where playback was at <paramref name="ReadAt"/>. Players only report it now and then.</param>
public sealed record MediaTrack(string Title, string Artist, bool IsPlaying,
    bool CanToggle, bool CanGoBack, bool CanGoNext, bool CanSeek,
    TimeSpan Length, TimeSpan Position, DateTimeOffset ReadAt)
{
    public TimeSpan PositionNow
    {
        get
        {
            var now = IsPlaying ? Position + (DateTimeOffset.Now - ReadAt) : Position;
            return now < TimeSpan.Zero ? TimeSpan.Zero : now > Length ? Length : now;
        }
    }
}
