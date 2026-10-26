public sealed record PresencePayload(
    string TrackTitle,
    string ArtistName,
    string? AlbumTitle,
    SessionPlaybackState PlaybackState,
    TimeSpan? Position,
    TimeSpan? Duration,
    string SourceAppId,
    DateTimeOffset ObservedAtUtc,
    DateTimeOffset? StartedAtUtc,
    DateTimeOffset? EndsAtUtc,
    string? ArtworkLocalPath = null,
    string? ArtworkUrl = null,
    string? ExactStreamDisplayText = null,
    string? TrackUrl = null,
    string? ArtistUrl = null)
{
    public bool UsesTimestamps => StartedAtUtc.HasValue && EndsAtUtc.HasValue;

    public static PresencePayload? FromSnapshot(
        NowPlayingSnapshot snapshot,
        bool enableTimestamps,
        string? exactStreamDisplayText = null)
    {
        if (!snapshot.IsValidForPublishing)
        {
            return null;
        }

        DateTimeOffset? startedAtUtc = null;
        DateTimeOffset? endsAtUtc = null;

        if (enableTimestamps && snapshot.PlaybackState == SessionPlaybackState.Playing && snapshot.HasSaneTimeline)
        {
            startedAtUtc = snapshot.ObservedAtUtc - snapshot.Position!.Value;
            endsAtUtc = snapshot.ObservedAtUtc + (snapshot.Duration!.Value - snapshot.Position.Value);
        }

        return new PresencePayload(
            snapshot.TrackTitle,
            snapshot.ArtistName,
            snapshot.AlbumTitle,
            snapshot.PlaybackState,
            snapshot.Position,
            snapshot.Duration,
            snapshot.SourceAppId,
            snapshot.ObservedAtUtc,
            startedAtUtc,
            endsAtUtc,
            snapshot.ArtworkLocalPath,
            snapshot.ArtworkUrl,
            exactStreamDisplayText,
            snapshot.TrackUrl,
            snapshot.ArtistUrl);
    }
}
