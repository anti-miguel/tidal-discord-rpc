public static class AnimatedArtworkPublisherFactory
{
    public static IAnimatedArtworkPublisher Create(AppOptions options, ICollection<IDisposable> ownedResources)
    {
        IAnimatedArtworkPublisher publisher;

        if (options.HasObjectStorageConfiguration)
        {
            publisher = new S3ObjectStorageAnimatedArtworkPublisher(options);
        }
        else if (options.EnableCloudflaredAnimatedArtworkDevFallback)
        {
            publisher = new AnimatedArtworkHost(options);
        }
        else
        {
            publisher = NullAnimatedArtworkPublisher.Instance;
        }

        if (publisher is IDisposable disposable)
        {
            ownedResources.Add(disposable);
        }

        if (publisher is AnimatedArtworkHost host
            && options.EnableAppleAnimatedArtwork
            && options.ArtworkMode == ArtworkMode.AppleAnimatedExperimental)
        {
            _ = Task.Run(() => WarmupAsync(host));
        }

        return publisher;
    }

    private static async Task WarmupAsync(AnimatedArtworkHost host)
    {
        try
        {
            await host.WarmupAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Artwork Warmup] {ex.Message}");
        }
    }
}
