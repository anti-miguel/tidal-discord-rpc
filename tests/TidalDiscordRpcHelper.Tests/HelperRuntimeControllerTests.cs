namespace TidalDiscordRpcHelper.Tests;

public sealed class HelperRuntimeControllerTests
{
    [Fact]
    public async Task StartAsync_CanRetryAfterFactoryFailure()
    {
        var calls = 0;
        using var controller = new HelperRuntimeController(
            () => new AppOptionsLoadResult(new AppOptions(), []),
            (_, _) => { },
            (options, _) => ++calls == 1
                ? throw new InvalidOperationException("Construction failed")
                : new FakeHelperRuntimeSession(options),
            @"fixtures\appsettings.json");

        await controller.StartAsync();
        Assert.False(controller.CurrentState.IsRunning);

        await controller.StartAsync();
        Assert.True(controller.CurrentState.IsRunning);
        await controller.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task StopAsync_ClearsStateAndAllowsRestart_WhenDisposalFails()
    {
        using var controller = new HelperRuntimeController(
            () => new AppOptionsLoadResult(new AppOptions(), []),
            (_, _) => { },
            (_, _) => new FailingCleanupSession(),
            @"fixtures\appsettings.json");

        await controller.StartAsync();
        await controller.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(controller.CurrentState.IsRunning);
        await controller.StartAsync();
        Assert.True(controller.CurrentState.IsRunning);
        await controller.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StartAsync_ReleasesLifecycleLock_WhenRunCompletesSynchronously(bool fail)
    {
        var cleanedUp = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var controller = new HelperRuntimeController(
            () => new AppOptionsLoadResult(new AppOptions(), []),
            (_, _) => { },
            (_, _) => new ImmediateSession(fail, cleanedUp),
            @"fixtures\appsettings.json");

        await controller.StartAsync().WaitAsync(TimeSpan.FromSeconds(5));
        await cleanedUp.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await controller.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(controller.CurrentState.IsRunning);
    }

    [Fact]
    public async Task StartAsync_DoesNotCreateSession_WhenConfigIsInvalid()
    {
        var factoryCalls = 0;
        var controller = new HelperRuntimeController(
            () => new AppOptionsLoadResult(
                null,
                ["DiscordClientId is required when DryRun is false."]),
            (_, _) => { },
            (_, _) =>
            {
                factoryCalls++;
                return new FakeHelperRuntimeSession(new AppOptions());
            },
            @"fixtures\appsettings.json");

        await controller.StartAsync();

        Assert.Equal(0, factoryCalls);
        Assert.False(controller.CurrentState.IsRunning);
        Assert.Equal("Config error", controller.CurrentState.RunningStatus);
    }

    [Fact]
    public async Task ReloadConfigAsync_RestartsRunningSession_WithFreshOptions()
    {
        var loadCount = 0;
        var createdSessions = new List<FakeHelperRuntimeSession>();
        var controller = new HelperRuntimeController(
            () =>
            {
                loadCount++;
                return new AppOptionsLoadResult(
                    new AppOptions
                    {
                        DryRun = loadCount == 1,
                        AcceptedTidalAppIds = ["com.squirrel.tidal.tidal"],
                        RejectedAppIds = ["chrome.exe"],
                        DiscordClientId = loadCount == 1 ? string.Empty : "discord-client-id"
                    },
                    []);
            },
            (_, _) => { },
            (options, _) =>
            {
                var session = new FakeHelperRuntimeSession(options);
                createdSessions.Add(session);
                return session;
            },
            @"fixtures\appsettings.json");

        await controller.StartAsync();
        await controller.ReloadConfigAsync();

        Assert.Equal(2, createdSessions.Count);
        Assert.True(createdSessions[0].StopRequested);
        Assert.True(controller.CurrentState.IsRunning);
        Assert.Equal("Live", controller.CurrentState.ModeIndicator);
    }

    [Fact]
    public async Task UpdateRuntimeMenuSettingsAsync_SavesUpdatedOptions_AndReloadsThem()
    {
        var savedOptions = new List<AppOptions>();
        var currentOptions = new AppOptions
        {
            DryRun = false,
            EnableTimestamps = true,
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            AlbumDisplayMode = AlbumDisplayMode.Hidden,
            EnableExactStreamProbe = true,
            ExactStreamDisplayMode = ExactStreamDisplayMode.TrayOnly,
            ExactStreamFormatMode = ExactStreamFormatMode.Compact,
            AcceptedTidalAppIds = ["com.squirrel.tidal.tidal"],
            RejectedAppIds = ["chrome.exe"],
            DiscordClientId = "discord-app-id",
            TidalClientId = "tidal-client",
            TidalClientSecret = "tidal-secret",
            TidalCountryCode = "ES"
        };

        var controller = new HelperRuntimeController(
            () => new AppOptionsLoadResult(currentOptions, []),
            (_, options) =>
            {
                savedOptions.Add(options);
                currentOptions = options;
            },
            (_, _) => new FakeHelperRuntimeSession(new AppOptions()),
            @"fixtures\appsettings.json");

        await controller.UpdateRuntimeMenuSettingsAsync(
            dryRun: true,
            enableTimestamps: false,
            enableExternalArtworkUrls: false,
            artworkMode: ArtworkMode.StaticLogo,
            albumDisplayMode: AlbumDisplayMode.VisibleLine,
            enableExactStreamProbe: false,
            exactStreamDisplayMode: ExactStreamDisplayMode.Both,
            exactStreamFormatMode: ExactStreamFormatMode.Detailed);

        var saved = Assert.Single(savedOptions);
        Assert.True(saved.DryRun);
        Assert.False(saved.EnableTimestamps);
        Assert.False(saved.EnableExternalArtworkUrls);
        Assert.Equal(ArtworkMode.StaticLogo, saved.ArtworkMode);
        Assert.Equal(AlbumDisplayMode.VisibleLine, saved.AlbumDisplayMode);
        Assert.False(saved.EnableExactStreamProbe);
        Assert.Equal(ExactStreamDisplayMode.Both, saved.ExactStreamDisplayMode);
        Assert.Equal(ExactStreamFormatMode.Detailed, saved.ExactStreamFormatMode);
        Assert.Equal("tidal-client", saved.TidalClientId);
    }

    private sealed class FakeHelperRuntimeSession : IHelperRuntimeSession
    {
        private readonly TaskCompletionSource _stopCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public FakeHelperRuntimeSession(AppOptions options)
        {
            Options = options;
        }

        public AppOptions Options { get; }

        public bool StopRequested { get; private set; }

        public async Task RunAsync(CancellationToken cancellationToken)
        {
            using var registration = cancellationToken.Register(() =>
            {
                StopRequested = true;
                _stopCompletionSource.TrySetResult();
            });

            await _stopCompletionSource.Task;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class ImmediateSession(bool fail, TaskCompletionSource cleanedUp) : IHelperRuntimeSession
    {
        public AppOptions Options { get; } = new();

        public Task RunAsync(CancellationToken cancellationToken)
            => fail ? throw new InvalidOperationException("Run failed") : Task.CompletedTask;

        public ValueTask DisposeAsync()
        {
            cleanedUp.TrySetResult();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FailingCleanupSession : IHelperRuntimeSession
    {
        public AppOptions Options { get; } = new();

        public Task RunAsync(CancellationToken cancellationToken)
            => Task.Delay(Timeout.Infinite, cancellationToken);

        public ValueTask DisposeAsync() => throw new IOException("Cleanup failed");
    }
}
