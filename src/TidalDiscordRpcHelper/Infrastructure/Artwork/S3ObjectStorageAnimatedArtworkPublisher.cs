public sealed class S3ObjectStorageAnimatedArtworkPublisher : IAnimatedArtworkPublisher, IDisposable
{
    private readonly SingleFlightAsyncCache<string, string?> _publicationCache = new();
    private readonly IAnimatedArtworkObjectStorageClient _storageClient;
    private readonly AnimatedArtworkManifestStore _manifestStore;
    private readonly string _bucket;
    private readonly string _publicBaseUrl;
    private readonly string _prefix;
    private readonly string _workingDirectory;
    private readonly AnimatedArtworkOutputFormat _outputFormat;
    private readonly int _clipSeconds;
    private readonly string _variantKey;
    private readonly bool _ownsStorageClient;

    public S3ObjectStorageAnimatedArtworkPublisher(AppOptions options)
        : this(
            options,
            new S3AnimatedArtworkObjectStorageClient(options),
            new AnimatedArtworkManifestStore(AppPaths.GetAnimatedArtworkManifestPath()),
            AppPaths.GetAnimatedArtworkObjectStorageDirectory(),
            ownsStorageClient: true)
    {
    }

    public S3ObjectStorageAnimatedArtworkPublisher(
        AppOptions options,
        IAnimatedArtworkObjectStorageClient storageClient,
        AnimatedArtworkManifestStore manifestStore,
        string workingDirectory,
        bool ownsStorageClient = false)
    {
        _storageClient = storageClient;
        _manifestStore = manifestStore;
        _bucket = options.ObjectStorageBucket;
        _publicBaseUrl = options.ObjectStoragePublicBaseUrl;
        _prefix = options.ObjectStoragePrefix;
        _outputFormat = options.AnimatedArtworkOutputFormat;
        _clipSeconds = options.AnimatedArtworkClipSeconds;
        _variantKey = AnimatedArtworkConverter.BuildVariantKey(_outputFormat, _clipSeconds);
        _workingDirectory = workingDirectory;
        _ownsStorageClient = ownsStorageClient;
    }

    public async Task<string?> PublishSquareArtworkAsync(string playlistUrl, string stableKey, CancellationToken cancellationToken)
        => await _publicationCache.RunAsync(
            stableKey,
            () => PublishSquareArtworkCoreAsync(playlistUrl, stableKey, cancellationToken));

    private async Task<string?> PublishSquareArtworkCoreAsync(string playlistUrl, string stableKey, CancellationToken cancellationToken)
    {
        if (_manifestStore.TryGet(stableKey, _variantKey) is { } cachedEntry
            && ExternalArtworkUrlPolicy.IsAllowedExternalArtworkUrl(cachedEntry.PublicUrl))
        {
            ArtworkLatencyTrace.Current.Value?.CacheHit("manifest");
            return cachedEntry.PublicUrl;
        }

        Directory.CreateDirectory(_workingDirectory);

        var safeFileName = AnimatedArtworkConverter.BuildCacheFileName(stableKey, _outputFormat, _clipSeconds);
        var outputPath = Path.Combine(_workingDirectory, safeFileName);
        var objectKey = BuildObjectKey(safeFileName);

        if (!File.Exists(outputPath))
        {
            await AnimatedArtworkConverter.ConvertPlaylistAsync(playlistUrl, outputPath, _outputFormat, _clipSeconds, cancellationToken);
        }
        else
        {
            ArtworkLatencyTrace.Current.Value?.CacheHit("convertedFile");
        }

        using (ArtworkLatencyTrace.Current.Value?.Measure("upload"))
            await _storageClient.UploadAsync(
                _bucket,
                objectKey,
                outputPath,
                AnimatedArtworkConverter.GetContentType(_outputFormat),
                cancellationToken);

        var publicUrl = BuildPublicUrl(objectKey);
        _manifestStore.Save(new AnimatedArtworkManifestEntry(
            stableKey,
            _variantKey,
            objectKey,
            publicUrl,
            DateTimeOffset.UtcNow));

        return publicUrl;
    }

    public void Dispose()
    {
        if (_ownsStorageClient && _storageClient is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }

    private string BuildObjectKey(string fileName)
    {
        return string.IsNullOrWhiteSpace(_prefix)
            ? fileName
            : $"{_prefix}/{fileName}";
    }

    private string BuildPublicUrl(string objectKey)
    {
        var encodedSegments = objectKey
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(Uri.EscapeDataString);

        return $"{_publicBaseUrl}/{string.Join("/", encodedSegments)}";
    }
}
