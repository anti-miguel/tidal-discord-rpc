namespace TidalDiscordRpcHelper.Tests;

public sealed class ExactStreamFormatterTests
{
    [Fact]
    public void FormatCompact_ReturnsCompactDisplayText()
    {
        var info = new ExactStreamInfo(
            null,
            "FLAC",
            96000,
            24,
            2,
            null,
            "player.log",
            "https://lgf.audio.tidal.com/mediatracks/example/0.flac?token=abc",
            new DateTimeOffset(2026, 5, 14, 18, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 5, 14, 18, 0, 0, TimeSpan.Zero));

        var result = ExactStreamFormatter.Format(info, ExactStreamFormatMode.Compact);

        Assert.Equal("FLAC · 24-bit · 96.0 kHz", result);
    }

    [Fact]
    public void FormatDetailed_ReturnsDetailedDisplayText()
    {
        var info = new ExactStreamInfo(
            null,
            "FLAC",
            96000,
            24,
            2,
            null,
            "player.log",
            "https://lgf.audio.tidal.com/mediatracks/example/0.flac?token=abc",
            new DateTimeOffset(2026, 5, 14, 18, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 5, 14, 18, 0, 0, TimeSpan.Zero));

        var result = ExactStreamFormatter.Format(info, ExactStreamFormatMode.Detailed);

        Assert.Equal("Codec: FLAC | Depth: 24-bit | Rate: 96,000 Hz | Channels: 2", result);
    }

    [Fact]
    public void Format_ReturnsNull_WhenNoMeaningfulFieldsExist()
    {
        var info = new ExactStreamInfo(
            null,
            null,
            null,
            null,
            null,
            null,
            "player.log",
            null,
            new DateTimeOffset(2026, 5, 14, 18, 0, 0, TimeSpan.Zero),
            null);

        var result = ExactStreamFormatter.Format(info, ExactStreamFormatMode.Compact);

        Assert.Null(result);
    }
}
