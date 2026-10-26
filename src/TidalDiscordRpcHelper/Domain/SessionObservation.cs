public sealed record SessionObservation(
    string SourceAppId,
    string? Title,
    string? Artist,
    string? Album,
    SessionPlaybackState PlaybackState,
    TimeSpan? Position,
    TimeSpan? Duration,
    DateTimeOffset ObservedAtUtc,
    string? ArtworkLocalPath = null);
