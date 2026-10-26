public sealed class HelperRuntimeSession : IHelperRuntimeSession
{
    private readonly AppCoordinator _coordinator;
    private readonly IDiscordPresencePublisher _presencePublisher;
    private readonly IReadOnlyList<IDisposable> _ownedResources;
    private bool _disposed;

    public HelperRuntimeSession(
        AppOptions options,
        AppCoordinator coordinator,
        IDiscordPresencePublisher presencePublisher,
        params IDisposable[] ownedResources)
    {
        Options = options;
        _coordinator = coordinator;
        _presencePublisher = presencePublisher;
        _ownedResources = ownedResources;
    }

    public AppOptions Options { get; }

    public Task RunAsync(CancellationToken cancellationToken)
        => _coordinator.RunAsync(cancellationToken);

    public ValueTask DisposeAsync()
    {
        if (_disposed) return ValueTask.CompletedTask;
        _disposed = true;
        List<Exception> errors = [];

        void DisposeResource(IDisposable resource)
        {
            try
            {
                resource.Dispose();
            }
            catch (Exception ex)
            {
                errors.Add(ex);
            }
        }

        if (_presencePublisher is IDisposable disposablePublisher)
        {
            DisposeResource(disposablePublisher);
        }

        foreach (var ownedResource in _ownedResources.Reverse())
        {
            DisposeResource(ownedResource);
        }

        if (errors.Count > 0) throw new AggregateException("Runtime resources could not all be disposed.", errors);
        return ValueTask.CompletedTask;
    }
}
