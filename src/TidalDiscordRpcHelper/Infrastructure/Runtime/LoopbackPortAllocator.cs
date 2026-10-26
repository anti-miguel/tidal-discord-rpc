using System.Net;
using System.Net.Sockets;

public static class LoopbackPortAllocator
{
    public static int GetPreferredOrEphemeralPort(int preferredPort)
    {
        if (preferredPort > 0 && IsPortAvailable(preferredPort))
        {
            return preferredPort;
        }

        return GetEphemeralPort();
    }

    private static bool IsPortAvailable(int port)
    {
        try
        {
            using var listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    private static int GetEphemeralPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
