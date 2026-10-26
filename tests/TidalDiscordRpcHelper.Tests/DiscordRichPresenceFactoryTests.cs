using DiscordRPC;

namespace TidalDiscordRpcHelper.Tests;

public sealed class DiscordRichPresenceFactoryTests
{
    [Fact]
    public void Build_UsesConfiguredStaticAssetKey_AndConfiguredStaticText_WhenStaticLogoMode()
    {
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
            @"Artwork\cover.bin");

        var richPresence = DiscordRichPresenceFactory.Build(payload, new AppOptions
        {
            AlbumDisplayMode = AlbumDisplayMode.Hidden,
            StaticLargeImageKey = "tidal_logo",
            StaticLargeImageText = "TIDAL"
        });

        Assert.NotNull(richPresence.Assets);
        Assert.Equal("tidal_logo", richPresence.Assets.LargeImageKey);
        Assert.Equal("TIDAL", richPresence.Assets.LargeImageText);
        Assert.Null(richPresence.Assets.SmallImageKey);
        Assert.Equal(StatusDisplayType.State, richPresence.StatusDisplay);
        Assert.Equal("Track", richPresence.Details);
        Assert.Equal("Artist", richPresence.State);
    }

    [Fact]
    public void Build_UsesConfiguredStaticText_WhenAlbumIsMissing()
    {
        var payload = new PresencePayload(
            "Track",
            "Artist",
            null,
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromMinutes(3),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 13, 14, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 5, 13, 13, 59, 50, TimeSpan.Zero),
            new DateTimeOffset(2026, 5, 13, 14, 2, 50, TimeSpan.Zero),
            null);

        var richPresence = DiscordRichPresenceFactory.Build(payload, new AppOptions
        {
            AlbumDisplayMode = AlbumDisplayMode.Hidden,
            StaticLargeImageKey = "tidal_logo",
            StaticLargeImageText = "TIDAL"
        });

        Assert.NotNull(richPresence.Assets);
        Assert.Equal("tidal_logo", richPresence.Assets.LargeImageKey);
        Assert.Equal("TIDAL", richPresence.Assets.LargeImageText);
        Assert.Equal("Artist", richPresence.State);
    }

    [Fact]
    public void Build_UsesExternalArtworkUrl_WhenEnabledAndValid()
    {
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
            null,
            "https://resources.tidal.com/images/abc/640x640.jpg");

        var richPresence = DiscordRichPresenceFactory.Build(payload, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            AlbumDisplayMode = AlbumDisplayMode.AssetHoverHint,
            StaticLargeImageKey = "tidal_logo",
            StaticLargeImageText = "TIDAL"
        });

        Assert.NotNull(richPresence.Assets);
        Assert.Equal("https://resources.tidal.com/images/abc/640x640.jpg", richPresence.Assets.LargeImageKey);
        Assert.Equal("Album", richPresence.Assets.LargeImageText);
        Assert.Equal("Artist", richPresence.State);
    }

    [Fact]
    public void Build_UsesNoLargeImage_WhenExternalArtworkUrlIsInvalid()
    {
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
            null,
            "file:///artwork/cover.jpg");

        var richPresence = DiscordRichPresenceFactory.Build(payload, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            AlbumDisplayMode = AlbumDisplayMode.AssetHoverHint,
            StaticLargeImageKey = "tidal_logo",
            StaticLargeImageText = "TIDAL"
        });

        Assert.NotNull(richPresence.Assets);
        Assert.Null(richPresence.Assets.LargeImageKey);
        Assert.Null(richPresence.Assets.LargeImageText);
        Assert.Equal("Artist", richPresence.State);
    }

    [Fact]
    public void Build_UsesStaticText_WhenStaticLogoModeIsExplicitlySelected()
    {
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
            null,
            "https://resources.tidal.com/images/abc/640x640.jpg");

        var richPresence = DiscordRichPresenceFactory.Build(payload, new AppOptions
        {
            EnableExternalArtworkUrls = false,
            ArtworkMode = ArtworkMode.StaticLogo,
            AlbumDisplayMode = AlbumDisplayMode.Hidden,
            StaticLargeImageKey = "tidal_logo",
            StaticLargeImageText = "TIDAL"
        });

        Assert.NotNull(richPresence.Assets);
        Assert.Equal("tidal_logo", richPresence.Assets.LargeImageKey);
        Assert.Equal("TIDAL", richPresence.Assets.LargeImageText);
    }

    [Fact]
    public void Build_UsesVisibleLineMode_WhenConfigured()
    {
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
            null,
            "https://resources.tidal.com/images/abc/640x640.jpg");

        var richPresence = DiscordRichPresenceFactory.Build(payload, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            AlbumDisplayMode = AlbumDisplayMode.VisibleLine,
            StaticLargeImageKey = "tidal_logo",
            StaticLargeImageText = "TIDAL"
        });

        Assert.Equal("Artist", richPresence.State);
        Assert.Equal("Album", richPresence.Assets!.LargeImageText);
    }

    [Fact]
    public void Build_HidesAlbumCompletely_WhenHiddenModeIsConfigured()
    {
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
            null,
            "https://resources.tidal.com/images/abc/640x640.jpg");

        var richPresence = DiscordRichPresenceFactory.Build(payload, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            AlbumDisplayMode = AlbumDisplayMode.Hidden,
            StaticLargeImageKey = "tidal_logo",
            StaticLargeImageText = "TIDAL"
        });

        Assert.Equal("Artist", richPresence.State);
        Assert.Null(richPresence.Assets!.LargeImageText);
    }

    [Fact]
    public void Build_UsesExactStreamAsLargeImageText_WhenDiscordDisplayIsEnabled()
    {
        var payload = new PresencePayload(
            "Track",
            "Artist",
            null,
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromMinutes(3),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 13, 14, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 5, 13, 13, 59, 50, TimeSpan.Zero),
            new DateTimeOffset(2026, 5, 13, 14, 2, 50, TimeSpan.Zero),
            null,
            "https://resources.tidal.com/images/abc/640x640.jpg",
            "FLAC · 24-bit · 96.0 kHz");

        var richPresence = DiscordRichPresenceFactory.Build(payload, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            AlbumDisplayMode = AlbumDisplayMode.Hidden,
            ExactStreamDisplayMode = ExactStreamDisplayMode.DiscordOnly
        });

        Assert.Equal("Artist", richPresence.State);
        Assert.Equal("FLAC · 24-bit · 96.0 kHz", richPresence.Assets!.LargeImageText);
    }

    [Fact]
    public void Build_PrefersExactStreamOverStaticLargeImageText_WhenDiscordDisplayIsEnabled()
    {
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
            null,
            null,
            "FLAC · 24-bit · 44.1 kHz");

        var richPresence = DiscordRichPresenceFactory.Build(payload, new AppOptions
        {
            ArtworkMode = ArtworkMode.StaticLogo,
            StaticLargeImageKey = "tidal_logo",
            StaticLargeImageText = "TIDAL",
            ExactStreamDisplayMode = ExactStreamDisplayMode.Both
        });

        Assert.Equal("Artist", richPresence.State);
        Assert.Equal("tidal_logo", richPresence.Assets!.LargeImageKey);
        Assert.Equal("FLAC · 24-bit · 44.1 kHz", richPresence.Assets.LargeImageText);
    }

    [Fact]
    public void Build_UsesClickableTrackAndArtistUrls_WithoutButtons()
    {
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
            null,
            "https://resources.tidal.com/images/abc/640x640.jpg",
            null,
            "https://tidal.com/browse/track/123",
            "https://tidal.com/browse/artist/456");

        var richPresence = DiscordRichPresenceFactory.Build(payload, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl
        });

        Assert.Equal("https://tidal.com/browse/track/123", richPresence.DetailsUrl);
        Assert.Equal("https://tidal.com/browse/artist/456", richPresence.StateUrl);
        Assert.Null(richPresence.Buttons);
    }
}
