public sealed record AppRuntimeState(
    bool IsRunning,
    string RunningStatus,
    string DetectionStatus,
    string DetectedSourceAppId,
    string TrackTitle,
    string ArtistName,
    string AlbumTitle,
    string PlaybackState,
    string DiscordStatus,
    string ArtworkStatus,
    string ExactStream,
    string ExactStreamSource,
    string ModeIndicator,
    string ConfigPath)
{
    public string ArtworkLatency { get; init; } = "No artwork timing recorded yet.";

    public static AppRuntimeState CreateDefault(string configPath)
        => new(
            false,
            "Stopped",
            "Not started.",
            "<none>",
            "<none>",
            "<none>",
            "<none>",
            "<none>",
            "Disconnected",
            "No external artwork URL resolved.",
            "<none>",
            "<none>",
            "Unknown",
            configPath);
}
