namespace TidalDiscordRpcHelper.Tests;

public sealed class HelperRuntimeSessionTests
{
    [Fact]
    public async Task DisposeAsync_DisposesEveryResourceOnce_InReverseOrder_WhenOneFails()
    {
        var disposed = new List<string>();
        var publisher = new DisposablePublisher(disposed);
        var options = new AppOptions();
        var coordinator = new AppCoordinator(options, new GsmtcSessionObserver(), new TidalSessionMatcher(options),
            new SnapshotStabilizer(options), NullArtworkUrlResolver.Instance, publisher);
        var session = new HelperRuntimeSession(options, coordinator, publisher,
            new Resource("first", disposed), new Resource("second", disposed, fail: true));

        var error = await Assert.ThrowsAsync<AggregateException>(() => session.DisposeAsync().AsTask());
        await session.DisposeAsync();

        Assert.Single(error.InnerExceptions);
        Assert.Equal(["publisher", "second", "first"], disposed);
    }

    private sealed class Resource(string name, List<string> disposed, bool fail = false) : IDisposable
    {
        public void Dispose()
        {
            disposed.Add(name);
            if (fail) throw new IOException("Disposal failed");
        }
    }

    private sealed class DisposablePublisher(List<string> disposed) : IDiscordPresencePublisher, IDisposable
    {
        public Task PublishAsync(PresencePayload payload, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task ClearAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public void Dispose() => disposed.Add("publisher");
    }
}
