using System.Text.Json;

namespace TidalDiscordRpcHelper.Tests;

public sealed class AnimatedArtworkManifestStoreTests
{
    [Fact]
    public void SaveAndLoad_RoundTripsManifestEntry_ByArtworkIdAndVariant()
    {
        var tempDirectory = Directory.CreateTempSubdirectory();
        try
        {
            var manifestPath = Path.Combine(tempDirectory.FullName, "animated-artwork-manifest.json");
            var store = new AnimatedArtworkManifestStore(manifestPath);

            store.Save(new AnimatedArtworkManifestEntry(
                "apple-album-123",
                "v2--gif--full",
                "animated-artwork/apple-album-123--v2--gif--full.gif",
                "https://cdn.example.com/animated-artwork/apple-album-123--v2--gif--full.gif",
                DateTimeOffset.Parse("2026-05-17T15:00:00+00:00")));

            var loaded = store.TryGet("apple-album-123", "v2--gif--full");

            Assert.NotNull(loaded);
            Assert.Equal("apple-album-123", loaded!.ArtworkId);
            Assert.Equal("https://cdn.example.com/animated-artwork/apple-album-123--v2--gif--full.gif", loaded.PublicUrl);

            using var document = JsonDocument.Parse(File.ReadAllText(manifestPath));
            var entry = document.RootElement.GetProperty("entries").GetProperty("apple-album-123");
            Assert.Equal("v2--gif--full", entry.GetProperty("variantKey").GetString());
        }
        finally
        {
            tempDirectory.Delete(recursive: true);
        }
    }
}
