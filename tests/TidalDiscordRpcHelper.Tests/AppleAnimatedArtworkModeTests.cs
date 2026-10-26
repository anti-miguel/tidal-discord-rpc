using Microsoft.Extensions.Configuration;

namespace TidalDiscordRpcHelper.Tests;

public sealed class AppleAnimatedArtworkModeTests
{
    [Fact]
    public void Load_BindsAppleAnimatedArtworkSettings_WhenConfigured()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["App:AcceptedTidalAppIds:0"] = " com.squirrel.TIDAL.TIDAL ",
                ["App:RejectedAppIds:0"] = " chrome.exe ",
                ["App:EnableExternalArtworkUrls"] = "true",
                ["App:EnableAppleAnimatedArtwork"] = "true",
                ["App:ArtworkMode"] = "AppleAnimatedExperimental"
            })
            .Build();

        var options = AppOptions.Load(configuration);

        Assert.True(options.EnableExternalArtworkUrls);
        Assert.True(options.EnableAppleAnimatedArtwork);
        Assert.Equal(ArtworkMode.AppleAnimatedExperimental, options.ArtworkMode);
    }

    [Fact]
    public void Build_UsesAnimatedExternalArtworkUrl_WhenAppleAnimatedModeIsSelected()
    {
        var payload = new PresencePayload(
            "Track",
            "Artist",
            "Album",
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromMinutes(3),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 16, 12, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 5, 16, 11, 59, 50, TimeSpan.Zero),
            new DateTimeOffset(2026, 5, 16, 12, 2, 50, TimeSpan.Zero),
            null,
            "https://example.trycloudflare.com/artwork/apple-animated.webp");

        var richPresence = DiscordRichPresenceFactory.Build(payload, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            EnableAppleAnimatedArtwork = true,
            ArtworkMode = ArtworkMode.AppleAnimatedExperimental,
            AlbumDisplayMode = AlbumDisplayMode.Hidden
        });

        Assert.Equal("https://example.trycloudflare.com/artwork/apple-animated.webp", richPresence.Assets!.LargeImageKey);
    }
}
