public sealed record ResolvedCatalogMetadata(
    string? ArtworkUrl,
    string? AlbumTitle,
    string? ArtistName,
    string? TrackUrl = null,
    string? ArtistUrl = null,
    string? ArtworkSource = null,
    string? MatchedAlbumId = null);
