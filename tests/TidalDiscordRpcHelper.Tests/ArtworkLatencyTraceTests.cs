namespace TidalDiscordRpcHelper.Tests;

public sealed class ArtworkLatencyTraceTests
{
    [Fact]
    public void Breakdown_RecordsStageOffsetsDurationsAndFirstPresence_OnlyOnce()
    {
        var clock = new ManualClock();
        var trace = new ArtworkLatencyTrace(clock);
        using (trace.Measure("appleCatalog")) clock.Advance(100);
        using (trace.Measure("playlist")) clock.Advance(20);
        trace.PresencePublished();
        using (trace.Measure("ffmpeg")) clock.Advance(2000);
        using (trace.Measure("upload")) clock.Advance(80);
        trace.ResolutionCompleted("https://cdn.example.com/cover.gif", "animated");
        Assert.False(trace.IsReadyToReport("https://cdn.example.com/cover.jpg"));
        Assert.True(trace.IsReadyToReport("https://cdn.example.com/cover.gif"));
        var line = trace.Complete();
        Assert.Contains("start=2026-10-19T12:00:00.0000000+00:00", line);
        Assert.Contains("total=2200ms firstPresence=120ms outcome=animated", line);
        Assert.Contains("appleCatalog@0ms=100ms playlist@100ms=20ms ffmpeg@120ms=2000ms upload@2120ms=80ms", line);
        Assert.Null(trace.Complete());
    }

    [Fact]
    public void Breakdown_ReportsCacheAndSupersededWorkWithoutInventingStages()
    {
        var trace = new ArtworkLatencyTrace(new ManualClock());
        trace.CacheHit("manifest");
        var line = trace.Complete("superseded");
        Assert.Contains("cache=manifest", line);
        Assert.Contains("firstPresence=n/a outcome=superseded", line);
        Assert.DoesNotContain("ffmpeg@", line);
    }

    private sealed class ManualClock : TimeProvider
    {
        private long _milliseconds;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => _milliseconds;
        public override DateTimeOffset GetUtcNow() => new(2026, 10, 19, 12, 0, 0, TimeSpan.Zero);
        public void Advance(long milliseconds) => _milliseconds += milliseconds;
    }
}
