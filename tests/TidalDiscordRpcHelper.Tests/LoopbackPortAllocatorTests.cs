using System.Net;
using System.Net.Sockets;

namespace TidalDiscordRpcHelper.Tests;

public sealed class LoopbackPortAllocatorTests
{
    [Fact]
    public void GetPreferredOrEphemeralPort_ReturnsPreferredPort_WhenAvailable()
    {
        var preferredPort = GetTemporaryPort();

        var resolvedPort = LoopbackPortAllocator.GetPreferredOrEphemeralPort(preferredPort);

        Assert.Equal(preferredPort, resolvedPort);
    }

    [Fact]
    public void GetPreferredOrEphemeralPort_FallsBackToDifferentPort_WhenPreferredIsOccupied()
    {
        var occupiedPort = GetTemporaryPort();
        using var listener = new TcpListener(IPAddress.Loopback, occupiedPort);
        listener.Start();

        var resolvedPort = LoopbackPortAllocator.GetPreferredOrEphemeralPort(occupiedPort);

        Assert.NotEqual(occupiedPort, resolvedPort);
        Assert.True(resolvedPort > 0);
    }

    private static int GetTemporaryPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
