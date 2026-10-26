public sealed class SingleInstanceGuard : IDisposable
{
    private readonly Mutex? _mutex;

    private SingleInstanceGuard(bool isAcquired, Mutex? mutex)
    {
        IsAcquired = isAcquired;
        _mutex = mutex;
    }

    public bool IsAcquired { get; }

    public static SingleInstanceGuard TryAcquire(string mutexName)
    {
        var mutex = new Mutex(initiallyOwned: true, mutexName, out var createdNew);
        if (createdNew)
        {
            return new SingleInstanceGuard(isAcquired: true, mutex);
        }

        mutex.Dispose();
        return new SingleInstanceGuard(isAcquired: false, mutex: null);
    }

    public void Dispose()
    {
        if (_mutex is null)
        {
            return;
        }

        _mutex.ReleaseMutex();
        _mutex.Dispose();
    }
}
