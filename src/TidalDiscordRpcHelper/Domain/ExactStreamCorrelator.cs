public sealed class ExactStreamCorrelator
{
    private readonly bool _requireFreshCorrelation;
    private readonly TimeSpan _freshnessWindow;
    private readonly string _sourceName;
    private readonly TimeSpan _snapshotTolerance;
    private string? _lastTrackKey;
    private ExactStreamInfo? _lastExactStreamInfo;

    public ExactStreamCorrelator(
        bool requireFreshCorrelation,
        TimeSpan freshnessWindow,
        string sourceName = "player.log",
        TimeSpan? snapshotTolerance = null)
    {
        _requireFreshCorrelation = requireFreshCorrelation;
        _freshnessWindow = freshnessWindow;
        _sourceName = sourceName;
        _snapshotTolerance = snapshotTolerance ?? TimeSpan.FromSeconds(2);
    }

    public ExactStreamInfo? TryCorrelate(
        NowPlayingSnapshot snapshot,
        ExactStreamObservation? observation,
        DateTimeOffset now)
    {
        var trackKey = BuildTrackKey(snapshot);

        if (snapshot.PlaybackState != SessionPlaybackState.Playing)
        {
            ClearCache();
            return null;
        }

        ClearIfTrackChanged(trackKey);
        if (observation is null)
        {
            return TryReuseLastExactStreamInfo(trackKey);
        }

        if (!string.Equals(observation.MediaState, "active", StringComparison.OrdinalIgnoreCase))
        {
            ClearIfTrackChanged(trackKey);
            return null;
        }

        if (_requireFreshCorrelation)
        {
            if (now - observation.ObservedAtUtc > _freshnessWindow)
            {
                return TryReuseLastExactStreamInfo(trackKey);
            }

            if (observation.ObservedAtUtc < snapshot.ObservedAtUtc - _snapshotTolerance)
            {
                return TryReuseLastExactStreamInfo(trackKey);
            }
        }

        if (string.IsNullOrWhiteSpace(observation.CodecOrContainer)
            && !observation.SampleRateHz.HasValue
            && !observation.BitDepth.HasValue
            && !observation.Channels.HasValue)
        {
            return TryReuseLastExactStreamInfo(trackKey);
        }

        var exactStreamInfo = new ExactStreamInfo(
            null,
            observation.CodecOrContainer,
            observation.SampleRateHz,
            observation.BitDepth,
            observation.Channels,
            null,
            _sourceName,
            observation.StreamUrl,
            observation.ObservedAtUtc,
            observation.ActivatedAtUtc);

        _lastTrackKey = trackKey;
        _lastExactStreamInfo = exactStreamInfo;
        return exactStreamInfo;
    }

    private ExactStreamInfo? TryReuseLastExactStreamInfo(string trackKey)
    {
        return string.Equals(_lastTrackKey, trackKey, StringComparison.Ordinal)
            ? _lastExactStreamInfo
            : null;
    }

    private void ClearIfTrackChanged(string trackKey)
    {
        if (!string.Equals(_lastTrackKey, trackKey, StringComparison.Ordinal))
        {
            ClearCache();
        }
    }

    private void ClearCache()
    {
        _lastTrackKey = null;
        _lastExactStreamInfo = null;
    }

    private static string BuildTrackKey(NowPlayingSnapshot snapshot)
    {
        return string.Join(
            "|",
            snapshot.SourceAppId,
            snapshot.TrackTitle.Trim(),
            snapshot.ArtistName.Trim(),
            snapshot.AlbumTitle?.Trim() ?? string.Empty,
            snapshot.Duration?.Ticks.ToString() ?? string.Empty);
    }
}
