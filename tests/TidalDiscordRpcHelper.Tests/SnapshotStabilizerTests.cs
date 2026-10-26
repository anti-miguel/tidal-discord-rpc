namespace TidalDiscordRpcHelper.Tests;

public sealed class SnapshotStabilizerTests
{
    [Theory]
    [InlineData("https://cdn.example.com/Cover.gif", null, null)]
    [InlineData("https://cdn.example.com/cover.gif", "https://tidal.com/browse/track/1", null)]
    [InlineData("https://cdn.example.com/cover.gif", null, "https://tidal.com/browse/artist/1")]
    public void Process_RepublishesWhenCatalogUrlsChange(string artwork, string? track, string? artist)
    {
        var now = DateTimeOffset.UtcNow;
        var snapshot = new NowPlayingSnapshot("Track", "Artist", null, SessionPlaybackState.Playing,
            null, null, "tidal.exe", now, ArtworkUrl: "https://cdn.example.com/cover.gif");
        var stabilizer = new SnapshotStabilizer(new AppOptions { StabilizationDelayMs = 0 });
        stabilizer.Process(snapshot, now);
        stabilizer.Process(snapshot, now);

        var result = stabilizer.Process(snapshot with { ArtworkUrl = artwork, TrackUrl = track, ArtistUrl = artist }, now);

        Assert.Equal(StabilizerActionKind.Publish, result.Kind);
        Assert.Equal(artwork, result.Payload!.ArtworkUrl);
        Assert.Equal(track, result.Payload.TrackUrl);
        Assert.Equal(artist, result.Payload.ArtistUrl);
    }

    [Fact]
    public void Process_WaitsForStabilizationDelay_BeforePublishingNewTrack()
    {
        var options = CreateOptions();
        var stabilizer = new SnapshotStabilizer(options);
        var firstSeenAtUtc = new DateTimeOffset(2026, 5, 12, 20, 0, 0, TimeSpan.Zero);

        var firstResult = stabilizer.Process(
            CreateSnapshot("Track A", "Artist A", SessionPlaybackState.Playing, TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(3), firstSeenAtUtc),
            firstSeenAtUtc);
        var secondResult = stabilizer.Process(
            CreateSnapshot("Track A", "Artist A", SessionPlaybackState.Playing, TimeSpan.FromSeconds(11), TimeSpan.FromMinutes(3), firstSeenAtUtc.AddSeconds(1)),
            firstSeenAtUtc.AddSeconds(1));
        var publishResult = stabilizer.Process(
            CreateSnapshot("Track A", "Artist A", SessionPlaybackState.Playing, TimeSpan.FromSeconds(12), TimeSpan.FromMinutes(3), firstSeenAtUtc.AddMilliseconds(1600)),
            firstSeenAtUtc.AddMilliseconds(1600));

        Assert.Equal(StabilizerActionKind.None, firstResult.Kind);
        Assert.Equal(StabilizerActionKind.None, secondResult.Kind);
        Assert.Equal(StabilizerActionKind.Publish, publishResult.Kind);
        Assert.Equal("Track A", publishResult.Payload!.TrackTitle);
    }

    [Fact]
    public void Process_SuppressesDuplicateSnapshots_AfterPublishing()
    {
        var options = CreateOptions();
        var stabilizer = new SnapshotStabilizer(options);
        var firstSeenAtUtc = new DateTimeOffset(2026, 5, 12, 20, 0, 0, TimeSpan.Zero);

        stabilizer.Process(
            CreateSnapshot("Track A", "Artist A", SessionPlaybackState.Playing, TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(3), firstSeenAtUtc),
            firstSeenAtUtc);
        stabilizer.Process(
            CreateSnapshot("Track A", "Artist A", SessionPlaybackState.Playing, TimeSpan.FromSeconds(12), TimeSpan.FromMinutes(3), firstSeenAtUtc.AddMilliseconds(1600)),
            firstSeenAtUtc.AddMilliseconds(1600));

        var duplicateResult = stabilizer.Process(
            CreateSnapshot("Track A", "Artist A", SessionPlaybackState.Playing, TimeSpan.FromSeconds(13), TimeSpan.FromMinutes(3), firstSeenAtUtc.AddSeconds(3)),
            firstSeenAtUtc.AddSeconds(3));

        Assert.Equal(StabilizerActionKind.None, duplicateResult.Kind);
    }

    [Fact]
    public void Process_DoesNotClearImmediately_OnTransientInvalidSnapshot()
    {
        var options = CreateOptions();
        var stabilizer = new SnapshotStabilizer(options);
        var firstSeenAtUtc = new DateTimeOffset(2026, 5, 12, 20, 0, 0, TimeSpan.Zero);

        stabilizer.Process(
            CreateSnapshot("Track A", "Artist A", SessionPlaybackState.Playing, TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(3), firstSeenAtUtc),
            firstSeenAtUtc);
        stabilizer.Process(
            CreateSnapshot("Track A", "Artist A", SessionPlaybackState.Playing, TimeSpan.FromSeconds(12), TimeSpan.FromMinutes(3), firstSeenAtUtc.AddMilliseconds(1600)),
            firstSeenAtUtc.AddMilliseconds(1600));

        var invalidResult = stabilizer.Process(
            new NowPlayingSnapshot(
                "",
                "",
                "Album",
                SessionPlaybackState.Playing,
                TimeSpan.FromSeconds(13),
                TimeSpan.FromMinutes(3),
                "tidal.exe",
                firstSeenAtUtc.AddSeconds(2)),
            firstSeenAtUtc.AddSeconds(2));

        Assert.Equal(StabilizerActionKind.None, invalidResult.Kind);
    }

    [Fact]
    public void Process_ClearsOnlyAfter_SessionGoneGracePeriod()
    {
        var options = CreateOptions();
        var stabilizer = new SnapshotStabilizer(options);
        var firstSeenAtUtc = new DateTimeOffset(2026, 5, 12, 20, 0, 0, TimeSpan.Zero);

        stabilizer.Process(
            CreateSnapshot("Track A", "Artist A", SessionPlaybackState.Playing, TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(3), firstSeenAtUtc),
            firstSeenAtUtc);
        stabilizer.Process(
            CreateSnapshot("Track A", "Artist A", SessionPlaybackState.Playing, TimeSpan.FromSeconds(12), TimeSpan.FromMinutes(3), firstSeenAtUtc.AddMilliseconds(1600)),
            firstSeenAtUtc.AddMilliseconds(1600));

        var missingResult = stabilizer.Process(null, firstSeenAtUtc.AddSeconds(3));
        var graceElapsedResult = stabilizer.Process(null, firstSeenAtUtc.AddSeconds(11));

        Assert.Equal(StabilizerActionKind.None, missingResult.Kind);
        Assert.Equal(StabilizerActionKind.Clear, graceElapsedResult.Kind);
    }

    [Fact]
    public void Process_TracksLastPublishedPayload_SeparatelyFromLastObservedSnapshot()
    {
        var options = CreateOptions();
        var stabilizer = new SnapshotStabilizer(options);
        var firstSeenAtUtc = new DateTimeOffset(2026, 5, 12, 20, 0, 0, TimeSpan.Zero);

        stabilizer.Process(
            CreateSnapshot("Track A", "Artist A", SessionPlaybackState.Playing, TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(3), firstSeenAtUtc),
            firstSeenAtUtc);
        var publishResult = stabilizer.Process(
            CreateSnapshot("Track A", "Artist A", SessionPlaybackState.Playing, TimeSpan.FromSeconds(12), TimeSpan.FromMinutes(3), firstSeenAtUtc.AddMilliseconds(1600)),
            firstSeenAtUtc.AddMilliseconds(1600));
        var observedOnlyResult = stabilizer.Process(
            CreateSnapshot("Track A", "Artist A", SessionPlaybackState.Playing, TimeSpan.FromSeconds(13), TimeSpan.FromMinutes(3), firstSeenAtUtc.AddSeconds(3)),
            firstSeenAtUtc.AddSeconds(3));

        Assert.Equal(StabilizerActionKind.Publish, publishResult.Kind);
        Assert.Equal(StabilizerActionKind.None, observedOnlyResult.Kind);
        Assert.Equal("Track A", stabilizer.LastPublishedPayload!.TrackTitle);
        Assert.Equal(TimeSpan.FromSeconds(13), stabilizer.LastObservedSnapshot!.Position);
    }

    [Fact]
    public void Process_Publishes_WhenExactStreamDisplayTextBecomesAvailable_ForCurrentTrack()
    {
        var options = CreateOptions();
        var stabilizer = new SnapshotStabilizer(options);
        var firstSeenAtUtc = new DateTimeOffset(2026, 5, 12, 20, 0, 0, TimeSpan.Zero);

        stabilizer.Process(
            CreateSnapshot("Track A", "Artist A", SessionPlaybackState.Playing, TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(3), firstSeenAtUtc),
            firstSeenAtUtc,
            null);
        stabilizer.Process(
            CreateSnapshot("Track A", "Artist A", SessionPlaybackState.Playing, TimeSpan.FromSeconds(12), TimeSpan.FromMinutes(3), firstSeenAtUtc.AddMilliseconds(1600)),
            firstSeenAtUtc.AddMilliseconds(1600),
            null);

        var result = stabilizer.Process(
            CreateSnapshot("Track A", "Artist A", SessionPlaybackState.Playing, TimeSpan.FromSeconds(13), TimeSpan.FromMinutes(3), firstSeenAtUtc.AddSeconds(3)),
            firstSeenAtUtc.AddSeconds(3),
            "FLAC · 24-bit · 96.0 kHz");

        Assert.Equal(StabilizerActionKind.Publish, result.Kind);
        Assert.Equal("FLAC · 24-bit · 96.0 kHz", result.Payload!.ExactStreamDisplayText);
    }

    [Fact]
    public void Process_Publishes_WhenExactStreamDisplayTextIsRemoved_ForCurrentTrack()
    {
        var options = CreateOptions();
        var stabilizer = new SnapshotStabilizer(options);
        var firstSeenAtUtc = new DateTimeOffset(2026, 5, 12, 20, 0, 0, TimeSpan.Zero);

        stabilizer.Process(
            CreateSnapshot("Track A", "Artist A", SessionPlaybackState.Playing, TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(3), firstSeenAtUtc),
            firstSeenAtUtc,
            "FLAC · 24-bit · 96.0 kHz");
        stabilizer.Process(
            CreateSnapshot("Track A", "Artist A", SessionPlaybackState.Playing, TimeSpan.FromSeconds(12), TimeSpan.FromMinutes(3), firstSeenAtUtc.AddMilliseconds(1600)),
            firstSeenAtUtc.AddMilliseconds(1600),
            "FLAC · 24-bit · 96.0 kHz");

        var result = stabilizer.Process(
            CreateSnapshot("Track A", "Artist A", SessionPlaybackState.Playing, TimeSpan.FromSeconds(13), TimeSpan.FromMinutes(3), firstSeenAtUtc.AddSeconds(3)),
            firstSeenAtUtc.AddSeconds(3),
            null);

        Assert.Equal(StabilizerActionKind.Publish, result.Kind);
        Assert.Null(result.Payload!.ExactStreamDisplayText);
    }

    private static AppOptions CreateOptions()
    {
        return new AppOptions
        {
            DryRun = true,
            AcceptedTidalAppIds = ["tidal.exe"],
            RejectedAppIds = ["chrome.exe"],
            StabilizationDelayMs = 1500,
            SessionGoneGracePeriodMs = 7000,
            EnableTimestamps = true
        }.Normalize();
    }

    private static NowPlayingSnapshot CreateSnapshot(
        string title,
        string artist,
        SessionPlaybackState playbackState,
        TimeSpan? position,
        TimeSpan? duration,
        DateTimeOffset observedAtUtc)
    {
        return new NowPlayingSnapshot(
            title,
            artist,
            "Album",
            playbackState,
            position,
            duration,
            "tidal.exe",
            observedAtUtc);
    }
}
