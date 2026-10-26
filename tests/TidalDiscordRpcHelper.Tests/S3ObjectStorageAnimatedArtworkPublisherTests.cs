namespace TidalDiscordRpcHelper.Tests;

public sealed class S3ObjectStorageAnimatedArtworkPublisherTests
{
    [Fact]
    public async Task PublishSquareArtworkAsync_ReusesManifestUrl_AndSkipsSecondUpload()
    {
        var tempDirectory = Directory.CreateTempSubdirectory();
        try
        {
            var options = new AppOptions
            {
                ObjectStorageEndpoint = "https://abc123.r2.cloudflarestorage.com",
                ObjectStorageRegion = "auto",
                ObjectStorageBucket = "tidal-rpc-artwork",
                ObjectStorageAccessKeyId = "key-id",
                ObjectStorageSecretAccessKey = "secret-key",
                ObjectStoragePublicBaseUrl = "https://cdn.example.com/tidal",
                ObjectStoragePrefix = "animated-artwork",
                AnimatedArtworkOutputFormat = AnimatedArtworkOutputFormat.Gif,
                AnimatedArtworkClipSeconds = 0
            }.Normalize();

            var manifestPath = Path.Combine(tempDirectory.FullName, "animated-artwork-manifest.json");
            var outputDirectory = Path.Combine(tempDirectory.FullName, "animated");
            Directory.CreateDirectory(outputDirectory);

            var expectedFileName = AnimatedArtworkConverter.BuildCacheFileName(
                "apple-album-123",
                options.AnimatedArtworkOutputFormat,
                options.AnimatedArtworkClipSeconds);
            var existingOutputPath = Path.Combine(outputDirectory, expectedFileName);
            await File.WriteAllBytesAsync(existingOutputPath, [1, 2, 3, 4]);

            var uploader = new RecordingAnimatedArtworkObjectStorageClient();
            var store = new AnimatedArtworkManifestStore(manifestPath);
            var publisher = new S3ObjectStorageAnimatedArtworkPublisher(options, uploader, store, outputDirectory);

            var trace = new ArtworkLatencyTrace();
            var previousTrace = ArtworkLatencyTrace.Current.Value;
            ArtworkLatencyTrace.Current.Value = trace;
            string? firstUrl;
            string? secondUrl;
            try
            {
                firstUrl = await publisher.PublishSquareArtworkAsync("https://example.com/playlist.m3u8", "apple-album-123", CancellationToken.None);
                secondUrl = await publisher.PublishSquareArtworkAsync("https://example.com/other-playlist.m3u8", "apple-album-123", CancellationToken.None);
            }
            finally
            {
                ArtworkLatencyTrace.Current.Value = previousTrace;
            }
            var breakdown = trace.Complete();
            Assert.Contains("cache=convertedFile", breakdown);
            Assert.Contains("cache=manifest", breakdown);
            Assert.Contains("upload@", breakdown);
            Assert.DoesNotContain("ffmpeg@", breakdown);

            Assert.Equal("https://cdn.example.com/tidal/animated-artwork/apple-album-123--v4--gif--full.gif", firstUrl);
            Assert.Equal(firstUrl, secondUrl);
            Assert.Equal(1, uploader.UploadCount);
        }
        finally
        {
            tempDirectory.Delete(recursive: true);
        }
    }

    private sealed class RecordingAnimatedArtworkObjectStorageClient : IAnimatedArtworkObjectStorageClient
    {
        public int UploadCount { get; private set; }

        public Task UploadAsync(string bucketName, string objectKey, string filePath, string contentType, CancellationToken cancellationToken)
        {
            UploadCount++;
            return Task.CompletedTask;
        }
    }
}
