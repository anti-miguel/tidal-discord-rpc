public sealed class ConsolePresencePublisher : IDiscordPresencePublisher
{
    private readonly AppOptions _options;
    private bool _hasPublishedPresence;
    private bool _isCleared = true;

    public ConsolePresencePublisher(AppOptions? options = null)
    {
        _options = options ?? new AppOptions();
    }

    public Task PublishAsync(PresencePayload payload, CancellationToken cancellationToken)
    {
        var usesExternalArtwork = ExternalArtworkUrlPolicy.ShouldUseExternalArtworkUrl(payload, _options);
        var discordArtworkMode = usesExternalArtwork
            ? "external-url"
            : _options.ArtworkMode == ArtworkMode.StaticLogo
                ? "static-logo"
                : "none";
        Console.WriteLine(
            $"[DryRun Payload] title='{payload.TrackTitle}' artist='{payload.ArtistName}' album='{payload.AlbumTitle ?? "<none>"}' " +
            $"state={payload.PlaybackState} position={FormatTime(payload.Position)} duration={FormatTime(payload.Duration)} " +
            $"timestamps={FormatTimestamp(payload.StartedAtUtc, payload.EndsAtUtc)} source='{payload.SourceAppId}' " +
            $"artwork={(string.IsNullOrWhiteSpace(payload.ArtworkLocalPath) ? "missing" : "found")} " +
            $"artworkPath='{payload.ArtworkLocalPath ?? "<none>"}' " +
            $"artworkUrl='{payload.ArtworkUrl ?? "<none>"}' " +
            $"discordArtwork={discordArtworkMode}");

        _hasPublishedPresence = true;
        _isCleared = false;
        return Task.CompletedTask;
    }

    public Task ClearAsync(CancellationToken cancellationToken)
    {
        if (!_hasPublishedPresence || _isCleared)
        {
            return Task.CompletedTask;
        }

        Console.WriteLine("[DryRun Payload] clear presence");
        _isCleared = true;
        return Task.CompletedTask;
    }

    private static string FormatTime(TimeSpan? value)
        => value?.ToString() ?? "<none>";

    private static string FormatTimestamp(DateTimeOffset? startedAtUtc, DateTimeOffset? endsAtUtc)
    {
        if (!startedAtUtc.HasValue || !endsAtUtc.HasValue)
        {
            return "<none>";
        }

        return $"{startedAtUtc.Value:O}..{endsAtUtc.Value:O}";
    }
}
