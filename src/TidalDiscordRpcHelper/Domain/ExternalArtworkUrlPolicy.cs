using System.Net;

public static class ExternalArtworkUrlPolicy
{
    public static bool ShouldUseExternalArtworkUrl(PresencePayload payload, AppOptions options)
        => ShouldUseExternalArtworkUrl(payload.ArtworkUrl, options);

    public static bool ShouldUseExternalArtworkUrl(string? artworkUrl, AppOptions options)
    {
        return options.EnableExternalArtworkUrls
               && UsesExternalArtworkMode(options.ArtworkMode)
               && IsAllowedExternalArtworkUrl(artworkUrl);
    }

    public static bool UsesExternalArtworkMode(ArtworkMode artworkMode)
    {
        return artworkMode != ArtworkMode.StaticLogo;
    }

    public static bool IsAllowedExternalArtworkUrl(string? artworkUrl)
    {
        if (!Uri.TryCreate(artworkUrl, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (uri.IsLoopback || string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!IPAddress.TryParse(uri.Host, out var ipAddress))
        {
            return true;
        }

        if (IPAddress.IsLoopback(ipAddress))
        {
            return false;
        }

        if (ipAddress.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
        {
            return true;
        }

        var bytes = ipAddress.GetAddressBytes();
        return bytes[0] != 10
               && !(bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
               && !(bytes[0] == 192 && bytes[1] == 168);
    }
}
