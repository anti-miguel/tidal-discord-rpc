public interface IArtworkUrlResolver
{
    Task<ResolvedCatalogMetadata> ResolveMetadataAsync(NowPlayingSnapshot snapshot, CancellationToken cancellationToken = default);

    Task<ResolvedCatalogMetadata> ResolveMetadataAsync(
        NowPlayingSnapshot snapshot,
        Action<ResolvedCatalogMetadata> onStaticArtwork,
        CancellationToken cancellationToken = default)
        => ResolveMetadataAsync(snapshot, cancellationToken);

    async Task<string?> ResolveAsync(NowPlayingSnapshot snapshot, CancellationToken cancellationToken = default)
        => (await ResolveMetadataAsync(snapshot, cancellationToken)).ArtworkUrl;
}
