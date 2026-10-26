namespace TidalDiscordRpcHelper.Tests;

public sealed class AnimatedArtworkPublisherFactoryTests
{
    [Fact]
    public void Create_UsesObjectStoragePublisher_WhenRequiredConfigIsPresent()
    {
        var disposables = new List<IDisposable>();
        var publisher = AnimatedArtworkPublisherFactory.Create(new AppOptions
        {
            ObjectStorageEndpoint = "https://abc123.r2.cloudflarestorage.com",
            ObjectStorageRegion = "auto",
            ObjectStorageBucket = "tidal-rpc-artwork",
            ObjectStorageAccessKeyId = "key-id",
            ObjectStorageSecretAccessKey = "secret-key",
            ObjectStoragePublicBaseUrl = "https://cdn.example.com/tidal"
        }, disposables);

        Assert.IsType<S3ObjectStorageAnimatedArtworkPublisher>(publisher);
        Assert.Single(disposables);
    }

    [Fact]
    public void Create_UsesQuickTunnelPublisher_OnlyWhenDevFallbackIsEnabled()
    {
        var disposables = new List<IDisposable>();
        var publisher = AnimatedArtworkPublisherFactory.Create(new AppOptions
        {
            EnableCloudflaredAnimatedArtworkDevFallback = true
        }, disposables);

        Assert.IsType<AnimatedArtworkHost>(publisher);
        Assert.Single(disposables);
    }

    [Fact]
    public void Create_UsesNullPublisher_WhenObjectStorageIsMissing_AndDevFallbackIsDisabled()
    {
        var disposables = new List<IDisposable>();
        var publisher = AnimatedArtworkPublisherFactory.Create(new AppOptions(), disposables);

        Assert.IsType<NullAnimatedArtworkPublisher>(publisher);
        Assert.Empty(disposables);
    }
}
