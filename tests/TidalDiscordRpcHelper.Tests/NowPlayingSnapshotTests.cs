namespace TidalDiscordRpcHelper.Tests;

public sealed class NowPlayingSnapshotTests
{
    [Fact]
    public void IsValidForPublishing_ReturnsTrue_WhenTitleAndArtistExist()
    {
        var snapshot = new NowPlayingSnapshot(
            "Track",
            "Artist",
            null,
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(15),
            TimeSpan.FromMinutes(3),
            "tidal.exe",
            DateTimeOffset.UtcNow);

        Assert.True(snapshot.IsValidForPublishing);
    }

    [Fact]
    public void IsValidForPublishing_ReturnsFalse_WhenTitleIsBlank()
    {
        var snapshot = new NowPlayingSnapshot(
            "",
            "Artist",
            "Album",
            SessionPlaybackState.Playing,
            null,
            null,
            "tidal.exe",
            DateTimeOffset.UtcNow);

        Assert.False(snapshot.IsValidForPublishing);
    }

    [Fact]
    public void IsValidForPublishing_ReturnsFalse_WhenArtistIsBlank()
    {
        var snapshot = new NowPlayingSnapshot(
            "Track",
            " ",
            "Album",
            SessionPlaybackState.Playing,
            null,
            null,
            "tidal.exe",
            DateTimeOffset.UtcNow);

        Assert.False(snapshot.IsValidForPublishing);
    }
}
