public sealed class CompositeArtworkUrlResolver : IArtworkUrlResolver
{
    private readonly AppOptions _options;
    private readonly IArtworkUrlResolver _primaryResolver;
    private readonly IArtworkUrlResolver? _appleAnimatedResolver;

    public CompositeArtworkUrlResolver(
        AppOptions options,
        IArtworkUrlResolver primaryResolver,
        IArtworkUrlResolver? appleAnimatedResolver = null)
    {
        _options = options;
        _primaryResolver = primaryResolver;
        _appleAnimatedResolver = appleAnimatedResolver;
    }

    public async Task<ResolvedCatalogMetadata> ResolveMetadataAsync(NowPlayingSnapshot snapshot, CancellationToken cancellationToken = default)
        => await ResolveMetadataAsync(snapshot, _ => { }, cancellationToken);

    public async Task<ResolvedCatalogMetadata> ResolveMetadataAsync(
        NowPlayingSnapshot snapshot,
        Action<ResolvedCatalogMetadata> onStaticArtwork,
        CancellationToken cancellationToken = default)
    {
        ResolvedCatalogMetadata primary;
        using (ArtworkLatencyTrace.Current.Value?.Measure("tidalCatalog"))
            primary = await _primaryResolver.ResolveMetadataAsync(snapshot, cancellationToken);
        onStaticArtwork(primary);
        if (!ShouldTryAppleAnimatedArtwork())
        {
            return primary;
        }

        if (_appleAnimatedResolver is null)
        {
            return primary;
        }

        ResolvedCatalogMetadata appleAnimated;
        try
        {
            var appleSnapshot = EnrichSnapshotForAppleAnimatedArtwork(snapshot, primary);
            appleAnimated = await _appleAnimatedResolver.ResolveMetadataAsync(appleSnapshot, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Artwork Resolver] Apple animated artwork fallback failed: {ex.GetType().Name}");
            return primary;
        }

        if (string.IsNullOrWhiteSpace(appleAnimated.ArtworkUrl))
        {
            return primary;
        }

        return primary with
        {
            ArtworkUrl = appleAnimated.ArtworkUrl,
            ArtworkSource = appleAnimated.ArtworkSource,
            MatchedAlbumId = appleAnimated.MatchedAlbumId
        };
    }

    private bool ShouldTryAppleAnimatedArtwork()
    {
        return _options.EnableExternalArtworkUrls
               && _options.EnableAppleAnimatedArtwork
               && _options.ArtworkMode == ArtworkMode.AppleAnimatedExperimental;
    }

    private static NowPlayingSnapshot EnrichSnapshotForAppleAnimatedArtwork(
        NowPlayingSnapshot snapshot,
        ResolvedCatalogMetadata primary)
    {
        return snapshot with
        {
            AlbumTitle = string.IsNullOrWhiteSpace(snapshot.AlbumTitle)
                ? primary.AlbumTitle
                : snapshot.AlbumTitle,
            ArtistName = string.IsNullOrWhiteSpace(primary.ArtistName)
                ? snapshot.ArtistName
                : primary.ArtistName
        };
    }
}
