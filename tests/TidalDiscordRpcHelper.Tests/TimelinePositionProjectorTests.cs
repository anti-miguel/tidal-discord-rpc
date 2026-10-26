namespace TidalDiscordRpcHelper.Tests;

public sealed class TimelinePositionProjectorTests
{
    [Fact]
    public void Project_AdvancesPosition_FromLastUpdatedTime_WhenPlaying()
    {
        var observedAtUtc = new DateTimeOffset(2026, 5, 13, 15, 10, 0, TimeSpan.Zero);
        var lastUpdatedTime = observedAtUtc.AddSeconds(-30);

        var projected = TimelinePositionProjector.Project(
            SessionPlaybackState.Playing,
            TimeSpan.FromMilliseconds(12),
            TimeSpan.FromMinutes(3),
            lastUpdatedTime,
            playbackRate: 1.0,
            observedAtUtc);

        Assert.NotNull(projected);
        Assert.InRange(
            projected.Value,
            TimeSpan.FromSeconds(30.010),
            TimeSpan.FromSeconds(30.014));
    }

    [Fact]
    public void Project_ClampsProjectedPosition_ToDuration()
    {
        var observedAtUtc = new DateTimeOffset(2026, 5, 13, 15, 10, 0, TimeSpan.Zero);
        var lastUpdatedTime = observedAtUtc.AddMinutes(-10);

        var projected = TimelinePositionProjector.Project(
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(90),
            lastUpdatedTime,
            playbackRate: 1.0,
            observedAtUtc);

        Assert.Equal(TimeSpan.FromSeconds(90), projected);
    }
}
