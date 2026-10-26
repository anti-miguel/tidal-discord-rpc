using System.Diagnostics;
using System.Reflection;

namespace TidalDiscordRpcHelper.Tests;

public sealed class AppCoordinatorTests
{
    [Fact]
    public void SelectPreferredSnapshot_KeepsCompleteMetadataOverIncompletePlayingSession()
    {
        var valid = CreateSnapshot(DateTimeOffset.UtcNow, TimeSpan.Zero) with { PlaybackState = SessionPlaybackState.Paused };
        var incomplete = valid with { TrackTitle = "", PlaybackState = SessionPlaybackState.Playing };
        var select = typeof(AppCoordinator).GetMethod("SelectPreferredSnapshot", BindingFlags.Static | BindingFlags.NonPublic)!;

        Assert.Same(valid, select.Invoke(null, [valid, incomplete]));
        Assert.Same(valid, select.Invoke(null, [incomplete, valid]));
    }

    [Fact]
    public async Task QueueArtworkResolution_OffloadsSynchronousResolverWork()
    {
        var options = new AppOptions();
        using var release = new ManualResetEventSlim();
        var resolver = new SynchronousArtworkResolver(release);
        var coordinator = new AppCoordinator(options, new GsmtcSessionObserver(), new TidalSessionMatcher(options),
            new SnapshotStabilizer(options), resolver, new RecordingPresencePublisher());
        var stopwatch = Stopwatch.StartNew();
        try
        {
            QueueArtwork(coordinator, CreateSnapshot(DateTimeOffset.UtcNow, TimeSpan.Zero));
            Assert.True(stopwatch.Elapsed < TimeSpan.FromMilliseconds(250));
            await resolver.Started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        }
        finally
        {
            release.Set();
        }
        await WaitForConditionAsync(() => ArtworkFinished(coordinator), TimeSpan.FromSeconds(3));
    }

    private sealed class SynchronousArtworkResolver(ManualResetEventSlim release) : IArtworkUrlResolver
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<ResolvedCatalogMetadata> ResolveMetadataAsync(NowPlayingSnapshot snapshot, CancellationToken cancellationToken = default)
        {
            Started.TrySetResult();
            release.Wait(TimeSpan.FromSeconds(3), cancellationToken);
            return Task.FromResult(new ResolvedCatalogMetadata(null, null, null));
        }
    }

    [Fact]
    public async Task Artwork_PublishesStaticWhileAnimationIsBlocked_ThenSwapsAndReportsOnce()
    {
        var options = new AppOptions
        {
            StabilizationDelayMs = 0,
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.AppleAnimatedExperimental,
            EnableAppleAnimatedArtwork = true
        };
        const string staticUrl = "https://cdn.example.com/cover.jpg";
        const string animatedUrl = "https://cdn.example.com/cover.gif";
        var animation = new BlockingArtworkResolver();
        var resolver = new CompositeArtworkUrlResolver(options,
            new ImmediateArtworkResolver(new ResolvedCatalogMetadata(staticUrl, "the star factory", "fixture artist alpha")), animation);
        var publisher = new RecordingPresencePublisher();
        var status = new RecordingStatusSink();
        var coordinator = new AppCoordinator(options, new GsmtcSessionObserver(), new TidalSessionMatcher(options),
            new SnapshotStabilizer(options), resolver, publisher, status);
        var snapshot = CreateSnapshot(DateTimeOffset.UtcNow, TimeSpan.FromSeconds(10));

        await InvokeHandleStabilizerAsync(coordinator, snapshot, snapshot.ObservedAtUtc, null);
        await InvokeHandleStabilizerAsync(coordinator, snapshot, snapshot.ObservedAtUtc.AddSeconds(1), null);
        QueueArtwork(coordinator, snapshot);
        await WaitForConditionAsync(() => CachedArtworkUrl(coordinator) == staticUrl, TimeSpan.FromSeconds(3));
        await InvokeHandleStabilizerAsync(coordinator, snapshot, snapshot.ObservedAtUtc.AddSeconds(2), null);
        Assert.Equal(staticUrl, publisher.LastPublishedPayload!.ArtworkUrl);
        Assert.Equal(staticUrl, DiscordRichPresenceFactory.Build(publisher.LastPublishedPayload, options).Assets.LargeImageKey);
        Assert.Empty(status.Breakdowns);
        var startedAt = publisher.LastPublishedPayload.StartedAtUtc;

        animation.Release(new ResolvedCatalogMetadata(animatedUrl, null, null, ArtworkSource: "apple-animated"));
        await WaitForConditionAsync(() => CachedArtworkUrl(coordinator) == animatedUrl && ArtworkFinished(coordinator), TimeSpan.FromSeconds(3));
        await InvokeHandleStabilizerAsync(coordinator, snapshot, snapshot.ObservedAtUtc.AddSeconds(3), null);
        await InvokeHandleStabilizerAsync(coordinator, snapshot, snapshot.ObservedAtUtc.AddSeconds(4), null);
        Assert.Equal(animatedUrl, publisher.LastPublishedPayload!.ArtworkUrl);
        Assert.Equal(startedAt, publisher.LastPublishedPayload.StartedAtUtc);
        Assert.Single(status.Breakdowns);
        Assert.Contains("outcome=animated", status.Breakdowns[0]);
        Assert.Contains("presence@", status.Breakdowns[0]);
        Assert.Equal(3, publisher.PublishCount);
    }

    [Fact]
    public async Task Artwork_CompletionForPreviousTrack_DoesNotReplaceCurrentTrack()
    {
        var options = new AppOptions { StabilizationDelayMs = 0 };
        var resolver = new BlockingArtworkResolver();
        var publisher = new RecordingPresencePublisher();
        var coordinator = new AppCoordinator(options, new GsmtcSessionObserver(), new TidalSessionMatcher(options),
            new SnapshotStabilizer(options), resolver, publisher);
        var first = CreateSnapshot(DateTimeOffset.UtcNow, TimeSpan.FromSeconds(10));
        var second = first with { TrackTitle = "Next song" };
        await InvokeHandleStabilizerAsync(coordinator, first, first.ObservedAtUtc, null);
        QueueArtwork(coordinator, first);
        await InvokeHandleStabilizerAsync(coordinator, second, first.ObservedAtUtc.AddSeconds(1), null);
        await InvokeHandleStabilizerAsync(coordinator, second, first.ObservedAtUtc.AddSeconds(2), null);
        resolver.Release(new ResolvedCatalogMetadata("https://cdn.example.com/old.gif", null, null));
        await WaitForConditionAsync(() => ArtworkFinished(coordinator), TimeSpan.FromSeconds(3));
        await InvokeHandleStabilizerAsync(coordinator, second, first.ObservedAtUtc.AddSeconds(3), null);
        Assert.Equal("Next song", publisher.LastPublishedPayload!.TrackTitle);
        Assert.Null(publisher.LastPublishedPayload.ArtworkUrl);
    }

    private static void QueueArtwork(AppCoordinator coordinator, NowPlayingSnapshot snapshot)
        => typeof(AppCoordinator).GetMethod("QueueArtworkResolution", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(coordinator, [snapshot, CancellationToken.None]);

    private static bool ArtworkFinished(AppCoordinator coordinator)
        => ((System.Collections.IDictionary)typeof(AppCoordinator)
            .GetField("_artworkResolutionTasks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(coordinator)!).Count == 0;

    private static string? CachedArtworkUrl(AppCoordinator coordinator)
        => ((System.Collections.Concurrent.ConcurrentDictionary<string, ResolvedCatalogMetadata>)typeof(AppCoordinator)
            .GetField("_artworkMetadataCache", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(coordinator)!)
            .Values.FirstOrDefault()?.ArtworkUrl;

    private sealed class ImmediateArtworkResolver(ResolvedCatalogMetadata metadata) : IArtworkUrlResolver
    {
        public Task<ResolvedCatalogMetadata> ResolveMetadataAsync(NowPlayingSnapshot snapshot, CancellationToken cancellationToken = default)
            => Task.FromResult(metadata);
    }

    private sealed class RecordingStatusSink : IAppRuntimeStatusSink
    {
        public List<string> Breakdowns { get; } = [];
        public void OnArtworkLatency(string breakdown) => Breakdowns.Add(breakdown);
        public void OnNoSessions() { }
        public void OnSessionObserved(SessionObservation session, SessionMatchDecision decision) { }
        public void OnAcceptedSnapshot(NowPlayingSnapshot? snapshot) { }
        public void OnExactStreamInfo(ExactStreamInfo? info, string? displayText) { }
        public void OnStabilizerResult(StabilizerResult result) { }
    }

    [Fact]
    public async Task HandleStabilizerAsync_Republishes_WhenExactStreamTextAppearsAfterInitialTrackPublish()
    {
        var options = new AppOptions
        {
            DryRun = true,
            AcceptedTidalAppIds = ["com.squirrel.tidal.tidal"],
            RejectedAppIds = ["chrome.exe"],
            StabilizationDelayMs = 0,
            SessionGoneGracePeriodMs = 7000,
            EnableTimestamps = true
        }.Normalize();

        var publisher = new RecordingPresencePublisher();
        var coordinator = new AppCoordinator(
            options,
            new GsmtcSessionObserver(),
            new TidalSessionMatcher(options),
            new SnapshotStabilizer(options),
            NullArtworkUrlResolver.Instance,
            publisher);

        var firstSeenAtUtc = new DateTimeOffset(2026, 5, 14, 18, 0, 0, TimeSpan.Zero);
        var initialSnapshot = CreateSnapshot(firstSeenAtUtc, TimeSpan.FromSeconds(10));
        var stabilizedSnapshot = CreateSnapshot(firstSeenAtUtc.AddSeconds(1), TimeSpan.FromSeconds(11));
        var exactStreamSnapshot = CreateSnapshot(firstSeenAtUtc.AddSeconds(2), TimeSpan.FromSeconds(12));

        await InvokeHandleStabilizerAsync(coordinator, initialSnapshot, initialSnapshot.ObservedAtUtc, null);
        await InvokeHandleStabilizerAsync(coordinator, stabilizedSnapshot, stabilizedSnapshot.ObservedAtUtc, null);
        await InvokeHandleStabilizerAsync(coordinator, exactStreamSnapshot, exactStreamSnapshot.ObservedAtUtc, "FLAC · 24-bit · 44.1 kHz");

        Assert.Equal(2, publisher.PublishCount);
        Assert.Equal("FLAC · 24-bit · 44.1 kHz", publisher.LastPublishedPayload!.ExactStreamDisplayText);
    }

    [Fact]
    public async Task QueueArtworkResolution_StartsBackgroundWork_WithoutBlockingCaller()
    {
        var options = new AppOptions
        {
            DryRun = true,
            AcceptedTidalAppIds = ["com.squirrel.tidal.tidal"],
            RejectedAppIds = ["chrome.exe"],
            StabilizationDelayMs = 0,
            SessionGoneGracePeriodMs = 7000,
            EnableTimestamps = true
        }.Normalize();

        var resolver = new BlockingArtworkResolver();
        var coordinator = new AppCoordinator(
            options,
            new GsmtcSessionObserver(),
            new TidalSessionMatcher(options),
            new SnapshotStabilizer(options),
            resolver,
            new RecordingPresencePublisher());

        var snapshot = CreateSnapshot(new DateTimeOffset(2026, 5, 17, 10, 0, 0, TimeSpan.Zero), TimeSpan.FromSeconds(10));
        var queueMethod = typeof(AppCoordinator).GetMethod("QueueArtworkResolution", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(queueMethod);

        var stopwatch = Stopwatch.StartNew();
        queueMethod!.Invoke(coordinator, [snapshot, CancellationToken.None]);
        stopwatch.Stop();

        Assert.True(stopwatch.Elapsed < TimeSpan.FromMilliseconds(250));

        var cacheField = typeof(AppCoordinator).GetField("_artworkMetadataCache", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(cacheField);
        var cache = (System.Collections.IDictionary)cacheField!.GetValue(coordinator)!;
        Assert.Empty(cache.Keys);

        resolver.Release(new ResolvedCatalogMetadata("https://cdn.example.com/cover.gif", "the star factory", "fixture artist alpha"));

        await WaitForConditionAsync(() => cache.Count == 1, TimeSpan.FromSeconds(3));
        Assert.Single(cache.Keys.Cast<object>());
    }

    [Fact]
    public void ShouldRetryAnimatedArtworkUpgrade_IsTrue_ForStaticFallbackInAppleAnimatedMode()
    {
        var options = new AppOptions
        {
            DryRun = true,
            AcceptedTidalAppIds = ["com.squirrel.tidal.tidal"],
            RejectedAppIds = ["chrome.exe"],
            StabilizationDelayMs = 0,
            SessionGoneGracePeriodMs = 7000,
            EnableTimestamps = true,
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.AppleAnimatedExperimental,
            EnableAppleAnimatedArtwork = true
        }.Normalize();

        var coordinator = new AppCoordinator(
            options,
            new GsmtcSessionObserver(),
            new TidalSessionMatcher(options),
            new SnapshotStabilizer(options),
            NullArtworkUrlResolver.Instance,
            new RecordingPresencePublisher());

        var method = typeof(AppCoordinator).GetMethod("ShouldRetryAnimatedArtworkUpgrade", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(method);

        var shouldRetryStatic = (bool)method!.Invoke(coordinator, [new ResolvedCatalogMetadata(
            "https://resources.tidal.com/images/static-cover.jpg",
            "Los Sueños De Nube",
            "Fixture Artist Tau, Fixture Artist Chi",
            ArtworkSource: "tidal-static")])!;

        var shouldRetryApple = (bool)method.Invoke(coordinator, [new ResolvedCatalogMetadata(
            "https://example.trycloudflare.com/artwork/fixture-artist-tau--los-suenos-de-nube.gif",
            "Los Sueños De Nube",
            "Fixture Artist Tau, Fixture Artist Chi",
            ArtworkSource: "apple-direct-animated-search",
            MatchedAlbumId: "album-1")])!;

        Assert.True(shouldRetryStatic);
        Assert.False(shouldRetryApple);
    }

    private static NowPlayingSnapshot CreateSnapshot(DateTimeOffset observedAtUtc, TimeSpan position)
    {
        return new NowPlayingSnapshot(
            "dragonfly",
            "fixture artist alpha",
            "the star factory",
            SessionPlaybackState.Playing,
            position,
            TimeSpan.FromMinutes(2),
            "com.squirrel.TIDAL.TIDAL",
            observedAtUtc);
    }

    private static async Task InvokeHandleStabilizerAsync(
        AppCoordinator coordinator,
        NowPlayingSnapshot snapshot,
        DateTimeOffset observedAtUtc,
        string? exactStreamDisplayText)
    {
        var method = typeof(AppCoordinator).GetMethod("HandleStabilizerAsync", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(method);

        var task = method!.Invoke(
            coordinator,
            [snapshot, observedAtUtc, CancellationToken.None, exactStreamDisplayText]) as Task;

        Assert.NotNull(task);
        await task!;
    }

    private sealed class RecordingPresencePublisher : IDiscordPresencePublisher
    {
        public int PublishCount { get; private set; }

        public PresencePayload? LastPublishedPayload { get; private set; }

        public Task PublishAsync(PresencePayload payload, CancellationToken cancellationToken)
        {
            PublishCount++;
            LastPublishedPayload = payload;
            return Task.CompletedTask;
        }

        public Task ClearAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }
    }

    private sealed class BlockingArtworkResolver : IArtworkUrlResolver
    {
        private readonly TaskCompletionSource<ResolvedCatalogMetadata> _tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<ResolvedCatalogMetadata> ResolveMetadataAsync(NowPlayingSnapshot snapshot, CancellationToken cancellationToken = default)
            => _tcs.Task.WaitAsync(cancellationToken);

        public void Release(ResolvedCatalogMetadata metadata)
            => _tcs.TrySetResult(metadata);
    }

    private static async Task WaitForConditionAsync(Func<bool> predicate, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (predicate())
            {
                return;
            }

            await Task.Delay(25);
        }

        Assert.True(predicate(), "Timed out waiting for condition.");
    }
}
