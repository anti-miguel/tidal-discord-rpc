public interface IHelperRuntimeSession : IAsyncDisposable
{
    AppOptions Options { get; }

    Task RunAsync(CancellationToken cancellationToken);
}
