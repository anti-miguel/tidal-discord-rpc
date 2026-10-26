public sealed class NullAnimatedArtworkPublisher : IAnimatedArtworkPublisher
{
    public static readonly NullAnimatedArtworkPublisher Instance = new();

    private NullAnimatedArtworkPublisher()
    {
    }

    public Task<string?> PublishSquareArtworkAsync(string playlistUrl, string stableKey, CancellationToken cancellationToken)
        => Task.FromResult<string?>(null);
}
