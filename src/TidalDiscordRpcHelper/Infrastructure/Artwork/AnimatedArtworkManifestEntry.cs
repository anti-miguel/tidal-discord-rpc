public sealed record AnimatedArtworkManifestEntry(
    string ArtworkId,
    string VariantKey,
    string ObjectKey,
    string PublicUrl,
    DateTimeOffset UpdatedAtUtc);
