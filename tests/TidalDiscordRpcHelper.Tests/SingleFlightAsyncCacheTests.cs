namespace TidalDiscordRpcHelper.Tests;

public sealed class SingleFlightAsyncCacheTests
{
    [Fact]
    public async Task RunAsync_DoesNotCacheSynchronousFactoryFailures()
    {
        var cache = new SingleFlightAsyncCache<string, int>();
        await Assert.ThrowsAsync<InvalidOperationException>(() => cache.RunAsync("key",
            () => throw new InvalidOperationException("Failure")));

        Assert.Equal(42, await cache.RunAsync("key", () => Task.FromResult(42)));
    }

    [Fact]
    public async Task RunAsync_SharesFailureBetweenWaiters_AndAllowsRetry()
    {
        var cache = new SingleFlightAsyncCache<string, int>();
        var completion = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = cache.RunAsync("key", () => completion.Task);
        var second = cache.RunAsync("key", () => throw new InvalidOperationException("Must not run"));
        completion.SetCanceled();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => second);
        Assert.Equal(42, await cache.RunAsync("key", () => Task.FromResult(42)));
    }

    [Fact]
    public async Task RunAsync_DeduplicatesConcurrentCallsForSameKey()
    {
        var cache = new SingleFlightAsyncCache<string, string>();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var invocationCount = 0;

        Task<string> Factory()
        {
            Interlocked.Increment(ref invocationCount);
            return WaitAndReturnAsync();
        }

        async Task<string> WaitAndReturnAsync()
        {
            await gate.Task;
            return "ok";
        }

        var task1 = cache.RunAsync("album-1", Factory);
        var task2 = cache.RunAsync("album-1", Factory);
        var task3 = cache.RunAsync("album-1", Factory);

        gate.SetResult();

        var results = await Task.WhenAll(task1, task2, task3);

        Assert.Equal(1, invocationCount);
        Assert.All(results, result => Assert.Equal("ok", result));
    }

    [Fact]
    public async Task RunAsync_AllowsNewInvocationAfterPreviousOneCompletes()
    {
        var cache = new SingleFlightAsyncCache<string, int>();
        var invocationCount = 0;

        async Task<int> Factory()
        {
            await Task.Yield();
            return Interlocked.Increment(ref invocationCount);
        }

        var first = await cache.RunAsync("album-1", Factory);
        var second = await cache.RunAsync("album-1", Factory);

        Assert.Equal(1, first);
        Assert.Equal(2, second);
    }
}
