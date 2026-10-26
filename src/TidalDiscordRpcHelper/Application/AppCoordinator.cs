using System.Collections.Concurrent;

public sealed class AppCoordinator
{
    private readonly AppOptions _options;
    private readonly GsmtcSessionObserver _sessionObserver;
    private readonly TidalSessionMatcher _sessionMatcher;
    private readonly SnapshotStabilizer _stabilizer;
    private readonly IArtworkUrlResolver _artworkUrlResolver;
    private readonly IDiscordPresencePublisher _presencePublisher;
    private readonly IAppRuntimeStatusSink? _statusSink;
    private readonly ExactStreamLogTailProbe? _exactStreamProbe;
    private readonly ExactStreamCorrelator? _exactStreamCorrelator;
    private readonly ConcurrentDictionary<string, ResolvedCatalogMetadata> _artworkMetadataCache = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Lazy<Task>> _artworkResolutionTasks = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _artworkRetryAfter = new(StringComparer.Ordinal);
    private string? _currentTrackKey;
    private ArtworkLatencyTrace? _currentLatency;

    public AppCoordinator(
        AppOptions options,
        GsmtcSessionObserver sessionObserver,
        TidalSessionMatcher sessionMatcher,
        SnapshotStabilizer stabilizer,
        IArtworkUrlResolver artworkUrlResolver,
        IDiscordPresencePublisher presencePublisher,
        IAppRuntimeStatusSink? statusSink = null,
        ExactStreamLogTailProbe? exactStreamProbe = null,
        ExactStreamCorrelator? exactStreamCorrelator = null)
    {
        _options = options;
        _sessionObserver = sessionObserver;
        _sessionMatcher = sessionMatcher;
        _stabilizer = stabilizer;
        _artworkUrlResolver = artworkUrlResolver;
        _presencePublisher = presencePublisher;
        _statusSink = statusSink;
        _exactStreamProbe = exactStreamProbe;
        _exactStreamCorrelator = exactStreamCorrelator;
    }

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        using var artworkLifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        PrintConfig();

        try
        {
            Console.WriteLine("Starting GSMTC observer. Press Ctrl+C to stop.");
            Console.WriteLine();

            while (!cancellationToken.IsCancellationRequested)
            {
                await PollOnceAsync(artworkLifetime.Token);
                await Task.Delay(_options.PollIntervalMs, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Console.WriteLine();
            Console.WriteLine("Cancellation requested. Stopping helper.");
        }
        finally
        {
            artworkLifetime.Cancel();
            await Task.WhenAll(_artworkResolutionTasks.Values.Select(task => task.Value));
            ReportLatency(_currentLatency?.Complete("stopped"));
            await _presencePublisher.ClearAsync(CancellationToken.None);
        }

        return 0;
    }

    private async Task PollOnceAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<SessionObservation> sessions;
        try
        {
            sessions = await _sessionObserver.GetSessionsAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[{DateTimeOffset.Now:HH:mm:ss}] [GSMTC Error] {ex.Message}");
            Console.WriteLine("Retrying after the configured poll interval.");
            Console.WriteLine();
            return;
        }

        Console.WriteLine($"[{DateTimeOffset.Now:HH:mm:ss}] Poll result: {sessions.Count} session(s) discovered.");

        if (sessions.Count == 0)
        {
            Console.WriteLine("No GSMTC media sessions were discovered.");
            _statusSink?.OnNoSessions();
            _statusSink?.OnExactStreamInfo(null, null);
            await HandleStabilizerAsync(null, DateTimeOffset.UtcNow, cancellationToken);
            Console.WriteLine();
            return;
        }

        NowPlayingSnapshot? acceptedSnapshot = null;

        foreach (var session in sessions)
        {
            LogSession(session);

            var decision = _sessionMatcher.Match(session);
            Console.WriteLine($"Decision: {decision.Kind} - {decision.Reason}");
            _statusSink?.OnSessionObserved(session, decision);

            if (decision.Kind != SessionMatchKind.Accepted)
            {
                if (_sessionMatcher.IsDiscoveryMode && decision.Kind == SessionMatchKind.Candidate)
                {
                    Console.WriteLine($"Candidate native TIDAL app ID suggestion: {session.SourceAppId}");
                }

                Console.WriteLine();
                continue;
            }

            var snapshot = NowPlayingSnapshot.FromObservation(session);
            if (!snapshot.IsValidForPublishing)
            {
                Console.WriteLine("Snapshot rejected: title and artist are required for publishing.");
            }

            if (_options.IsDiscoveryMode)
            {
                Console.WriteLine("Discovery mode active: publishing is disabled until AcceptedTidalAppIds is configured.");
                Console.WriteLine();
                continue;
            }

            acceptedSnapshot = SelectPreferredSnapshot(acceptedSnapshot, snapshot);
            Console.WriteLine();
        }

        if (_options.IsDiscoveryMode)
        {
            _statusSink?.OnExactStreamInfo(null, null);
            return;
        }

        var displaySnapshot = acceptedSnapshot is { IsValidForPublishing: true }
            ? ApplyCachedArtworkMetadata(acceptedSnapshot) : acceptedSnapshot;
        var exactStreamInfo = await ResolveExactStreamInfoAsync(displaySnapshot, cancellationToken);
        var exactStreamDisplayText = ExactStreamFormatter.Format(exactStreamInfo, _options.ExactStreamFormatMode);
        _statusSink?.OnExactStreamInfo(
            ShouldIncludeExactStreamInTray() ? exactStreamInfo : null,
            ShouldIncludeExactStreamInTray() ? exactStreamDisplayText : null);

        _statusSink?.OnAcceptedSnapshot(displaySnapshot);
        await HandleStabilizerAsync(
            acceptedSnapshot,
            acceptedSnapshot?.ObservedAtUtc ?? DateTimeOffset.UtcNow,
            cancellationToken,
            ShouldIncludeExactStreamInDiscord() ? exactStreamDisplayText : null);

        if (acceptedSnapshot is not null && acceptedSnapshot.IsValidForPublishing)
        {
            QueueArtworkResolution(acceptedSnapshot, cancellationToken);
        }
    }

    private async Task HandleStabilizerAsync(
        NowPlayingSnapshot? acceptedSnapshot,
        DateTimeOffset observedAtUtc,
        CancellationToken cancellationToken,
        string? exactStreamDisplayText = null)
    {
        if (acceptedSnapshot is { IsValidForPublishing: true })
        {
            var key = BuildArtworkResolutionKey(acceptedSnapshot);
            if (_currentTrackKey != key)
            {
                ReportLatency(_currentLatency?.Complete("superseded"));
                _currentTrackKey = key;
                _currentLatency = new ArtworkLatencyTrace();
                if (_artworkMetadataCache.TryGetValue(key, out var cached) && !ShouldRetryAnimatedArtworkUpgrade(cached))
                {
                    _currentLatency.CacheHit("trackMetadata");
                    _currentLatency.ResolutionCompleted(cached.ArtworkUrl, "cached");
                }
            }
            acceptedSnapshot = ApplyCachedArtworkMetadata(acceptedSnapshot);
            if (_currentLatency is { ResolutionFinished: false }
                && !_artworkResolutionTasks.ContainsKey(key) && _artworkRetryAfter.ContainsKey(key))
            {
                _currentLatency.CacheHit("completedWork");
                _currentLatency.ResolutionCompleted(acceptedSnapshot.ArtworkUrl, "cached");
            }
        }
        var result = _stabilizer.Process(acceptedSnapshot, observedAtUtc, exactStreamDisplayText);
        Console.WriteLine($"[Stabilizer] {result.Kind}: {result.Reason}");
        _statusSink?.OnStabilizerResult(result);

        switch (result.Kind)
        {
            case StabilizerActionKind.Publish:
                if (result.Payload is not null && exactStreamDisplayText is not null)
                {
                    result = result with
                    {
                        Payload = result.Payload with
                        {
                            ExactStreamDisplayText = exactStreamDisplayText
                        }
                    };
                }

                using (_currentLatency?.Measure("presence"))
                    await _presencePublisher.PublishAsync(result.Payload!, cancellationToken);
                _currentLatency?.PresencePublished();
                break;
            case StabilizerActionKind.Clear:
                await _presencePublisher.ClearAsync(cancellationToken);
                break;
        }

        if (_currentLatency?.IsReadyToReport(acceptedSnapshot?.ArtworkUrl) == true)
            ReportLatency(_currentLatency.Complete());

        Console.WriteLine();
    }

    private static NowPlayingSnapshot SelectPreferredSnapshot(NowPlayingSnapshot? current, NowPlayingSnapshot candidate)
    {
        if (current is null)
        {
            return candidate;
        }

        if (current.IsValidForPublishing != candidate.IsValidForPublishing)
        {
            return candidate.IsValidForPublishing ? candidate : current;
        }

        if (current.PlaybackState != SessionPlaybackState.Playing && candidate.PlaybackState == SessionPlaybackState.Playing)
        {
            return candidate;
        }

        return current;
    }

    private void PrintConfig()
    {
        Console.WriteLine("Loaded config:");
        Console.WriteLine($"  DryRun: {_options.DryRun}");
        Console.WriteLine($"  DiscoveryMode: {_options.IsDiscoveryMode}");
        Console.WriteLine($"  AcceptedTidalAppIds: [{string.Join(", ", _options.AcceptedTidalAppIds)}]");
        Console.WriteLine($"  RejectedAppIds: [{string.Join(", ", _options.RejectedAppIds)}]");
        Console.WriteLine($"  StabilizationDelayMs: {_options.StabilizationDelayMs}");
        Console.WriteLine($"  PollIntervalMs: {_options.PollIntervalMs}");
        Console.WriteLine($"  SessionGoneGracePeriodMs: {_options.SessionGoneGracePeriodMs}");
        Console.WriteLine($"  EnableTimestamps: {_options.EnableTimestamps}");
        Console.WriteLine($"  EnableExternalArtworkUrls: {_options.EnableExternalArtworkUrls}");
        Console.WriteLine($"  ArtworkMode: {_options.ArtworkMode}");
        Console.WriteLine($"  EnableAppleAnimatedArtwork: {_options.EnableAppleAnimatedArtwork}");
        Console.WriteLine($"  EnableExactStreamProbe: {_options.EnableExactStreamProbe}");
        Console.WriteLine($"  ExactStreamDisplayMode: {_options.ExactStreamDisplayMode}");
        Console.WriteLine($"  ExactStreamFormatMode: {_options.ExactStreamFormatMode}");
        Console.WriteLine($"  ExactStreamRequireFreshCorrelation: {_options.ExactStreamRequireFreshCorrelation}");
        Console.WriteLine($"  ExactStreamFreshnessSeconds: {_options.ExactStreamFreshnessSeconds}");
        Console.WriteLine($"  ExactStreamLogPathConfigured: {IsConfigured(_options.ExactStreamLogPath)}");
        Console.WriteLine($"  StaticLargeImageKey: {_options.StaticLargeImageKey}");
        Console.WriteLine($"  StaticLargeImageText: {_options.StaticLargeImageText}");
        Console.WriteLine($"  TidalClientIdConfigured: {IsConfigured(_options.TidalClientId)}");
        Console.WriteLine($"  TidalClientSecretConfigured: {IsConfigured(_options.TidalClientSecret)}");
        Console.WriteLine($"  TidalCountryCode: {_options.TidalCountryCode}");
        Console.WriteLine($"  AppleAnimatedArtworkApiBaseUrl: {_options.AppleAnimatedArtworkApiBaseUrl}");
        Console.WriteLine($"  AnimatedArtworkServerPort: {_options.AnimatedArtworkServerPort}");
        Console.WriteLine($"  AnimatedArtworkClipSeconds: {_options.AnimatedArtworkClipSeconds}");
        Console.WriteLine($"  AnimatedArtworkPublicBaseUrlConfigured: {IsConfigured(_options.AnimatedArtworkPublicBaseUrl)}");
        Console.WriteLine($"  CloudflaredPathConfigured: {IsConfigured(_options.CloudflaredPath)}");
        Console.WriteLine($"  EnableCloudflaredAnimatedArtworkDevFallback: {_options.EnableCloudflaredAnimatedArtworkDevFallback}");
        Console.WriteLine($"  ObjectStorageEndpointConfigured: {IsConfigured(_options.ObjectStorageEndpoint)}");
        Console.WriteLine($"  ObjectStorageRegion: {(_options.ObjectStorageRegion.Length == 0 ? "<none>" : _options.ObjectStorageRegion)}");
        Console.WriteLine($"  ObjectStorageBucketConfigured: {IsConfigured(_options.ObjectStorageBucket)}");
        Console.WriteLine($"  ObjectStorageAccessKeyConfigured: {IsConfigured(_options.ObjectStorageAccessKeyId)}");
        Console.WriteLine($"  ObjectStorageSecretConfigured: {IsConfigured(_options.ObjectStorageSecretAccessKey)}");
        Console.WriteLine($"  ObjectStoragePublicBaseUrlConfigured: {IsConfigured(_options.ObjectStoragePublicBaseUrl)}");
        Console.WriteLine($"  ObjectStoragePrefix: {(_options.ObjectStoragePrefix.Length == 0 ? "<none>" : _options.ObjectStoragePrefix)}");
        Console.WriteLine($"  ObjectStorageForcePathStyle: {_options.ObjectStorageForcePathStyle}");
        Console.WriteLine($"  AnimatedArtworkOutputFormat: {_options.AnimatedArtworkOutputFormat}");
        Console.WriteLine();
    }

    private void QueueArtworkResolution(NowPlayingSnapshot snapshot, CancellationToken cancellationToken)
    {
        var key = BuildArtworkResolutionKey(snapshot);
        if (_artworkRetryAfter.TryGetValue(key, out var retryAfter) && DateTimeOffset.UtcNow < retryAfter)
            return;
        if (_artworkMetadataCache.TryGetValue(key, out var cachedResolution)
            && !ShouldRetryAnimatedArtworkUpgrade(cachedResolution))
        {
            return;
        }

        var trace = _currentLatency ?? new ArtworkLatencyTrace();
        var task = _artworkResolutionTasks.GetOrAdd(key, _ => new Lazy<Task>(
            () => Task.Run(() => ResolveArtworkMetadataInBackgroundAsync(key, snapshot, trace, cancellationToken))));
        _ = task.Value;
    }

    private async Task ResolveArtworkMetadataInBackgroundAsync(
        string key,
        NowPlayingSnapshot snapshot,
        ArtworkLatencyTrace trace,
        CancellationToken cancellationToken)
    {
        var previousTrace = ArtworkLatencyTrace.Current.Value;
        ArtworkLatencyTrace.Current.Value = trace;
        try
        {
            var resolution = await ResolveArtworkMetadataAsync(snapshot, cancellationToken);
            if (resolution is not null && HasResolvedCatalogMetadata(resolution))
            {
                _artworkMetadataCache[key] = resolution;
            }
            _artworkMetadataCache.TryGetValue(key, out var finalMetadata);
            trace.ResolutionCompleted(finalMetadata?.ArtworkUrl, resolution is null ? "failed" :
                IsAppleAnimatedResolution(resolution) ? "animated" : "static");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            trace.ResolutionCompleted(null, "cancelled");
        }
        catch (Exception ex)
        {
            trace.ResolutionCompleted(null, "failed");
            Console.WriteLine($"[Artwork Resolver] Background resolution failed: {ex.GetType().Name}");
        }
        finally
        {
            _artworkRetryAfter[key] = DateTimeOffset.UtcNow.AddMinutes(1);
            ArtworkLatencyTrace.Current.Value = previousTrace;
            _artworkResolutionTasks.TryRemove(key, out _);
        }
    }

    private NowPlayingSnapshot ApplyCachedArtworkMetadata(NowPlayingSnapshot snapshot)
    {
        var key = BuildArtworkResolutionKey(snapshot);
        return _artworkMetadataCache.TryGetValue(key, out var resolution)
            ? ApplyResolvedCatalogMetadata(snapshot, resolution)
            : snapshot;
    }

    private async Task<ResolvedCatalogMetadata?> ResolveArtworkMetadataAsync(
        NowPlayingSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        try
        {
            using var timing = ArtworkLatencyTrace.Current.Value?.Measure("resolve");
            var key = BuildArtworkResolutionKey(snapshot);
            var resolution = await _artworkUrlResolver.ResolveMetadataAsync(snapshot, primary =>
            {
                if (HasResolvedCatalogMetadata(primary)) _artworkMetadataCache[key] = primary;
            }, cancellationToken);
            if (_options.DryRun && !string.IsNullOrWhiteSpace(resolution.ArtworkSource))
            {
                Console.WriteLine(
                    $"[Artwork Resolution] source={resolution.ArtworkSource} hasArtwork={!string.IsNullOrWhiteSpace(resolution.ArtworkUrl)}");
            }

            return resolution;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Artwork Resolver] {ex.GetType().Name}");
            return null;
        }
    }

    private void ReportLatency(string? breakdown)
    {
        if (breakdown is null) return;
        Console.WriteLine(breakdown);
        _statusSink?.OnArtworkLatency(breakdown);
    }

    private static NowPlayingSnapshot ApplyResolvedCatalogMetadata(
        NowPlayingSnapshot snapshot,
        ResolvedCatalogMetadata resolution)
    {
        return snapshot with
        {
            ArtworkUrl = resolution.ArtworkUrl,
            ArtistName = string.IsNullOrWhiteSpace(resolution.ArtistName)
                ? snapshot.ArtistName
                : resolution.ArtistName,
            TrackUrl = string.IsNullOrWhiteSpace(resolution.TrackUrl)
                ? snapshot.TrackUrl
                : resolution.TrackUrl,
            ArtistUrl = string.IsNullOrWhiteSpace(resolution.ArtistUrl)
                ? snapshot.ArtistUrl
                : resolution.ArtistUrl,
            AlbumTitle = string.IsNullOrWhiteSpace(snapshot.AlbumTitle)
                ? resolution.AlbumTitle
                : snapshot.AlbumTitle
        };
    }

    private static bool HasResolvedCatalogMetadata(ResolvedCatalogMetadata resolution)
    {
        return !string.IsNullOrWhiteSpace(resolution.ArtworkUrl)
               || !string.IsNullOrWhiteSpace(resolution.AlbumTitle)
               || !string.IsNullOrWhiteSpace(resolution.ArtistName)
               || !string.IsNullOrWhiteSpace(resolution.TrackUrl)
               || !string.IsNullOrWhiteSpace(resolution.ArtistUrl);
    }

    private bool ShouldRetryAnimatedArtworkUpgrade(ResolvedCatalogMetadata resolution)
    {
        if (!_options.EnableExternalArtworkUrls
            || !_options.EnableAppleAnimatedArtwork
            || _options.ArtworkMode != ArtworkMode.AppleAnimatedExperimental)
        {
            return false;
        }

        return !IsAppleAnimatedResolution(resolution);
    }

    private static bool IsAppleAnimatedResolution(ResolvedCatalogMetadata resolution)
    {
        return !string.IsNullOrWhiteSpace(resolution.ArtworkSource)
               && resolution.ArtworkSource.StartsWith("apple-", StringComparison.OrdinalIgnoreCase);
    }

    private static string BuildArtworkResolutionKey(NowPlayingSnapshot snapshot)
    {
        return string.Join(
            "|",
            snapshot.SourceAppId,
            snapshot.TrackTitle.Trim(),
            snapshot.ArtistName.Trim(),
            snapshot.AlbumTitle?.Trim() ?? string.Empty);
    }

    private static void LogSession(SessionObservation session)
    {
        Console.WriteLine($"SourceAppId: {session.SourceAppId}");
        Console.WriteLine($"  Title: {session.Title ?? "<none>"}");
        Console.WriteLine($"  Artist: {session.Artist ?? "<none>"}");
        Console.WriteLine($"  Album: {session.Album ?? "<none>"}");
        Console.WriteLine($"  PlaybackState: {session.PlaybackState}");
        Console.WriteLine($"  Position: {session.Position?.ToString() ?? "<none>"}");
        Console.WriteLine($"  Duration: {session.Duration?.ToString() ?? "<none>"}");
    }

    private static bool IsConfigured(string value)
        => !string.IsNullOrWhiteSpace(value);

    private async Task<ExactStreamInfo?> ResolveExactStreamInfoAsync(
        NowPlayingSnapshot? acceptedSnapshot,
        CancellationToken cancellationToken)
    {
        if (!_options.EnableExactStreamProbe
            || acceptedSnapshot is null
            || !acceptedSnapshot.IsValidForPublishing
            || _exactStreamProbe is null
            || _exactStreamCorrelator is null)
        {
            return null;
        }

        try
        {
            var observation = await _exactStreamProbe.ReadLatestObservationAsync(cancellationToken);
            return _exactStreamCorrelator.TryCorrelate(acceptedSnapshot, observation, DateTimeOffset.UtcNow);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Exact Stream] {ex.Message}");
            return null;
        }
    }

    private bool ShouldIncludeExactStreamInDiscord()
    {
        return _options.ExactStreamDisplayMode == ExactStreamDisplayMode.DiscordOnly
            || _options.ExactStreamDisplayMode == ExactStreamDisplayMode.Both;
    }

    private bool ShouldIncludeExactStreamInTray()
    {
        return _options.ExactStreamDisplayMode == ExactStreamDisplayMode.TrayOnly
            || _options.ExactStreamDisplayMode == ExactStreamDisplayMode.Both;
    }
}
