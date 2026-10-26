namespace TidalDiscordRpcHelper.Tests;

public sealed class ConsolePresencePublisherTests
{
    [Fact]
    public async Task PublishAsync_PrintsArtworkStatusAndCachedPath()
    {
        var publisher = new ConsolePresencePublisher(new AppOptions
        {
            DryRun = true,
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl
        });
        var payload = new PresencePayload(
            "Track",
            "Artist",
            "Album",
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromMinutes(3),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 13, 14, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 5, 13, 13, 59, 50, TimeSpan.Zero),
            new DateTimeOffset(2026, 5, 13, 14, 2, 50, TimeSpan.Zero),
            @"Artwork\cover.bin",
            "https://resources.tidal.com/images/abc/640x640.jpg");

        using var writer = new StringWriter();
        var originalWriter = Console.Out;
        Console.SetOut(writer);
        try
        {
            await publisher.PublishAsync(payload, CancellationToken.None);
        }
        finally
        {
            Console.SetOut(originalWriter);
        }

        var output = writer.ToString();
        Assert.Contains("artwork=found", output, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(payload.ArtworkLocalPath!, output, StringComparison.Ordinal);
        Assert.Contains("artworkUrl='https://resources.tidal.com/images/abc/640x640.jpg'", output, StringComparison.Ordinal);
        Assert.Contains("discordArtwork=external-url", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PublishAsync_ReportsNoDiscordArtwork_WhenExternalArtworkUrlIsUnavailable()
    {
        var publisher = new ConsolePresencePublisher(new AppOptions
        {
            DryRun = true,
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl
        });
        var payload = new PresencePayload(
            "Track",
            "Artist",
            "Album",
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromMinutes(3),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 13, 14, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 5, 13, 13, 59, 50, TimeSpan.Zero),
            new DateTimeOffset(2026, 5, 13, 14, 2, 50, TimeSpan.Zero),
            @"Artwork\cover.bin",
            null);

        using var writer = new StringWriter();
        var originalWriter = Console.Out;
        Console.SetOut(writer);
        try
        {
            await publisher.PublishAsync(payload, CancellationToken.None);
        }
        finally
        {
            Console.SetOut(originalWriter);
        }

        var output = writer.ToString();
        Assert.Contains("artwork=found", output, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(payload.ArtworkLocalPath!, output, StringComparison.Ordinal);
        Assert.Contains("artworkUrl='<none>'", output, StringComparison.Ordinal);
        Assert.Contains("discordArtwork=none", output, StringComparison.Ordinal);
    }
}
