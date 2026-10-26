using System.Collections.Concurrent;

public sealed class SingleFlightAsyncCache<TKey, TValue>
    where TKey : notnull
{
    private readonly ConcurrentDictionary<TKey, Lazy<Task<TValue>>> _inFlight = new();

    public Task<TValue> RunAsync(TKey key, Func<Task<TValue>> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);

        var task = _inFlight.GetOrAdd(key, _ => new Lazy<Task<TValue>>(() => CreateTask(factory)));
        return AwaitAndCleanupAsync(key, task);
    }

    private static Task<TValue> CreateTask(Func<Task<TValue>> factory)
    {
        try
        {
            return factory();
        }
        catch (Exception ex)
        {
            return Task.FromException<TValue>(ex);
        }
    }

    private async Task<TValue> AwaitAndCleanupAsync(TKey key, Lazy<Task<TValue>> task)
    {
        try
        {
            return await task.Value.ConfigureAwait(false);
        }
        finally
        {
            _inFlight.TryRemove(new KeyValuePair<TKey, Lazy<Task<TValue>>>(key, task));
        }
    }
}
