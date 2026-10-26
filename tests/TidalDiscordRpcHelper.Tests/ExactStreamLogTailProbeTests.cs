namespace TidalDiscordRpcHelper.Tests;

public sealed class ExactStreamLogTailProbeTests
{
    [Fact]
    public async Task ReadLatestObservationAsync_ReturnsMergedObservation_ForLatestActiveUrl()
    {
        var tempDirectory = Directory.CreateTempSubdirectory();
        try
        {
            var logPath = Path.Combine(tempDirectory.FullName, "player.log");
            await File.WriteAllLinesAsync(logPath,
            [
                "(Thu May 14 2026 17:52:41) [TRACE] -  URL: [  https://lgf.audio.tidal.com/mediatracks/example/0.flac?token=abc  ]",
                "(Thu May 14 2026 17:52:41) [TRACE] -  {\"signal\": \"media.state\", \"state\": \"active\", \"url\": \"https://lgf.audio.tidal.com/mediatracks/example/0.flac?token=abc\"}",
                "(Thu May 14 2026 17:52:41) [TRACE] -  {\"signal\": \"media.duration\", \"duration\": 180.70589569160998, \"url\": \"https://lgf.audio.tidal.com/mediatracks/example/0.flac?token=abc\"}",
                "(Thu May 14 2026 17:52:41) [TRACE] -  AudioMetadata [ channels: 2 bitsPerSample: 24 sampleRate: 96000 ]"
            ]);

            var probe = new ExactStreamLogTailProbe(logPath, new ExactStreamLogParser(), _ => { });

            var result = await probe.ReadLatestObservationAsync(CancellationToken.None);

            Assert.NotNull(result);
            Assert.Equal("https://lgf.audio.tidal.com/mediatracks/example/0.flac?token=abc", result!.StreamUrl);
            Assert.Equal("FLAC", result.CodecOrContainer);
            Assert.Equal(96000, result.SampleRateHz);
            Assert.Equal(24, result.BitDepth);
            Assert.Equal(2, result.Channels);
            Assert.Equal("active", result.MediaState);
            Assert.Equal(TimeSpan.FromSeconds(180.70589569160998), result.Duration);
        }
        finally
        {
            tempDirectory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task ReadLatestObservationAsync_ReturnsNull_WhenFileIsMissing()
    {
        var warnings = new List<string>();
        var probe = new ExactStreamLogTailProbe(
            Path.Combine("missing-" + Guid.NewGuid().ToString("N"), "player.log"),
            new ExactStreamLogParser(),
            warnings.Add);

        var result = await probe.ReadLatestObservationAsync(CancellationToken.None);

        Assert.Null(result);
        Assert.Single(warnings);
    }

    [Fact]
    public async Task ReadLatestObservationAsync_TreatsFreshUrlOnlyActivity_AsCurrentActiveObservation()
    {
        var tempDirectory = Directory.CreateTempSubdirectory();
        try
        {
            var logPath = Path.Combine(tempDirectory.FullName, "player.log");
            await File.WriteAllLinesAsync(logPath,
            [
                "(Thu May 14 2026 17:52:41) [TRACE] -  URL: [  https://lgf.audio.tidal.com/mediatracks/example/0.flac?token=abc  ]",
                "(Thu May 14 2026 17:52:42) [TRACE] -  URL: [  https://lgf.audio.tidal.com/mediatracks/example/0.flac?token=abc  ]"
            ]);

            var probe = new ExactStreamLogTailProbe(logPath, new ExactStreamLogParser(), _ => { });

            var result = await probe.ReadLatestObservationAsync(CancellationToken.None);

            Assert.NotNull(result);
            Assert.Equal("active", result!.MediaState);
            Assert.Equal("FLAC", result.CodecOrContainer);
        }
        finally
        {
            tempDirectory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task ReadLatestObservationAsync_OnFirstRead_ReconstructsExactStreamFromEarlierCurrentTrackEntries()
    {
        var tempDirectory = Directory.CreateTempSubdirectory();
        try
        {
            var logPath = Path.Combine(tempDirectory.FullName, "player.log");
            var currentUrl = "https://lgf.audio.tidal.com/mediatracks/example/0.flac?token=abc";
            var fillerLines = Enumerable.Range(0, 260)
                .Select(index => $"(Thu May 14 2026 18:45:{index % 60:00}) [TRACE] -  filler line {index:D4} {new string('x', 320)}")
                .ToArray();

            await File.WriteAllLinesAsync(logPath,
            [
                $"(Thu May 14 2026 18:44:42) [TRACE] -  URL: [  {currentUrl}  ]",
                "(Thu May 14 2026 18:44:42) [INFO] -  Decoder got  2688001  total frames for  AudioMetadata [ channels: 2 bitsPerSample: 24 sampleRate: 44100 ]",
                $"(Thu May 14 2026 18:44:42) [TRACE] -  {{\"signal\": \"media.state\", \"state\": \"active\", \"url\": \"{currentUrl}\"}}",
                .. fillerLines,
                $"(Thu May 14 2026 18:52:58) [TRACE] -  {{\"signal\": \"media.state\", \"state\": \"active\", \"url\": \"{currentUrl}\"}}"
            ]);

            var probe = new ExactStreamLogTailProbe(logPath, new ExactStreamLogParser(), _ => { });

            var result = await probe.ReadLatestObservationAsync(CancellationToken.None);

            Assert.NotNull(result);
            Assert.Equal(currentUrl, result!.StreamUrl);
            Assert.Equal(44100, result.SampleRateHz);
            Assert.Equal(24, result.BitDepth);
            Assert.Equal(2, result.Channels);
        }
        finally
        {
            tempDirectory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task ReadLatestObservationAsync_PreservesExactStreamTuple_WhenSignedStreamTokenRefreshes()
    {
        var tempDirectory = Directory.CreateTempSubdirectory();
        try
        {
            var logPath = Path.Combine(tempDirectory.FullName, "player.log");
            var originalUrl = "https://lgf.audio.tidal.com/mediatracks/example/0.flac?token=abc";
            var refreshedUrl = "https://lgf.audio.tidal.com/mediatracks/example/0.flac?token=xyz";

            await File.WriteAllLinesAsync(logPath,
            [
                $"(Thu May 14 2026 18:44:42) [TRACE] -  URL: [  {originalUrl}  ]",
                "(Thu May 14 2026 18:44:42) [INFO] -  Decoder got  2688001  total frames for  AudioMetadata [ channels: 2 bitsPerSample: 24 sampleRate: 44100 ]",
                $"(Thu May 14 2026 18:44:42) [TRACE] -  {{\"signal\": \"media.state\", \"state\": \"active\", \"url\": \"{originalUrl}\"}}",
                $"(Thu May 14 2026 18:48:40) [TRACE] -  URL: [  {refreshedUrl}  ]",
                $"(Thu May 14 2026 18:48:41) [TRACE] -  {{\"signal\": \"media.state\", \"state\": \"active\", \"url\": \"{refreshedUrl}\"}}"
            ]);

            var probe = new ExactStreamLogTailProbe(logPath, new ExactStreamLogParser(), _ => { });

            var result = await probe.ReadLatestObservationAsync(CancellationToken.None);

            Assert.NotNull(result);
            Assert.Equal(refreshedUrl, result!.StreamUrl);
            Assert.Equal("FLAC", result.CodecOrContainer);
            Assert.Equal(44100, result.SampleRateHz);
            Assert.Equal(24, result.BitDepth);
            Assert.Equal(2, result.Channels);
        }
        finally
        {
            tempDirectory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task ReadLatestObservationAsync_DoesNotReplaceCurrentDetailedTuple_WithPrefetchedUrlOnlyObservation()
    {
        var tempDirectory = Directory.CreateTempSubdirectory();
        try
        {
            var logPath = Path.Combine(tempDirectory.FullName, "player.log");
            var currentUrl = "https://lgf.audio.tidal.com/mediatracks/current/0.flac?token=abc";
            var prefetchedNextUrl = "https://lgf.audio.tidal.com/mediatracks/next/0.flac?token=xyz";

            await File.WriteAllLinesAsync(logPath,
            [
                $"(Thu May 14 2026 18:44:42) [TRACE] -  URL: [  {currentUrl}  ]",
                "(Thu May 14 2026 18:44:42) [INFO] -  Decoder got  2688001  total frames for  AudioMetadata [ channels: 2 bitsPerSample: 24 sampleRate: 44100 ]",
                $"(Thu May 14 2026 18:44:42) [TRACE] -  {{\"signal\": \"media.state\", \"state\": \"active\", \"url\": \"{currentUrl}\"}}",
                $"(Thu May 14 2026 18:46:10) [TRACE] -  URL: [  {prefetchedNextUrl}  ]"
            ]);

            var probe = new ExactStreamLogTailProbe(logPath, new ExactStreamLogParser(), _ => { });

            var result = await probe.ReadLatestObservationAsync(CancellationToken.None);

            Assert.NotNull(result);
            Assert.Equal(currentUrl, result!.StreamUrl);
            Assert.Equal("FLAC", result.CodecOrContainer);
            Assert.Equal(44100, result.SampleRateHz);
            Assert.Equal(24, result.BitDepth);
            Assert.Equal(2, result.Channels);
        }
        finally
        {
            tempDirectory.Delete(recursive: true);
        }
    }
}
