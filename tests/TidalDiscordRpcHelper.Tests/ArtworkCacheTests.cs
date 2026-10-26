using System.Text;

namespace TidalDiscordRpcHelper.Tests;

public sealed class ArtworkCacheTests
{
    [Fact]
    public async Task TryCacheAsync_ReturnsSamePath_ForSameImageBytes()
    {
        using var tempDirectory = new TemporaryDirectory();
        var warnings = new List<string>();
        var artworkCache = new ArtworkCache(tempDirectory.Path, warnings.Add);
        var imageBytes = Encoding.UTF8.GetBytes("same-image");

        var firstPath = await artworkCache.TryCacheAsync(
            _ => Task.FromResult<Stream?>(new MemoryStream(imageBytes, writable: false)),
            CancellationToken.None);
        var secondPath = await artworkCache.TryCacheAsync(
            _ => Task.FromResult<Stream?>(new MemoryStream(imageBytes, writable: false)),
            CancellationToken.None);

        Assert.NotNull(firstPath);
        Assert.Equal(firstPath, secondPath);
        Assert.True(File.Exists(firstPath));
        Assert.Empty(warnings);
    }

    [Fact]
    public async Task TryCacheAsync_ReturnsNull_WhenThumbnailIsMissing()
    {
        using var tempDirectory = new TemporaryDirectory();
        var warnings = new List<string>();
        var artworkCache = new ArtworkCache(tempDirectory.Path, warnings.Add);

        var cachedPath = await artworkCache.TryCacheAsync(
            _ => Task.FromResult<Stream?>(null),
            CancellationToken.None);

        Assert.Null(cachedPath);
        Assert.Empty(warnings);
    }

    [Fact]
    public async Task TryCacheAsync_LogsWarningAndReturnsNull_WhenThumbnailIsUnreadable()
    {
        using var tempDirectory = new TemporaryDirectory();
        var warnings = new List<string>();
        var artworkCache = new ArtworkCache(tempDirectory.Path, warnings.Add);

        var cachedPath = await artworkCache.TryCacheAsync(
            _ => throw new InvalidOperationException("thumbnail read failed"),
            CancellationToken.None);

        Assert.Null(cachedPath);
        Assert.Contains(warnings, warning => warning.Contains("thumbnail", StringComparison.OrdinalIgnoreCase));
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "TidalDiscordRpcHelper.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }
}
