using DiscordRPC;

public sealed class DiscordRpcPresencePublisher : IDiscordPresencePublisher, IDisposable
{
    private readonly DiscordRpcClient _client;
    private readonly AppOptions _options;
    private bool _hasPublishedPresence;
    private bool _isCleared = true;
    private bool _isDisposed;

    public DiscordRpcPresencePublisher(string discordClientId, AppOptions options)
    {
        _options = options;
        _client = new DiscordRpcClient(discordClientId)
        {
            SkipIdenticalPresence = true
        };

        _client.OnReady += (_, _) => Console.WriteLine("[Discord RPC] Ready.");
        _client.OnConnectionEstablished += (_, _) => Console.WriteLine("[Discord RPC] IPC connection established.");
        _client.OnConnectionFailed += (_, _) => Console.WriteLine("[Discord RPC] IPC connection failed. Is Discord running?");
        _client.OnClose += (_, _) => Console.WriteLine("[Discord RPC] IPC connection closed.");
        _client.OnError += (_, _) => Console.WriteLine("[Discord RPC] RPC reported an error.");

        if (!_client.Initialize())
        {
            _client.Dispose();
            throw new InvalidOperationException("Discord RPC initialization failed. Make sure the Discord desktop client is running.");
        }
    }

    public Task PublishAsync(PresencePayload payload, CancellationToken cancellationToken)
    {
        ThrowIfDisposed();

        var presence = DiscordRichPresenceFactory.Build(payload, _options);
        Console.WriteLine($"[Discord RPC] Large image key: {presence.Assets?.LargeImageKey ?? "<none>"}");
        _client.SetPresence(presence);
        _hasPublishedPresence = true;
        _isCleared = false;
        return Task.CompletedTask;
    }

    public Task ClearAsync(CancellationToken cancellationToken)
    {
        if (_isDisposed || !_hasPublishedPresence || _isCleared)
        {
            return Task.CompletedTask;
        }

        _client.ClearPresence();
        _isCleared = true;
        Console.WriteLine("[Discord RPC] Presence cleared.");
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        try
        {
            _ = ClearAsync(CancellationToken.None);
        }
        finally
        {
            _client.Dispose();
            _isDisposed = true;
        }
    }

    private void ThrowIfDisposed()
    {
        if (_isDisposed)
        {
            throw new ObjectDisposedException(nameof(DiscordRpcPresencePublisher));
        }
    }
}
