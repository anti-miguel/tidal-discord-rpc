namespace TidalDiscordRpcHelper.Tests;

public sealed class ExactStreamLogParserTests
{
    [Theory]
    [InlineData("[]")]
    [InlineData("{\"signal\":123}")]
    [InlineData("{\"signal\":\"media.state\",\"state\":[]}")]
    [InlineData("{\"signal\":\"media.duration\",\"duration\":\"bad\"}")]
    [InlineData("{\"signal\":\"media.duration\",\"duration\":-1}")]
    [InlineData("{\"signal\":\"media.duration\",\"duration\":1e300}")]
    public void TryParse_IgnoresMalformedMetadata(string json)
    {
        Assert.Null(new ExactStreamLogParser().TryParse("(Thu May 14 2026 18:00:00) " + json));
    }

    [Fact]
    public void TryParse_ParsesAudioMetadataLine()
    {
        var parser = new ExactStreamLogParser();
        var expectedObservedAtUtc = new DateTimeOffset(
            new DateTime(2026, 5, 14, 17, 52, 41),
            TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 5, 14, 17, 52, 41)))
            .ToUniversalTime();

        var result = parser.TryParse("(Thu May 14 2026 17:52:41) [TRACE] -  AudioMetadata [ channels: 2 bitsPerSample: 24 sampleRate: 96000 ]");

        Assert.NotNull(result);
        Assert.Equal(2, result!.Channels);
        Assert.Equal(24, result.BitDepth);
        Assert.Equal(96000, result.SampleRateHz);
        Assert.Equal(expectedObservedAtUtc, result.ObservedAtUtc);
    }

    [Fact]
    public void TryParse_ParsesDecoderGotAudioMetadataLine_AsAuthoritativeActualStream()
    {
        var parser = new ExactStreamLogParser();

        var result = parser.TryParse("(Thu May 14 2026 18:25:11) [INFO] -  Decoder got  8036518  total frames for  AudioMetadata [ channels: 2 bitsPerSample: 24 sampleRate: 44100 ]");

        Assert.NotNull(result);
        Assert.Equal(2, result!.Channels);
        Assert.Equal(24, result.BitDepth);
        Assert.Equal(44100, result.SampleRateHz);
    }

    [Fact]
    public void TryParse_IgnoresCapabilityDumpAudioMetadataLines()
    {
        var parser = new ExactStreamLogParser();

        var result = parser.TryParse("(Thu May 14 2026 18:25:11) [TRACE] -  AudioMetadata [ channels: 2 bitsPerSample: 24 sampleRate: 64000 ]  => not supported");

        Assert.Null(result);
    }

    [Fact]
    public void TryParse_ParsesUrlLine_AndInfersContainer()
    {
        var parser = new ExactStreamLogParser();

        var result = parser.TryParse("(Thu May 14 2026 17:52:41) [TRACE] -  URL: [  https://lgf.audio.tidal.com/mediatracks/example/0.flac?token=abc  ]");

        Assert.NotNull(result);
        Assert.Equal("https://lgf.audio.tidal.com/mediatracks/example/0.flac?token=abc", result!.StreamUrl);
        Assert.Equal("FLAC", result.CodecOrContainer);
    }

    [Fact]
    public void TryParse_ParsesMediaStateLine()
    {
        var parser = new ExactStreamLogParser();
        var expectedObservedAtUtc = new DateTimeOffset(
            new DateTime(2026, 5, 14, 17, 52, 41),
            TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 5, 14, 17, 52, 41)))
            .ToUniversalTime();

        var result = parser.TryParse("(Thu May 14 2026 17:52:41) [TRACE] -  {\"signal\": \"media.state\", \"state\": \"active\", \"url\": \"https://lgf.audio.tidal.com/mediatracks/example/0.flac?token=abc\"}");

        Assert.NotNull(result);
        Assert.Equal("active", result!.MediaState);
        Assert.Equal("https://lgf.audio.tidal.com/mediatracks/example/0.flac?token=abc", result.StreamUrl);
        Assert.Equal(expectedObservedAtUtc, result.ObservedAtUtc);
        Assert.Equal(expectedObservedAtUtc, result.ActivatedAtUtc);
    }

    [Fact]
    public void TryParse_ParsesMediaDurationLine()
    {
        var parser = new ExactStreamLogParser();

        var result = parser.TryParse("(Thu May 14 2026 17:52:41) [TRACE] -  {\"signal\": \"media.duration\", \"duration\": 180.70589569160998, \"url\": \"https://lgf.audio.tidal.com/mediatracks/example/0.flac?token=abc\"}");

        Assert.NotNull(result);
        Assert.Equal(TimeSpan.FromSeconds(180.70589569160998), result!.Duration);
    }

    [Fact]
    public void TryParse_ReturnsNull_ForIrrelevantLine()
    {
        var parser = new ExactStreamLogParser();

        var result = parser.TryParse("(Thu May 14 2026 17:52:41) [TRACE] -  Download time : [  28  milliseconds ]");

        Assert.Null(result);
    }
}
