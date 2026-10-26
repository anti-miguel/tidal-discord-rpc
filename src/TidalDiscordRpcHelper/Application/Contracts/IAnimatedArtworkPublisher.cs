public interface IAnimatedArtworkPublisher
{
    Task<string?> PublishSquareArtworkAsync(string playlistUrl, string stableKey, CancellationToken cancellationToken);
}
