namespace TidalDiscordRpcHelper.Tests;

public sealed class TidalSessionMatcherTests
{
    [Fact]
    public void Match_ReturnsCandidate_WhenAcceptedIdsAreEmpty()
    {
        var options = new AppOptions
        {
            DryRun = true,
            AcceptedTidalAppIds = [],
            RejectedAppIds = ["chrome.exe"]
        }.Normalize();

        var matcher = new TidalSessionMatcher(options);
        var observation = new SessionObservation(
            "tidal.exe",
            "Track",
            "Artist",
            "Album",
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromMinutes(3),
            DateTimeOffset.UtcNow);

        var decision = matcher.Match(observation);

        Assert.Equal(SessionMatchKind.Candidate, decision.Kind);
    }

    [Fact]
    public void Match_ReturnsAccepted_ForConfiguredNativeSourceAppId()
    {
        var options = new AppOptions
        {
            DryRun = true,
            AcceptedTidalAppIds = ["tidal.exe"],
            RejectedAppIds = ["chrome.exe"]
        }.Normalize();

        var matcher = new TidalSessionMatcher(options);
        var observation = new SessionObservation(
            "tidal.exe",
            "Track",
            "Artist",
            "Album",
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromMinutes(3),
            DateTimeOffset.UtcNow);

        var decision = matcher.Match(observation);

        Assert.Equal(SessionMatchKind.Accepted, decision.Kind);
    }

    [Fact]
    public void Match_ReturnsRejected_ForKnownBrowserSourceAppId()
    {
        var options = new AppOptions
        {
            DryRun = true,
            AcceptedTidalAppIds = ["tidal.exe"],
            RejectedAppIds = ["chrome.exe", "msedge.exe"]
        }.Normalize();

        var matcher = new TidalSessionMatcher(options);
        var observation = new SessionObservation(
            "chrome.exe",
            "TIDAL - Track",
            "Artist",
            "Album",
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromMinutes(3),
            DateTimeOffset.UtcNow);

        var decision = matcher.Match(observation);

        Assert.Equal(SessionMatchKind.Rejected, decision.Kind);
    }

    [Fact]
    public void Match_DoesNotAccept_MetadataOnlyTidalSignal()
    {
        var options = new AppOptions
        {
            DryRun = true,
            AcceptedTidalAppIds = ["tidal.exe"],
            RejectedAppIds = ["chrome.exe"]
        }.Normalize();

        var matcher = new TidalSessionMatcher(options);
        var observation = new SessionObservation(
            "unknown-player.exe",
            "TIDAL - Track",
            "Artist",
            "Album",
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromMinutes(3),
            DateTimeOffset.UtcNow);

        var decision = matcher.Match(observation);

        Assert.NotEqual(SessionMatchKind.Accepted, decision.Kind);
    }
}
