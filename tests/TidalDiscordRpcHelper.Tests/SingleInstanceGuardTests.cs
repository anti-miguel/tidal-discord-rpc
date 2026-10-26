namespace TidalDiscordRpcHelper.Tests;

public sealed class SingleInstanceGuardTests
{
    [Fact]
    public void TryAcquire_ReturnsFalse_ForSecondGuardWithSameName()
    {
        var mutexName = $"Local\\TidalDiscordRpcHelper.Tests.{Guid.NewGuid():N}";

        using var firstGuard = SingleInstanceGuard.TryAcquire(mutexName);
        using var secondGuard = SingleInstanceGuard.TryAcquire(mutexName);

        Assert.True(firstGuard.IsAcquired);
        Assert.False(secondGuard.IsAcquired);
    }
}
