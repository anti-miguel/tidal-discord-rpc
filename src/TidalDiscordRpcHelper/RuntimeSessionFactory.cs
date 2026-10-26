internal static class RuntimeSessionFactory
{
    public static IHelperRuntimeSession Create(AppOptions options, AppRuntimeStateStore stateStore)
    {
        var artworkCache = new ArtworkCache(
            AppPaths.GetArtworkCacheDirectory(),
            message => Console.WriteLine($"[Artwork Warning] {message}"));

        var ownedResources = new List<IDisposable>();
        try
        {
            var artworkUrlResolver = CreateArtworkUrlResolver(options, ownedResources);

            IDiscordPresencePublisher presencePublisher = options.DryRun
                ? new ConsolePresencePublisher(options)
                : new DiscordRpcPresencePublisher(options.DiscordClientId, options);

            var coordinator = new AppCoordinator(
                options,
                new GsmtcSessionObserver(
                    artworkCache,
                    message => Console.WriteLine($"[GSMTC Warning] {message}")),
                new TidalSessionMatcher(options),
                new SnapshotStabilizer(options),
                artworkUrlResolver,
                presencePublisher,
                stateStore,
                options.EnableExactStreamProbe
                    ? new ExactStreamLogTailProbe(
                        options.ExactStreamLogPath,
                        new ExactStreamLogParser(),
                        message => Console.WriteLine($"[Exact Stream Warning] {message}"))
                    : null,
                options.EnableExactStreamProbe
                    ? new ExactStreamCorrelator(
                        options.ExactStreamRequireFreshCorrelation,
                        TimeSpan.FromSeconds(options.ExactStreamFreshnessSeconds))
                    : null);

            return new HelperRuntimeSession(options, coordinator, presencePublisher, ownedResources.ToArray());
        }
        catch
        {
            foreach (var resource in ownedResources.AsEnumerable().Reverse())
            {
                try { resource.Dispose(); }
                catch (Exception ex) { Console.WriteLine($"[Cleanup Error] {ex.GetType().Name}"); }
            }
            throw;
        }
    }

    private static IArtworkUrlResolver CreateArtworkUrlResolver(AppOptions options, ICollection<IDisposable> ownedResources)
    {
        IArtworkUrlResolver primaryResolver;
        if (string.IsNullOrWhiteSpace(options.TidalClientId) || string.IsNullOrWhiteSpace(options.TidalClientSecret))
        {
            Console.WriteLine("[Artwork Resolver] TIDAL client credentials are missing. Official track, artist, album, and artwork metadata resolution is disabled.");
            primaryResolver = NullArtworkUrlResolver.Instance;
        }
        else
        {
            var tidalArtworkHttpClient = new HttpClient();
            ownedResources.Add(tidalArtworkHttpClient);
            primaryResolver = new TidalCatalogArtworkUrlResolver(tidalArtworkHttpClient, options);
        }

        if (!options.EnableAppleAnimatedArtwork)
        {
            return primaryResolver;
        }

        var animatedArtworkPublisher = AnimatedArtworkPublisherFactory.Create(options, ownedResources);

        var appleArtworkHttpClient = new HttpClient();
        ownedResources.Add(appleArtworkHttpClient);

        var appleAnimatedResolver = new AppleAnimatedArtworkUrlResolver(appleArtworkHttpClient, options, animatedArtworkPublisher);
        return new CompositeArtworkUrlResolver(options, primaryResolver, appleAnimatedResolver);
    }
}
