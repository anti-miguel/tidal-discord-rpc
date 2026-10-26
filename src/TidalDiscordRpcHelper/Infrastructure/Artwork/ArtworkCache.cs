using System.Security.Cryptography;

public sealed class ArtworkCache
{
    private readonly string _artworkDirectory;
    private readonly Action<string>? _logWarning;

    public ArtworkCache(string artworkDirectory, Action<string>? logWarning = null)
    {
        _artworkDirectory = artworkDirectory;
        _logWarning = logWarning;
        Directory.CreateDirectory(_artworkDirectory);
    }

    public async Task<string?> TryCacheAsync(
        Func<CancellationToken, Task<Stream?>> openThumbnailStreamAsync,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var thumbnailStream = await openThumbnailStreamAsync(cancellationToken);
            if (thumbnailStream is null)
            {
                return null;
            }

            using var buffer = new MemoryStream();
            await thumbnailStream.CopyToAsync(buffer, cancellationToken);
            var artworkBytes = buffer.ToArray();
            if (artworkBytes.Length == 0)
            {
                return null;
            }

            var fileExtension = DetectFileExtension(artworkBytes);
            var fileName = $"{ComputeSha256(artworkBytes)}{fileExtension}";
            var fullPath = Path.Combine(_artworkDirectory, fileName);

            if (!File.Exists(fullPath))
            {
                await File.WriteAllBytesAsync(fullPath, artworkBytes, cancellationToken);
            }

            return fullPath;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logWarning?.Invoke($"Artwork thumbnail could not be read: {ex.Message}");
            return null;
        }
    }

    private static string ComputeSha256(byte[] bytes)
    {
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string DetectFileExtension(byte[] bytes)
    {
        if (bytes.Length >= 8
            && bytes[0] == 0x89
            && bytes[1] == 0x50
            && bytes[2] == 0x4E
            && bytes[3] == 0x47)
        {
            return ".png";
        }

        if (bytes.Length >= 3
            && bytes[0] == 0xFF
            && bytes[1] == 0xD8
            && bytes[2] == 0xFF)
        {
            return ".jpg";
        }

        return ".bin";
    }
}
