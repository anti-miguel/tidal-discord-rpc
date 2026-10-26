namespace TidalDiscordRpcHelper.Tests;

public sealed class ExactStreamCorrelatorTests
{
    [Theory]
    [InlineData(SessionPlaybackState.Paused)]
    [InlineData(SessionPlaybackState.Stopped)]
    public void TryCorrelate_DropsCachedEvidence_WhenPlaybackStopsWithoutObservation(SessionPlaybackState state)
    {
        var now = DateTimeOffset.UtcNow;
        var snapshot = new NowPlayingSnapshot("Track", "Artist", null, SessionPlaybackState.Playing,
            null, null, "tidal.exe", now);
        var observation = new ExactStreamObservation(null, "FLAC", 96000, 24, 2, null, "active", now, now);
        var correlator = new ExactStreamCorrelator(true, TimeSpan.FromSeconds(5));
        Assert.NotNull(correlator.TryCorrelate(snapshot, observation, now));

        Assert.Null(correlator.TryCorrelate(snapshot with { PlaybackState = state }, null, now));
        Assert.Null(correlator.TryCorrelate(snapshot, null, now));
    }

    [Fact]
    public void TryCorrelate_DoesNotResurrectEvidence_WhenReturningToAnEarlierTrack()
    {
        var now = DateTimeOffset.UtcNow;
        var snapshot = new NowPlayingSnapshot("Track", "Artist", null, SessionPlaybackState.Playing,
            null, null, "tidal.exe", now);
        var observation = new ExactStreamObservation(null, "FLAC", 96000, 24, 2, null, "active", now, now);
        var correlator = new ExactStreamCorrelator(true, TimeSpan.FromSeconds(5));
        Assert.NotNull(correlator.TryCorrelate(snapshot, observation, now));

        Assert.Null(correlator.TryCorrelate(snapshot with { TrackTitle = "Other" }, null, now));
        Assert.Null(correlator.TryCorrelate(snapshot, null, now));
    }

    [Fact]
    public void TryCorrelate_ReturnsExactStreamInfo_WhenObservationIsFreshAndActive()
    {
        var now = new DateTimeOffset(2026, 5, 14, 18, 0, 0, TimeSpan.Zero);
        var correlator = new ExactStreamCorrelator(requireFreshCorrelation: true, freshnessWindow: TimeSpan.FromSeconds(5));
        var snapshot = new NowPlayingSnapshot(
            "Track",
            "Artist",
            "Album",
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(12),
            TimeSpan.FromMinutes(3),
            "com.squirrel.tidal.tidal",
            now);
        var observation = new ExactStreamObservation(
            "https://lgf.audio.tidal.com/mediatracks/example/0.flac?token=abc",
            "FLAC",
            96000,
            24,
            2,
            TimeSpan.FromMinutes(3),
            "active",
            now.AddSeconds(-1),
            now.AddSeconds(-1));

        var result = correlator.TryCorrelate(snapshot, observation, now);

        Assert.NotNull(result);
        Assert.Equal("FLAC", result!.CodecOrContainer);
        Assert.Equal(96000, result.SampleRateHz);
        Assert.Equal(24, result.BitDepth);
        Assert.Equal(2, result.Channels);
        Assert.Equal("player.log", result.Source);
    }

    [Fact]
    public void TryCorrelate_ReturnsNull_WhenObservationIsStale()
    {
        var now = new DateTimeOffset(2026, 5, 14, 18, 0, 10, TimeSpan.Zero);
        var correlator = new ExactStreamCorrelator(requireFreshCorrelation: true, freshnessWindow: TimeSpan.FromSeconds(5));
        var snapshot = new NowPlayingSnapshot(
            "Track",
            "Artist",
            null,
            SessionPlaybackState.Playing,
            null,
            null,
            "com.squirrel.tidal.tidal",
            now);
        var observation = new ExactStreamObservation(
            "https://lgf.audio.tidal.com/mediatracks/example/0.flac?token=abc",
            "FLAC",
            96000,
            24,
            2,
            null,
            "active",
            now.AddSeconds(-8),
            now.AddSeconds(-8));

        var result = correlator.TryCorrelate(snapshot, observation, now);

        Assert.Null(result);
    }

    [Fact]
    public void TryCorrelate_ReturnsNull_WhenPlaybackStateIsNotActive()
    {
        var now = new DateTimeOffset(2026, 5, 14, 18, 0, 0, TimeSpan.Zero);
        var correlator = new ExactStreamCorrelator(requireFreshCorrelation: true, freshnessWindow: TimeSpan.FromSeconds(5));
        var snapshot = new NowPlayingSnapshot(
            "Track",
            "Artist",
            null,
            SessionPlaybackState.Paused,
            null,
            null,
            "com.squirrel.tidal.tidal",
            now);
        var observation = new ExactStreamObservation(
            "https://lgf.audio.tidal.com/mediatracks/example/0.flac?token=abc",
            "FLAC",
            96000,
            24,
            2,
            null,
            "paused",
            now,
            now);

        var result = correlator.TryCorrelate(snapshot, observation, now);

        Assert.Null(result);
    }

    [Fact]
    public void TryCorrelate_ReusesLastExactStreamInfo_ForSameTrack_WhenFreshEvidenceHasGoneQuiet()
    {
        var firstSeenAtUtc = new DateTimeOffset(2026, 5, 14, 18, 0, 0, TimeSpan.Zero);
        var correlator = new ExactStreamCorrelator(requireFreshCorrelation: true, freshnessWindow: TimeSpan.FromSeconds(5));
        var snapshot = new NowPlayingSnapshot(
            "Track",
            "Artist",
            "Album",
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromMinutes(3),
            "com.squirrel.tidal.tidal",
            firstSeenAtUtc);
        var observation = new ExactStreamObservation(
            "https://lgf.audio.tidal.com/mediatracks/example/0.flac?token=abc",
            "FLAC",
            96000,
            24,
            2,
            TimeSpan.FromMinutes(3),
            "active",
            firstSeenAtUtc,
            firstSeenAtUtc);

        var firstResult = correlator.TryCorrelate(snapshot, observation, firstSeenAtUtc);
        var secondResult = correlator.TryCorrelate(
            snapshot with { Position = TimeSpan.FromSeconds(20), ObservedAtUtc = firstSeenAtUtc.AddSeconds(12) },
            null,
            firstSeenAtUtc.AddSeconds(12));

        Assert.NotNull(firstResult);
        Assert.NotNull(secondResult);
        Assert.Equal(firstResult, secondResult);
    }

    [Fact]
    public void TryCorrelate_DoesNotReuseLastExactStreamInfo_WhenTrackChanges()
    {
        var firstSeenAtUtc = new DateTimeOffset(2026, 5, 14, 18, 0, 0, TimeSpan.Zero);
        var correlator = new ExactStreamCorrelator(requireFreshCorrelation: true, freshnessWindow: TimeSpan.FromSeconds(5));
        var observation = new ExactStreamObservation(
            "https://lgf.audio.tidal.com/mediatracks/example/0.flac?token=abc",
            "FLAC",
            96000,
            24,
            2,
            TimeSpan.FromMinutes(3),
            "active",
            firstSeenAtUtc,
            firstSeenAtUtc);

        correlator.TryCorrelate(
            new NowPlayingSnapshot("Track A", "Artist", "Album", SessionPlaybackState.Playing, TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(3), "com.squirrel.tidal.tidal", firstSeenAtUtc),
            observation,
            firstSeenAtUtc);

        var result = correlator.TryCorrelate(
            new NowPlayingSnapshot("Track B", "Artist", "Album", SessionPlaybackState.Playing, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(3), "com.squirrel.tidal.tidal", firstSeenAtUtc.AddSeconds(10)),
            null,
            firstSeenAtUtc.AddSeconds(10));

        Assert.Null(result);
    }
}
