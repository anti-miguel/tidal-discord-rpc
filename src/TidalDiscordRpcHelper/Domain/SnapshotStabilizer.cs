public sealed class SnapshotStabilizer
{
    private static readonly TimeSpan TimelineJumpTolerance = TimeSpan.FromSeconds(5);

    private readonly TimeSpan _stabilizationDelay;
    private readonly TimeSpan _sessionGoneGracePeriod;
    private readonly bool _enableTimestamps;

    private string? _pendingTrackKey;
    private DateTimeOffset? _pendingSinceUtc;
    private DateTimeOffset? _missingSinceUtc;
    private bool _clearIssuedForCurrentGap;

    public SnapshotStabilizer(AppOptions options)
    {
        _stabilizationDelay = TimeSpan.FromMilliseconds(options.StabilizationDelayMs);
        _sessionGoneGracePeriod = TimeSpan.FromMilliseconds(options.SessionGoneGracePeriodMs);
        _enableTimestamps = options.EnableTimestamps;
    }

    public NowPlayingSnapshot? LastObservedSnapshot { get; private set; }

    public PresencePayload? LastPublishedPayload { get; private set; }

    public StabilizerResult Process(
        NowPlayingSnapshot? snapshot,
        DateTimeOffset observedAtUtc,
        string? exactStreamDisplayText = null)
    {
        if (snapshot is not null)
        {
            LastObservedSnapshot = snapshot;
        }

        if (snapshot is null || !snapshot.IsValidForPublishing)
        {
            return HandleMissingOrInvalid(observedAtUtc, snapshot is null
                ? "No accepted TIDAL session is currently available."
                : "Accepted TIDAL session metadata is incomplete.");
        }

        _missingSinceUtc = null;
        _clearIssuedForCurrentGap = false;

        var payload = PresencePayload.FromSnapshot(snapshot, _enableTimestamps, exactStreamDisplayText);
        if (payload is null)
        {
            return HandleMissingOrInvalid(observedAtUtc, "Accepted TIDAL session metadata is incomplete.");
        }

        var trackKey = BuildTrackKey(snapshot);
        if (LastPublishedPayload is null)
        {
            return HandlePendingTrack(payload, trackKey, observedAtUtc, "Waiting for initial track stabilization.");
        }

        var publishedTrackKey = BuildTrackKey(LastPublishedPayload);
        if (!string.Equals(trackKey, publishedTrackKey, StringComparison.Ordinal))
        {
            return HandlePendingTrack(payload, trackKey, observedAtUtc, "Waiting for new track stabilization.");
        }

        ClearPendingTrack();

        if (payload.PlaybackState != LastPublishedPayload.PlaybackState)
        {
            LastPublishedPayload = payload;
            return StabilizerResult.Publish(payload, "Playback state changed.");
        }

        if (payload.UsesTimestamps != LastPublishedPayload.UsesTimestamps)
        {
            LastPublishedPayload = payload;
            return StabilizerResult.Publish(payload, "Timestamp availability changed.");
        }

        if (payload.Duration != LastPublishedPayload.Duration)
        {
            LastPublishedPayload = payload;
            return StabilizerResult.Publish(payload, "Track duration changed.");
        }

        if (!string.Equals(payload.ArtworkUrl, LastPublishedPayload.ArtworkUrl, StringComparison.Ordinal)
            || payload.TrackUrl != LastPublishedPayload.TrackUrl
            || payload.ArtistUrl != LastPublishedPayload.ArtistUrl)
        {
            LastPublishedPayload = payload;
            return StabilizerResult.Publish(payload, "Catalog URLs changed.");
        }

        if (!string.Equals(payload.ExactStreamDisplayText, LastPublishedPayload.ExactStreamDisplayText, StringComparison.Ordinal))
        {
            LastPublishedPayload = payload;
            return StabilizerResult.Publish(payload, "Exact stream display text changed.");
        }

        if (HasMeaningfulTimelineJump(payload, observedAtUtc))
        {
            LastPublishedPayload = payload;
            return StabilizerResult.Publish(payload, "Timeline changed materially.");
        }

        return StabilizerResult.None("Duplicate or non-meaningful update suppressed.");
    }

    private StabilizerResult HandleMissingOrInvalid(DateTimeOffset observedAtUtc, string reason)
    {
        ClearPendingTrack();

        if (LastPublishedPayload is null)
        {
            return StabilizerResult.None(reason);
        }

        if (_missingSinceUtc is null)
        {
            _missingSinceUtc = observedAtUtc;
            _clearIssuedForCurrentGap = false;
            return StabilizerResult.None($"{reason} Grace timer started.");
        }

        if (_clearIssuedForCurrentGap)
        {
            return StabilizerResult.None($"{reason} Grace timer already elapsed.");
        }

        if (observedAtUtc - _missingSinceUtc.Value < _sessionGoneGracePeriod)
        {
            return StabilizerResult.None($"{reason} Waiting for grace period to elapse.");
        }

        LastPublishedPayload = null;
        _clearIssuedForCurrentGap = true;
        return StabilizerResult.Clear($"{reason} Grace period elapsed.");
    }

    private StabilizerResult HandlePendingTrack(
        PresencePayload payload,
        string trackKey,
        DateTimeOffset observedAtUtc,
        string reason)
    {
        if (!string.Equals(trackKey, _pendingTrackKey, StringComparison.Ordinal))
        {
            _pendingTrackKey = trackKey;
            _pendingSinceUtc = observedAtUtc;
            return StabilizerResult.None(reason);
        }

        if (_pendingSinceUtc is null || observedAtUtc - _pendingSinceUtc.Value < _stabilizationDelay)
        {
            return StabilizerResult.None(reason);
        }

        LastPublishedPayload = payload;
        ClearPendingTrack();
        return StabilizerResult.Publish(payload, "Track/session stabilized.");
    }

    private bool HasMeaningfulTimelineJump(PresencePayload payload, DateTimeOffset observedAtUtc)
    {
        if (LastPublishedPayload is null)
        {
            return false;
        }

        if (!payload.UsesTimestamps || !LastPublishedPayload.UsesTimestamps)
        {
            return false;
        }

        if (!payload.Position.HasValue || !LastPublishedPayload.StartedAtUtc.HasValue)
        {
            return false;
        }

        var expectedPosition = observedAtUtc - LastPublishedPayload.StartedAtUtc.Value;
        var drift = payload.Position.Value - expectedPosition;
        return drift.Duration() > TimelineJumpTolerance;
    }

    private void ClearPendingTrack()
    {
        _pendingTrackKey = null;
        _pendingSinceUtc = null;
    }

    private static string BuildTrackKey(NowPlayingSnapshot snapshot)
    {
        return string.Join(
            "|",
            snapshot.SourceAppId,
            snapshot.TrackTitle.Trim(),
            snapshot.ArtistName.Trim(),
            snapshot.AlbumTitle?.Trim() ?? string.Empty);
    }

    private static string BuildTrackKey(PresencePayload payload)
    {
        return string.Join(
            "|",
            payload.SourceAppId,
            payload.TrackTitle.Trim(),
            payload.ArtistName.Trim(),
            payload.AlbumTitle?.Trim() ?? string.Empty);
    }
}
