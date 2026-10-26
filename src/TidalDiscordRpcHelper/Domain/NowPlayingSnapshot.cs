public sealed record NowPlayingSnapshot(
    string TrackTitle,
    string ArtistName,
    string? AlbumTitle,
    SessionPlaybackState PlaybackState,
    TimeSpan? Position,
    TimeSpan? Duration,
    string SourceAppId,
    DateTimeOffset ObservedAtUtc,
    string? ArtworkLocalPath = null,
    string? ArtworkUrl = null,
    string? TrackUrl = null,
    string? ArtistUrl = null)
{
    public bool IsValidForPublishing
        => !string.IsNullOrWhiteSpace(TrackTitle) && !string.IsNullOrWhiteSpace(ArtistName);

    public bool HasSaneTimeline
        => Position.HasValue
           && Duration.HasValue
           && Position.Value >= TimeSpan.Zero
           && Duration.Value > TimeSpan.Zero
           && Position.Value <= Duration.Value;

    public static NowPlayingSnapshot FromObservation(SessionObservation observation)
        => new(
            observation.Title ?? string.Empty,
            observation.Artist ?? string.Empty,
            string.IsNullOrWhiteSpace(observation.Album) ? null : observation.Album,
            observation.PlaybackState,
            observation.Position,
            observation.Duration,
            observation.SourceAppId,
            observation.ObservedAtUtc,
            observation.ArtworkLocalPath,
            null,
            null,
            null);
}
