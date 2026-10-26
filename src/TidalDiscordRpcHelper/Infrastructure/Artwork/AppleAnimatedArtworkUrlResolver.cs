using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

public sealed class AppleAnimatedArtworkUrlResolver : IArtworkUrlResolver
{
    private static readonly Regex AppleMusicAlbumLinkRegex = new(
        @"href=""(https://music\.apple\.com/[a-z]{2}/album/([^/""?]+)/\d+)""",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex StorefrontAlbumRegex = new(
        @"music\.apple\.com/(?:([a-z]{2})/)?album/(?:[^/]+/)?(\d+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex JsAssetRegex = new(
        @"(/assets/[^""]+\.js)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex JwtRegex = new(
        @"[""'](eyJ[A-Za-z0-9\-_=]+\.[A-Za-z0-9\-_=]+\.[A-Za-z0-9\-_=]+)[""']",
        RegexOptions.Compiled);
    private static readonly Regex NonAlphanumericRegex = new(
        "[^a-z0-9]+",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly HttpClient _httpClient;
    private readonly AppOptions _options;
    private readonly IAnimatedArtworkPublisher _artworkPublisher;
    private readonly ConcurrentDictionary<string, ResolvedCatalogMetadata> _resolvedAlbumCache = new(StringComparer.Ordinal);
    private readonly SingleFlightAsyncCache<string, ResolvedCatalogMetadata> _inFlightAlbumCache = new();
    private readonly SemaphoreSlim _tokenSemaphore = new(1, 1);
    private string? _cachedBearerToken;

    public AppleAnimatedArtworkUrlResolver(HttpClient httpClient, AppOptions options, IAnimatedArtworkPublisher artworkPublisher)
    {
        _httpClient = httpClient;
        _options = options;
        _artworkPublisher = artworkPublisher;
    }

    public async Task<ResolvedCatalogMetadata> ResolveMetadataAsync(NowPlayingSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        if (!CanResolve(snapshot))
        {
            return new ResolvedCatalogMetadata(null, null, null);
        }

        var cacheKey = BuildResolverCacheKey(snapshot);
        if (_resolvedAlbumCache.TryGetValue(cacheKey, out var cached))
        {
            ArtworkLatencyTrace.Current.Value?.CacheHit("appleAlbum");
            return cached;
        }

        var resolved = await _inFlightAlbumCache.RunAsync(
            cacheKey,
            async () => await ResolveMetadataCoreAsync(snapshot, cancellationToken));

        if (HasUsableArtwork(resolved))
        {
            _resolvedAlbumCache[cacheKey] = resolved;
        }

        return resolved;
    }

    private async Task<ResolvedCatalogMetadata> ResolveMetadataCoreAsync(
        NowPlayingSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        if (!CanResolve(snapshot))
        {
            return new ResolvedCatalogMetadata(null, null, null);
        }

        ResolvedAnimatedArtwork? animatedArtwork;
        using (ArtworkLatencyTrace.Current.Value?.Measure("appleCatalog"))
        {
            var albumMatch = await MatchAlbumAsync(snapshot, cancellationToken);
            animatedArtwork = albumMatch is null
                ? await SearchAnimatedArtworkAsync(snapshot, cancellationToken)
                : await ResolveAnimatedArtworkFromAlbumMatchAsync(albumMatch, cancellationToken);
        }

        if (animatedArtwork is null || string.IsNullOrWhiteSpace(animatedArtwork.PlaylistUrl))
        {
            return new ResolvedCatalogMetadata(null, null, null);
        }

        var hostedUrl = await _artworkPublisher.PublishSquareArtworkAsync(
            animatedArtwork.PlaylistUrl,
            animatedArtwork.StableKey,
            cancellationToken);

        if (!ExternalArtworkUrlPolicy.IsAllowedExternalArtworkUrl(hostedUrl))
        {
            return new ResolvedCatalogMetadata(
                null,
                null,
                null,
                null,
                null,
                animatedArtwork.Source,
                animatedArtwork.MatchedAlbumId);
        }

        return new ResolvedCatalogMetadata(
            hostedUrl,
            null,
            null,
            null,
            null,
            animatedArtwork.Source,
            animatedArtwork.MatchedAlbumId);
    }

    private async Task<ResolvedAnimatedArtwork?> ResolveAnimatedArtworkFromAlbumMatchAsync(
        AppleAlbumMatch albumMatch,
        CancellationToken cancellationToken)
    {
        var animatedPlaylistUrl = await ResolveAnimatedPlaylistUrlAsync(albumMatch.AlbumUrl, cancellationToken);
        if (string.IsNullOrWhiteSpace(animatedPlaylistUrl))
        {
            return new ResolvedAnimatedArtwork(null, albumMatch.AlbumId, "apple-m8tec-animated", albumMatch.AlbumId);
        }

        return new ResolvedAnimatedArtwork(animatedPlaylistUrl, albumMatch.AlbumId, "apple-m8tec-animated", albumMatch.AlbumId);
    }

    private async Task<ResolvedAnimatedArtwork?> SearchAnimatedArtworkAsync(
        NowPlayingSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        var albumUrl = await SearchAppleMusicAlbumUrlAsync(snapshot, cancellationToken);
        if (string.IsNullOrWhiteSpace(albumUrl))
        {
            return null;
        }

        var resolved = await ResolveAnimatedArtworkFromAppleAlbumUrlAsync(albumUrl, cancellationToken);
        if (resolved is null)
        {
            return null;
        }

        if (!IsArtistMatch(snapshot.ArtistName, resolved.ArtistName)
            || !IsExactNormalizedMatch(snapshot.AlbumTitle, resolved.AlbumTitle))
        {
            return null;
        }

        var stableKey = string.IsNullOrWhiteSpace(resolved.AlbumId)
            ? BuildStableAlbumKey(resolved.ArtistName, resolved.AlbumTitle)
            : resolved.AlbumId;
        return new ResolvedAnimatedArtwork(resolved.PlaylistUrl, stableKey, "apple-direct-animated-search", resolved.AlbumId);
    }

    private bool CanResolve(NowPlayingSnapshot snapshot)
    {
        return _options.EnableAppleAnimatedArtwork
               && snapshot.IsValidForPublishing
               && !string.IsNullOrWhiteSpace(snapshot.AlbumTitle);
    }

    private async Task<AppleAlbumMatch?> MatchAlbumAsync(NowPlayingSnapshot snapshot, CancellationToken cancellationToken)
    {
        var countryCode = _options.TidalCountryCode.ToLowerInvariant();
        var searchTerm = Uri.EscapeDataString($"{snapshot.ArtistName} {snapshot.AlbumTitle}");
        var searchUrl = $"https://itunes.apple.com/search?term={searchTerm}&entity=album&limit=10&country={countryCode}";

        using var searchDocument = await SendJsonGetAsync(searchUrl, cancellationToken);
        if (!searchDocument.RootElement.TryGetProperty("results", out var resultsElement))
        {
            return null;
        }

        var candidates = new List<AppleAlbumCandidate>();
        foreach (var result in resultsElement.EnumerateArray())
        {
            var albumTitle = GetString(result, "collectionName");
            var artistName = GetString(result, "artistName");
            var albumId = GetInt64(result, "collectionId");
            var albumUrl = GetString(result, "collectionViewUrl");

            if (albumId is null
                || string.IsNullOrWhiteSpace(albumTitle)
                || string.IsNullOrWhiteSpace(artistName)
                || string.IsNullOrWhiteSpace(albumUrl))
            {
                continue;
            }

            if (!string.Equals(Normalize(snapshot.AlbumTitle), Normalize(albumTitle), StringComparison.Ordinal))
            {
                continue;
            }

            if (!IsArtistMatch(snapshot.ArtistName, artistName))
            {
                continue;
            }

            candidates.Add(new AppleAlbumCandidate(albumId.Value.ToString(), albumTitle, artistName, albumUrl));
        }

        if (candidates.Count == 0)
        {
            return null;
        }

        var verifiedMatches = new List<AppleAlbumMatch>();
        foreach (var candidate in candidates)
        {
            var matchedTrack = await LookupTrackOnAlbumAsync(snapshot, candidate.AlbumId, countryCode, cancellationToken);
            if (!matchedTrack)
            {
                continue;
            }

            verifiedMatches.Add(new AppleAlbumMatch(candidate.AlbumId, candidate.AlbumTitle, candidate.ArtistName, candidate.AlbumUrl));
        }

        return verifiedMatches.Count == 1 ? verifiedMatches[0] : null;
    }

    private async Task<bool> LookupTrackOnAlbumAsync(
        NowPlayingSnapshot snapshot,
        string albumId,
        string countryCode,
        CancellationToken cancellationToken)
    {
        var lookupUrl = $"https://itunes.apple.com/lookup?id={Uri.EscapeDataString(albumId)}&entity=song&country={countryCode}";
        using var document = await SendJsonGetAsync(lookupUrl, cancellationToken);
        if (!document.RootElement.TryGetProperty("results", out var resultsElement))
        {
            return false;
        }

        var normalizedTrackTitle = Normalize(snapshot.TrackTitle);
        foreach (var result in resultsElement.EnumerateArray())
        {
            if (!string.Equals(GetString(result, "wrapperType"), "track", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!string.Equals(GetString(result, "kind"), "song", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var trackTitle = GetString(result, "trackName");
            if (!string.Equals(normalizedTrackTitle, Normalize(trackTitle), StringComparison.Ordinal))
            {
                continue;
            }

            if (!snapshot.Duration.HasValue)
            {
                return true;
            }

            var trackTimeMillis = GetInt64(result, "trackTimeMillis");
            if (trackTimeMillis is null)
            {
                continue;
            }

            var appleDuration = TimeSpan.FromMilliseconds(trackTimeMillis.Value);
            if (Math.Abs((snapshot.Duration.Value - appleDuration).TotalSeconds) <= 5)
            {
                return true;
            }
        }

        return false;
    }

    private async Task<string?> ResolveAnimatedPlaylistUrlAsync(string albumUrl, CancellationToken cancellationToken)
    {
        var resolved = await ResolveAnimatedArtworkFromAppleAlbumUrlAsync(albumUrl, cancellationToken);
        return resolved?.PlaylistUrl;
    }

    private async Task<JsonDocument> SendJsonGetAsync(string url, CancellationToken cancellationToken)
    {
        using var request = CreateBrowserRequest(HttpMethod.Get, url);
        using var response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
    }

    private async Task<string?> SearchAppleMusicAlbumUrlAsync(
        NowPlayingSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        var storefront = string.IsNullOrWhiteSpace(_options.TidalCountryCode)
            ? "us"
            : _options.TidalCountryCode.ToLowerInvariant();
        var query = Uri.EscapeDataString($"{snapshot.ArtistName} {snapshot.AlbumTitle} {snapshot.TrackTitle}");
        var searchUrl = $"https://music.apple.com/{storefront}/search?term={query}";

        using var request = CreateBrowserRequest(HttpMethod.Get, searchUrl);
        using var response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        var html = await response.Content.ReadAsStringAsync(cancellationToken);
        foreach (Match match in AppleMusicAlbumLinkRegex.Matches(html))
        {
            var albumUrl = match.Groups[1].Value;
            var albumSlug = Uri.UnescapeDataString(match.Groups[2].Value).Replace('-', ' ');
            if (ContainsAlbumName(albumSlug, snapshot.AlbumTitle!))
            {
                return albumUrl;
            }
        }

        return null;
    }

    private async Task<ResolvedAppleDirectArtwork?> ResolveAnimatedArtworkFromAppleAlbumUrlAsync(
        string albumUrl,
        CancellationToken cancellationToken)
    {
        if (!TryParseAlbumTarget(albumUrl, out var storefront, out var albumId))
        {
            return null;
        }

        var bearerToken = await GetBearerTokenAsync(albumUrl, cancellationToken);
        if (string.IsNullOrWhiteSpace(bearerToken))
        {
            return null;
        }

        var apiUrl = $"https://amp-api.music.apple.com/v1/catalog/{storefront}/albums/{albumId}?extend=editorialVideo&platform=web";
        using var request = new HttpRequestMessage(HttpMethod.Get, apiUrl);
        request.Headers.Add("Authorization", $"Bearer {bearerToken}");
        request.Headers.Add("Origin", "https://music.apple.com");
        request.Headers.Add("User-Agent", BrowserUserAgent);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        if (!document.RootElement.TryGetProperty("data", out var dataElement)
            || dataElement.ValueKind != JsonValueKind.Array
            || dataElement.GetArrayLength() == 0)
        {
            return null;
        }

        var attributes = dataElement[0].TryGetProperty("attributes", out var attrsElement)
            ? attrsElement
            : default;

        if (attributes.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var artistName = attributes.TryGetProperty("artistName", out var artistElement)
            ? artistElement.GetString()
            : null;
        var albumTitle = attributes.TryGetProperty("name", out var albumElement)
            ? albumElement.GetString()
            : null;
        var playlistUrl = TryGetMotionVideoUrl(attributes);

        if (string.IsNullOrWhiteSpace(artistName)
            || string.IsNullOrWhiteSpace(albumTitle)
            || string.IsNullOrWhiteSpace(playlistUrl))
        {
            return null;
        }

        return new ResolvedAppleDirectArtwork(playlistUrl, artistName, albumTitle, albumId);
    }

    private async Task<string?> GetBearerTokenAsync(string albumUrl, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(_cachedBearerToken))
        {
            return _cachedBearerToken;
        }

        await _tokenSemaphore.WaitAsync(cancellationToken);
        try
        {
            if (!string.IsNullOrWhiteSpace(_cachedBearerToken))
            {
                return _cachedBearerToken;
            }

            using var albumRequest = CreateBrowserRequest(HttpMethod.Get, albumUrl);
            using var albumResponse = await _httpClient.SendAsync(albumRequest, cancellationToken);
            albumResponse.EnsureSuccessStatusCode();
            var html = await albumResponse.Content.ReadAsStringAsync(cancellationToken);

            var jsPaths = JsAssetRegex.Matches(html)
                .Select(match => match.Groups[1].Value)
                .Where(path => path.Contains("index", StringComparison.OrdinalIgnoreCase)
                               || path.Contains("web-client", StringComparison.OrdinalIgnoreCase)
                               || path.Contains("apple-music", StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.Ordinal);

            foreach (var jsPath in jsPaths)
            {
                using var jsRequest = CreateBrowserRequest(HttpMethod.Get, $"https://music.apple.com{jsPath}");
                using var jsResponse = await _httpClient.SendAsync(jsRequest, cancellationToken);
                if (!jsResponse.IsSuccessStatusCode)
                {
                    continue;
                }

                var jsText = await jsResponse.Content.ReadAsStringAsync(cancellationToken);
                var tokenMatch = JwtRegex.Match(jsText);
                if (!tokenMatch.Success)
                {
                    continue;
                }

                _cachedBearerToken = tokenMatch.Groups[1].Value;
                return _cachedBearerToken;
            }

            return null;
        }
        finally
        {
            _tokenSemaphore.Release();
        }
    }

    private static string? TryGetMotionVideoUrl(JsonElement attributes)
    {
        if (!attributes.TryGetProperty("editorialVideo", out var editorialVideo)
            || editorialVideo.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return TryReadNestedString(editorialVideo, "motionDetailSquare", "video")
               ?? TryReadNestedString(editorialVideo, "motionSquareVideo1x1", "video")
               ?? TryReadNestedString(editorialVideo, "motionDetailTall", "video");
    }

    private static string? TryReadNestedString(JsonElement element, string firstProperty, string secondProperty)
    {
        if (!element.TryGetProperty(firstProperty, out var inner)
            || inner.ValueKind != JsonValueKind.Object
            || !inner.TryGetProperty(secondProperty, out var value)
            || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        return value.GetString();
    }

    private static bool TryParseAlbumTarget(string url, out string storefront, out string albumId)
    {
        storefront = "us";
        albumId = string.Empty;

        var match = StorefrontAlbumRegex.Match(url);
        if (!match.Success)
        {
            return false;
        }

        storefront = string.IsNullOrWhiteSpace(match.Groups[1].Value)
            ? "us"
            : match.Groups[1].Value;
        albumId = match.Groups[2].Value;
        return !string.IsNullOrWhiteSpace(albumId);
    }

    private static HttpRequestMessage CreateBrowserRequest(HttpMethod method, string url)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Add("User-Agent", BrowserUserAgent);
        request.Headers.Add("Accept-Language", "en-US,en;q=0.9");
        return request;
    }

    private static bool ContainsAlbumName(string foundAlbumName, string requestedAlbumName)
    {
        var normalizedFound = NormalizeForComparison(foundAlbumName);
        var normalizedRequested = NormalizeForComparison(requestedAlbumName);

        return !string.IsNullOrWhiteSpace(normalizedFound)
               && !string.IsNullOrWhiteSpace(normalizedRequested)
               && normalizedFound.Contains(normalizedRequested, StringComparison.Ordinal);
    }

    private static string NormalizeForComparison(string input)
    {
        var normalized = input.Trim().ToLowerInvariant();
        normalized = NonAlphanumericRegex.Replace(normalized, " ");
        return Regex.Replace(normalized, @"\s+", " ").Trim();
    }

    internal static bool IsArtistMatch(string snapshotArtist, string candidateArtist)
    {
        var normalizedSnapshot = Normalize(snapshotArtist);
        var normalizedCandidate = Normalize(candidateArtist);
        if (string.IsNullOrWhiteSpace(normalizedSnapshot) || string.IsNullOrWhiteSpace(normalizedCandidate))
        {
            return false;
        }

        if (string.Equals(normalizedSnapshot, normalizedCandidate, StringComparison.Ordinal))
        {
            return true;
        }

        var snapshotArtists = Regex.Split(snapshotArtist, @"\s*(?:,|\bfeaturing\b|\bfeat\.?(?=\s)|&)\s*", RegexOptions.IgnoreCase);
        return snapshotArtists.Any(artist => string.Equals(Normalize(artist), normalizedCandidate, StringComparison.Ordinal));
    }

    private static bool IsExactNormalizedMatch(string? left, string? right)
    {
        var normalizedLeft = Normalize(left);
        var normalizedRight = Normalize(right);
        return !string.IsNullOrWhiteSpace(normalizedLeft)
               && string.Equals(normalizedLeft, normalizedRight, StringComparison.Ordinal);
    }

    private static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var builder = new System.Text.StringBuilder(value.Length);
        var lastWasSpace = false;

        foreach (var character in value)
        {
            if (char.IsLetterOrDigit(character))
            {
                builder.Append(char.ToLowerInvariant(character));
                lastWasSpace = false;
                continue;
            }

            if (lastWasSpace)
            {
                continue;
            }

            builder.Append(' ');
            lastWasSpace = true;
        }

        return builder.ToString().Trim();
    }

    private static string BuildStableAlbumKey(string artist, string album)
    {
        return $"{Slugify(artist)}--{Slugify(album)}";
    }

    private static string BuildResolverCacheKey(NowPlayingSnapshot snapshot)
    {
        return BuildStableAlbumKey(GetPrimaryArtist(snapshot.ArtistName), snapshot.AlbumTitle ?? string.Empty);
    }

    private static bool HasUsableArtwork(ResolvedCatalogMetadata metadata)
    {
        return !string.IsNullOrWhiteSpace(metadata.ArtworkUrl);
    }

    private static string GetPrimaryArtist(string artist)
    {
        if (string.IsNullOrWhiteSpace(artist))
        {
            return string.Empty;
        }

        var separators = new[] { ",", " feat.", " featuring ", "&" };
        foreach (var separator in separators)
        {
            var index = artist.IndexOf(separator, StringComparison.OrdinalIgnoreCase);
            if (index > 0)
            {
                return artist[..index].Trim();
            }
        }

        return artist.Trim();
    }

    private static string Slugify(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "unknown";
        }

        var normalized = value.Normalize(NormalizationForm.FormD);
        var builder = new System.Text.StringBuilder(normalized.Length);
        var lastWasSeparator = false;

        foreach (var character in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(character))
            {
                builder.Append(char.ToLowerInvariant(character));
                lastWasSeparator = false;
                continue;
            }

            if (lastWasSeparator)
            {
                continue;
            }

            builder.Append('-');
            lastWasSeparator = true;
        }

        return builder.ToString().Trim('-');
    }

    private static string? GetString(JsonElement element, string propertyName)
        => element.TryGetProperty(propertyName, out var valueElement) ? valueElement.GetString() : null;

    private static long? GetInt64(JsonElement element, string propertyName)
        => element.TryGetProperty(propertyName, out var valueElement) && valueElement.TryGetInt64(out var value)
            ? value
            : null;

    private sealed record AppleAlbumCandidate(string AlbumId, string AlbumTitle, string ArtistName, string AlbumUrl);

    private sealed record AppleAlbumMatch(string AlbumId, string AlbumTitle, string ArtistName, string AlbumUrl);

    private sealed record ResolvedAnimatedArtwork(string? PlaylistUrl, string StableKey, string Source, string? MatchedAlbumId);

    private sealed record ResolvedAppleDirectArtwork(string PlaylistUrl, string ArtistName, string AlbumTitle, string AlbumId);

    private const string BrowserUserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36";
}
