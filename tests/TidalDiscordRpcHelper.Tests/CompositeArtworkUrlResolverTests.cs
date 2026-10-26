namespace TidalDiscordRpcHelper.Tests;

public sealed class CompositeArtworkUrlResolverTests
{
    [Theory]
    [InlineData(ArtworkMode.StaticLogo)]
    [InlineData(ArtworkMode.StaticCover)]
    [InlineData(ArtworkMode.TidalAnimatedExperimental)]
    public async Task StaticProgress_PreservesPrimaryModes_WithoutCallingApple(ArtworkMode mode)
    {
        var primary = new ResolvedCatalogMetadata("https://cdn.example.com/static.jpg", "Album", "Artist");
        var apple = new CapturingResolver(new ResolvedCatalogMetadata("https://cdn.example.com/animated.gif", null, null));
        var resolver = new CompositeArtworkUrlResolver(new AppOptions
        {
            EnableExternalArtworkUrls = true,
            EnableAppleAnimatedArtwork = true,
            ArtworkMode = mode
        }, new FakeResolver(primary), apple);
        ResolvedCatalogMetadata? progress = null;
        var result = await resolver.ResolveMetadataAsync(CreateSnapshot(), value => progress = value);
        Assert.Equal(primary, progress);
        Assert.Equal(primary, result);
        Assert.Null(apple.LastSnapshot);
    }

    [Fact]
    public async Task StaticProgress_RemainsAvailable_WhenAnimationFails()
    {
        var primary = new ResolvedCatalogMetadata("https://cdn.example.com/static.jpg", "Album", "Artist");
        var resolver = new CompositeArtworkUrlResolver(new AppOptions
        {
            EnableExternalArtworkUrls = true,
            EnableAppleAnimatedArtwork = true,
            ArtworkMode = ArtworkMode.AppleAnimatedExperimental
        }, new FakeResolver(primary), new ThrowingResolver());
        ResolvedCatalogMetadata? progress = null;
        var result = await resolver.ResolveMetadataAsync(CreateSnapshot(), value => progress = value);
        Assert.Equal(primary, progress);
        Assert.Equal(primary, result);
    }

    private sealed class ThrowingResolver : IArtworkUrlResolver
    {
        public Task<ResolvedCatalogMetadata> ResolveMetadataAsync(NowPlayingSnapshot snapshot, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Simulated artwork failure.");
    }

    [Fact]
    public async Task ResolveMetadataAsync_UsesAppleAnimatedArtwork_WhenExperimentalModeIsEnabledAndResolved()
    {
        var options = new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.AppleAnimatedExperimental,
            EnableAppleAnimatedArtwork = true
        };

        var tidalResolver = new FakeResolver(new ResolvedCatalogMetadata(
            "https://resources.tidal.com/images/static-cover.jpg",
            "the star factory",
            "fixture artist alpha",
            "https://tidal.com/browse/track/123",
            "https://tidal.com/browse/artist/456",
            "tidal-static"));

        var appleResolver = new FakeResolver(new ResolvedCatalogMetadata(
            "https://example.trycloudflare.com/artwork/apple-animated.webp",
            null,
            null,
            null,
            null,
            "apple-animated-experimental",
            "1733730985"));

        var resolver = new CompositeArtworkUrlResolver(options, tidalResolver, appleResolver);

        var resolution = await resolver.ResolveMetadataAsync(CreateSnapshot());

        Assert.Equal("https://example.trycloudflare.com/artwork/apple-animated.webp", resolution.ArtworkUrl);
        Assert.Equal("the star factory", resolution.AlbumTitle);
        Assert.Equal("fixture artist alpha", resolution.ArtistName);
        Assert.Equal("https://tidal.com/browse/track/123", resolution.TrackUrl);
        Assert.Equal("https://tidal.com/browse/artist/456", resolution.ArtistUrl);
        Assert.Equal("apple-animated-experimental", resolution.ArtworkSource);
        Assert.Equal("1733730985", resolution.MatchedAlbumId);
    }

    [Fact]
    public async Task ResolveMetadataAsync_FallsBackToTidalStaticArtwork_WhenAppleAnimatedArtworkIsUnavailable()
    {
        var options = new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.AppleAnimatedExperimental,
            EnableAppleAnimatedArtwork = true
        };

        var tidalResolver = new FakeResolver(new ResolvedCatalogMetadata(
            "https://resources.tidal.com/images/static-cover.jpg",
            "the star factory",
            "fixture artist alpha",
            "https://tidal.com/browse/track/123",
            "https://tidal.com/browse/artist/456",
            "tidal-static"));

        var appleResolver = new FakeResolver(new ResolvedCatalogMetadata(
            null,
            null,
            null,
            null,
            null,
            "apple-animated-experimental",
            "1733730985"));

        var resolver = new CompositeArtworkUrlResolver(options, tidalResolver, appleResolver);

        var resolution = await resolver.ResolveMetadataAsync(CreateSnapshot());

        Assert.Equal("https://resources.tidal.com/images/static-cover.jpg", resolution.ArtworkUrl);
        Assert.Equal("tidal-static", resolution.ArtworkSource);
        Assert.Null(resolution.MatchedAlbumId);
    }

    [Fact]
    public async Task ResolveMetadataAsync_UsesPrimaryEnrichedAlbumAndArtist_WhenAppleResolverNeedsThem()
    {
        var options = new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.AppleAnimatedExperimental,
            EnableAppleAnimatedArtwork = true
        };

        var tidalResolver = new FakeResolver(new ResolvedCatalogMetadata(
            "https://resources.tidal.com/images/static-cover.jpg",
            "Los Sueños De Nube",
            "Fixture Artist Tau, Fixture Artist Chi",
            "https://tidal.com/browse/track/123",
            "https://tidal.com/browse/artist/456",
            "tidal-static"));

        var appleResolver = new CapturingResolver(new ResolvedCatalogMetadata(
            "https://example.trycloudflare.com/artwork/apple-animated.gif",
            null,
            null,
            null,
            null,
            "apple-animated-experimental",
            "album-1"));

        var resolver = new CompositeArtworkUrlResolver(options, tidalResolver, appleResolver);

        var resolution = await resolver.ResolveMetadataAsync(new NowPlayingSnapshot(
            "Una Lágrima En El Destino",
            "Fixture Artist Tau, Fixture Artist Chi",
            null,
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromMinutes(3),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 16, 12, 0, 0, TimeSpan.Zero)));

        Assert.Equal("https://example.trycloudflare.com/artwork/apple-animated.gif", resolution.ArtworkUrl);
        Assert.NotNull(appleResolver.LastSnapshot);
        Assert.Equal("Los Sueños De Nube", appleResolver.LastSnapshot!.AlbumTitle);
        Assert.Equal("Fixture Artist Tau, Fixture Artist Chi", appleResolver.LastSnapshot.ArtistName);
    }

    private static NowPlayingSnapshot CreateSnapshot()
    {
        return new NowPlayingSnapshot(
            "dragonfly",
            "fixture artist alpha",
            "the star factory",
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromMinutes(2),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 16, 12, 0, 0, TimeSpan.Zero));
    }

    private sealed class FakeResolver : IArtworkUrlResolver
    {
        private readonly ResolvedCatalogMetadata _result;

        public FakeResolver(ResolvedCatalogMetadata result)
        {
            _result = result;
        }

        public Task<ResolvedCatalogMetadata> ResolveMetadataAsync(NowPlayingSnapshot snapshot, CancellationToken cancellationToken = default)
            => Task.FromResult(_result);
    }

    private sealed class CapturingResolver : IArtworkUrlResolver
    {
        private readonly ResolvedCatalogMetadata _result;

        public CapturingResolver(ResolvedCatalogMetadata result)
        {
            _result = result;
        }

        public NowPlayingSnapshot? LastSnapshot { get; private set; }

        public Task<ResolvedCatalogMetadata> ResolveMetadataAsync(NowPlayingSnapshot snapshot, CancellationToken cancellationToken = default)
        {
            LastSnapshot = snapshot;
            return Task.FromResult(_result);
        }
    }
}
