using Windows.Media.Control;
using Windows.Storage.Streams;

public sealed class GsmtcSessionObserver
{
    private readonly ArtworkCache? _artworkCache;
    private readonly Action<string>? _logWarning;
    private GlobalSystemMediaTransportControlsSessionManager? _sessionManager;

    public GsmtcSessionObserver(ArtworkCache? artworkCache = null, Action<string>? logWarning = null)
    {
        _artworkCache = artworkCache;
        _logWarning = logWarning;
    }

    public async Task<IReadOnlyList<SessionObservation>> GetSessionsAsync(CancellationToken cancellationToken)
    {
        _sessionManager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();

        var sessions = _sessionManager.GetSessions();
        var observations = new List<SessionObservation>(sessions.Count);

        foreach (var session in sessions)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var observation = await GsmtcSessionReadGuard.TryReadAsync(
                session.SourceAppUserModelId,
                async () =>
                {
                    var playbackInfo = session.GetPlaybackInfo();
                    var timeline = session.GetTimelineProperties();
                    var mediaProperties = await session.TryGetMediaPropertiesAsync();
                    var artworkLocalPath = await TryCacheThumbnailAsync(mediaProperties.Thumbnail, cancellationToken);
                    var observedAtUtc = DateTimeOffset.UtcNow;
                    var playbackState = MapPlaybackState(playbackInfo.PlaybackStatus);
                    var duration = CalculateDuration(timeline);
                    var projectedPosition = TimelinePositionProjector.Project(
                        playbackState,
                        timeline.Position,
                        duration,
                        timeline.LastUpdatedTime,
                        playbackInfo.PlaybackRate ?? 1.0,
                        observedAtUtc);

                    return new SessionObservation(
                        session.SourceAppUserModelId,
                        mediaProperties.Title,
                        mediaProperties.Artist,
                        mediaProperties.AlbumTitle,
                        playbackState,
                        projectedPosition,
                        duration,
                        observedAtUtc,
                        artworkLocalPath);
                },
                _logWarning);

            if (observation is not null)
            {
                observations.Add(observation);
            }
        }

        return observations;
    }

    private async Task<string?> TryCacheThumbnailAsync(
        IRandomAccessStreamReference? thumbnail,
        CancellationToken cancellationToken)
    {
        if (_artworkCache is null || thumbnail is null)
        {
            return null;
        }

        return await _artworkCache.TryCacheAsync(
            async ct =>
            {
                var stream = await thumbnail.OpenReadAsync();
                return stream.AsStreamForRead();
            },
            cancellationToken);
    }

    private static SessionPlaybackState MapPlaybackState(GlobalSystemMediaTransportControlsSessionPlaybackStatus status)
    {
        return status switch
        {
            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing => SessionPlaybackState.Playing,
            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused => SessionPlaybackState.Paused,
            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Stopped => SessionPlaybackState.Stopped,
            _ => SessionPlaybackState.Unknown
        };
    }

    private static TimeSpan? CalculateDuration(GlobalSystemMediaTransportControlsSessionTimelineProperties timeline)
    {
        if (timeline.EndTime <= timeline.StartTime)
        {
            return null;
        }

        return timeline.EndTime - timeline.StartTime;
    }
}
