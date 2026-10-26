namespace TidalDiscordRpcHelper.Tests;

public sealed class PresencePayloadTests
{
    [Fact]
    public void FromSnapshot_UsesTimestamps_WhenPlayingAndTimelineIsSane()
    {
        var observedAtUtc = new DateTimeOffset(2026, 5, 12, 20, 0, 0, TimeSpan.Zero);
        var snapshot = new NowPlayingSnapshot(
            "Track",
            "Artist",
            "Album",
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(30),
            TimeSpan.FromMinutes(3),
            "tidal.exe",
            observedAtUtc);

        var payload = PresencePayload.FromSnapshot(snapshot, enableTimestamps: true);

        Assert.NotNull(payload);
        Assert.Equal(observedAtUtc - TimeSpan.FromSeconds(30), payload!.StartedAtUtc);
        Assert.Equal(observedAtUtc + TimeSpan.FromSeconds(150), payload.EndsAtUtc);
    }

    [Fact]
    public void FromSnapshot_DoesNotUseTimestamps_WhenPaused()
    {
        var snapshot = new NowPlayingSnapshot(
            "Track",
            "Artist",
            "Album",
            SessionPlaybackState.Paused,
            TimeSpan.FromSeconds(30),
            TimeSpan.FromMinutes(3),
            "tidal.exe",
            new DateTimeOffset(2026, 5, 12, 20, 0, 0, TimeSpan.Zero));

        var payload = PresencePayload.FromSnapshot(snapshot, enableTimestamps: true);

        Assert.NotNull(payload);
        Assert.Null(payload!.StartedAtUtc);
        Assert.Null(payload.EndsAtUtc);
    }

    [Fact]
    public void FromSnapshot_DoesNotUseTimestamps_WhenTimelineIsInvalid()
    {
        var snapshot = new NowPlayingSnapshot(
            "Track",
            "Artist",
            "Album",
            SessionPlaybackState.Playing,
            TimeSpan.FromMinutes(4),
            TimeSpan.FromMinutes(3),
            "tidal.exe",
            new DateTimeOffset(2026, 5, 12, 20, 0, 0, TimeSpan.Zero));

        var payload = PresencePayload.FromSnapshot(snapshot, enableTimestamps: true);

        Assert.NotNull(payload);
        Assert.Null(payload!.StartedAtUtc);
        Assert.Null(payload.EndsAtUtc);
    }

    [Fact]
    public void FromSnapshot_PreservesArtworkUrl()
    {
        var snapshot = new NowPlayingSnapshot(
            "Track",
            "Artist",
            "Album",
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(30),
            TimeSpan.FromMinutes(3),
            "tidal.exe",
            new DateTimeOffset(2026, 5, 12, 20, 0, 0, TimeSpan.Zero),
            @"Artwork\cover.png",
            "https://resources.tidal.com/images/abc/640x640.jpg");

        var payload = PresencePayload.FromSnapshot(snapshot, enableTimestamps: true);

        Assert.NotNull(payload);
        Assert.Equal("https://resources.tidal.com/images/abc/640x640.jpg", payload!.ArtworkUrl);
    }

    [Fact]
    public void FromSnapshot_PreservesExactStreamDisplayText()
    {
        var snapshot = new NowPlayingSnapshot(
            "Track",
            "Artist",
            "Album",
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(30),
            TimeSpan.FromMinutes(3),
            "tidal.exe",
            new DateTimeOffset(2026, 5, 12, 20, 0, 0, TimeSpan.Zero));

        var payload = PresencePayload.FromSnapshot(
            snapshot,
            enableTimestamps: true,
            exactStreamDisplayText: "FLAC · 24-bit · 96.0 kHz");

        Assert.NotNull(payload);
        Assert.Equal("FLAC · 24-bit · 96.0 kHz", payload!.ExactStreamDisplayText);
    }

    [Fact]
    public void FromSnapshot_PreservesOfficialTrackAndArtistUrls()
    {
        var snapshot = new NowPlayingSnapshot(
            "Track",
            "Artist",
            "Album",
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(30),
            TimeSpan.FromMinutes(3),
            "tidal.exe",
            new DateTimeOffset(2026, 5, 12, 20, 0, 0, TimeSpan.Zero),
            null,
            "https://resources.tidal.com/images/abc/640x640.jpg",
            "https://tidal.com/browse/track/123",
            "https://tidal.com/browse/artist/456");

        var payload = PresencePayload.FromSnapshot(snapshot, enableTimestamps: true);

        Assert.NotNull(payload);
        Assert.Equal("https://tidal.com/browse/track/123", payload!.TrackUrl);
        Assert.Equal("https://tidal.com/browse/artist/456", payload.ArtistUrl);
    }
}
