namespace TidalDiscordRpcHelper.Tests;

public sealed class ArtworkFlowTests
{
    [Fact]
    public void ArtworkLocalPath_FlowsFromObservation_IntoSnapshotAndPayload()
    {
        const string artworkLocalPath = @"Artwork\abc123.bin";
        const string artworkUrl = "https://resources.tidal.com/images/abc/640x640.jpg";

        var observation = new SessionObservation(
            "com.squirrel.TIDAL.TIDAL",
            "Track",
            "Artist",
            "Album",
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(20),
            TimeSpan.FromMinutes(3),
            new DateTimeOffset(2026, 5, 13, 14, 0, 0, TimeSpan.Zero),
            artworkLocalPath);

        var snapshot = NowPlayingSnapshot.FromObservation(observation) with { ArtworkUrl = artworkUrl };
        var payload = PresencePayload.FromSnapshot(snapshot, enableTimestamps: true);

        Assert.Equal(artworkLocalPath, snapshot.ArtworkLocalPath);
        Assert.Equal(artworkUrl, snapshot.ArtworkUrl);
        Assert.NotNull(payload);
        Assert.Equal(artworkLocalPath, payload!.ArtworkLocalPath);
        Assert.Equal(artworkUrl, payload.ArtworkUrl);
    }
}
