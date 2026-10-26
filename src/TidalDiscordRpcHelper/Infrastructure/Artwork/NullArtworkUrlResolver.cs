public sealed class NullArtworkUrlResolver : IArtworkUrlResolver
{
    public static NullArtworkUrlResolver Instance { get; } = new();

    private NullArtworkUrlResolver()
    {
    }

    public Task<ResolvedCatalogMetadata> ResolveMetadataAsync(NowPlayingSnapshot snapshot, CancellationToken cancellationToken = default)
        => Task.FromResult(new ResolvedCatalogMetadata(null, null, null));

    public async Task<string?> ResolveAsync(NowPlayingSnapshot snapshot, CancellationToken cancellationToken = default)
        => (await ResolveMetadataAsync(snapshot, cancellationToken)).ArtworkUrl;
}
