using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Xml;

public sealed class TidalCatalogArtworkUrlResolver : IArtworkUrlResolver
{
    private const string ApiBaseUrl = "https://openapi.tidal.com/v2";
    private const string TokenUrl = "https://auth.tidal.com/v1/oauth2/token";
    private const int MaxSearchCandidates = 5;
    private const int MaxTransientRequestAttempts = 3;
    private const int BaseTransientRetryDelayMs = 250;

    private readonly HttpClient _httpClient;
    private readonly AppOptions _options;
    private readonly object _cacheLock = new();
    private readonly Dictionary<string, ResolvedCatalogMetadata> _resolutionCache = new(StringComparer.Ordinal);

    private string? _accessToken;
    private DateTimeOffset _accessTokenExpiresAtUtc = DateTimeOffset.MinValue;

    public TidalCatalogArtworkUrlResolver(HttpClient httpClient, AppOptions options)
    {
        _httpClient = httpClient;
        _options = options;
    }

    public async Task<ResolvedCatalogMetadata> ResolveMetadataAsync(NowPlayingSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        if (!CanResolve(snapshot))
        {
            return new ResolvedCatalogMetadata(null, null, null);
        }

        var cacheKey = BuildCacheKey(snapshot);
        lock (_cacheLock)
        {
            if (_resolutionCache.TryGetValue(cacheKey, out var cached))
            {
                return cached;
            }
        }

        ResolvedCatalogMetadata resolution;
        var shouldCache = true;
        try
        {
            resolution = await ResolveCoreAsync(snapshot, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Artwork Resolver] {ex.Message}");
            shouldCache = false;
            resolution = new ResolvedCatalogMetadata(null, null, null);
        }

        if (shouldCache)
        {
            lock (_cacheLock)
            {
                _resolutionCache[cacheKey] = resolution;
            }
        }

        return resolution;
    }

    public async Task<string?> ResolveAsync(NowPlayingSnapshot snapshot, CancellationToken cancellationToken = default)
        => (await ResolveMetadataAsync(snapshot, cancellationToken)).ArtworkUrl;

    private bool CanResolve(NowPlayingSnapshot snapshot)
    {
        return snapshot.IsValidForPublishing
               && !string.IsNullOrWhiteSpace(_options.TidalClientId)
               && !string.IsNullOrWhiteSpace(_options.TidalClientSecret);
    }

    private async Task<ResolvedCatalogMetadata> ResolveCoreAsync(NowPlayingSnapshot snapshot, CancellationToken cancellationToken)
    {
        var trackResolution = await ResolveTrackMetadataAsync(snapshot, cancellationToken);
        if (trackResolution.ArtworkUrl is not null
            || trackResolution.TrackUrl is not null
            || trackResolution.ArtistUrl is not null
            || trackResolution.ArtistName is not null
            || trackResolution.AlbumTitle is not null)
        {
            return trackResolution;
        }

        return await ResolveVideoMetadataAsync(snapshot, cancellationToken);
    }

    private async Task<ResolvedCatalogMetadata> ResolveTrackMetadataAsync(NowPlayingSnapshot snapshot, CancellationToken cancellationToken)
    {
        var matches = new List<TrackCandidate>();
        var seenTrackIds = new HashSet<string>(StringComparer.Ordinal);
        var searchRank = 0;

        foreach (var searchQuery in BuildSearchQueries(snapshot))
        {
            var trackIds = await SearchTrackIdsAsync(searchQuery, cancellationToken);
            foreach (var trackId in trackIds.Take(MaxSearchCandidates))
            {
                if (!seenTrackIds.Add(trackId))
                {
                    continue;
                }

                var candidate = await GetTrackCandidateAsync(trackId, searchRank++, cancellationToken);
                if (candidate is null || !IsStrictMatch(snapshot, candidate))
                {
                    continue;
                }

                matches.Add(candidate);
            }

            if (matches.Count > 0)
            {
                break;
            }
        }

        if (matches.Count == 0)
        {
            return new ResolvedCatalogMetadata(null, null, null);
        }

        var selectedMatch = SelectPreferredMatch(matches);
        if (selectedMatch is null || string.IsNullOrWhiteSpace(selectedMatch.AlbumId))
        {
            return new ResolvedCatalogMetadata(null, null, null);
        }

        var matchedAlbumTitle = selectedMatch.AlbumTitle;
        var matchedArtistName = string.Join(", ", selectedMatch.ArtistNames.Where(name => !string.IsNullOrWhiteSpace(name)));
        var trackUrl = BuildBrowseUrl("track", selectedMatch.TrackId);
        var artistUrl = BuildBrowseUrl("artist", selectedMatch.PrimaryArtistId);

        var artworkUrl = await GetAlbumArtworkUrlAsync(selectedMatch.AlbumId!, cancellationToken);
        return new ResolvedCatalogMetadata(
            ExternalArtworkUrlPolicy.IsAllowedExternalArtworkUrl(artworkUrl) ? artworkUrl : null,
            string.IsNullOrWhiteSpace(matchedAlbumTitle) ? null : matchedAlbumTitle,
            string.IsNullOrWhiteSpace(matchedArtistName) ? null : matchedArtistName,
            trackUrl,
            artistUrl);
    }

    private async Task<ResolvedCatalogMetadata> ResolveVideoMetadataAsync(NowPlayingSnapshot snapshot, CancellationToken cancellationToken)
    {
        var matches = new List<VideoCandidate>();
        var seenVideoIds = new HashSet<string>(StringComparer.Ordinal);
        var searchRank = 0;

        foreach (var searchQuery in BuildSearchQueries(snapshot))
        {
            var videoIds = await SearchVideoIdsAsync(searchQuery, cancellationToken);
            foreach (var videoId in videoIds.Take(MaxSearchCandidates))
            {
                if (!seenVideoIds.Add(videoId))
                {
                    continue;
                }

                var candidate = await GetVideoCandidateAsync(videoId, searchRank++, cancellationToken);
                if (candidate is null || !IsStrictVideoMatch(snapshot, candidate))
                {
                    continue;
                }

                matches.Add(candidate);
            }

            if (matches.Count > 0)
            {
                break;
            }
        }

        if (matches.Count == 0)
        {
            return new ResolvedCatalogMetadata(null, null, null);
        }

        var selectedMatch = matches
            .OrderBy(match => match.SearchRank)
            .ThenBy(match => match.VideoId, StringComparer.Ordinal)
            .First();

        var matchedArtistName = string.Join(", ", selectedMatch.ArtistNames.Where(name => !string.IsNullOrWhiteSpace(name)));
        var videoUrl = BuildBrowseUrl("video", selectedMatch.VideoId);
        var artistUrl = BuildBrowseUrl("artist", selectedMatch.PrimaryArtistId);

        return new ResolvedCatalogMetadata(
            ExternalArtworkUrlPolicy.IsAllowedExternalArtworkUrl(selectedMatch.ThumbnailUrl) ? selectedMatch.ThumbnailUrl : null,
            null,
            string.IsNullOrWhiteSpace(matchedArtistName) ? null : matchedArtistName,
            videoUrl,
            artistUrl);
    }

    private async Task<IReadOnlyList<string>> SearchTrackIdsAsync(string query, CancellationToken cancellationToken)
    {
        var path = $"{ApiBaseUrl}/searchResults/{Uri.EscapeDataString(query)}/relationships/tracks?countryCode={Uri.EscapeDataString(_options.TidalCountryCode)}&include=tracks";
        using var document = await SendJsonGetAsync(path, cancellationToken);

        return document.RootElement.TryGetProperty("data", out var dataElement)
            ? dataElement.EnumerateArray()
                .Select(item => item.TryGetProperty("id", out var idElement) ? idElement.GetString() : null)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Cast<string>()
                .ToArray()
            : [];
    }

    private async Task<IReadOnlyList<string>> SearchVideoIdsAsync(string query, CancellationToken cancellationToken)
    {
        var path = $"{ApiBaseUrl}/searchResults/{Uri.EscapeDataString(query)}/relationships/videos?countryCode={Uri.EscapeDataString(_options.TidalCountryCode)}&include=videos";
        using var document = await SendJsonGetAsync(path, cancellationToken);

        return document.RootElement.TryGetProperty("data", out var dataElement)
            ? dataElement.EnumerateArray()
                .Select(item => item.TryGetProperty("id", out var idElement) ? idElement.GetString() : null)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Cast<string>()
                .ToArray()
            : [];
    }

    private async Task<TrackCandidate?> GetTrackCandidateAsync(string trackId, int searchRank, CancellationToken cancellationToken)
    {
        var path = $"{ApiBaseUrl}/tracks/{Uri.EscapeDataString(trackId)}?countryCode={Uri.EscapeDataString(_options.TidalCountryCode)}&include=artists,albums";
        using var document = await SendJsonGetAsync(path, cancellationToken);

        if (!document.RootElement.TryGetProperty("data", out var dataElement))
        {
            return null;
        }

        var title = dataElement.TryGetProperty("attributes", out var attributesElement)
            && attributesElement.TryGetProperty("title", out var titleElement)
            ? titleElement.GetString()
            : null;
        var version = attributesElement.TryGetProperty("version", out var versionElement)
            ? versionElement.GetString()
            : null;
        var isrc = attributesElement.TryGetProperty("isrc", out var isrcElement)
            ? isrcElement.GetString()
            : null;
        var duration = attributesElement.TryGetProperty("duration", out var durationElement)
            ? ParseIso8601Duration(durationElement.GetString())
            : null;
        var trackPopularity = attributesElement.TryGetProperty("popularity", out var popularityElement)
            && popularityElement.TryGetDouble(out var parsedTrackPopularity)
            ? parsedTrackPopularity
            : (double?)null;

        var includedById = BuildIncludedLookup(document.RootElement);

        var artistIds = GetRelationshipIds(dataElement, "artists");
        var albumIds = GetRelationshipIds(dataElement, "albums");
        var artistNames = artistIds
            .Select(artistId => GetIncludedAttributeValue(includedById, artistId, "name"))
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Cast<string>()
            .ToArray();
        var primaryArtistId = artistIds.FirstOrDefault();

        var albumId = albumIds.FirstOrDefault();
        var albumTitle = albumId is null ? null : GetIncludedAttributeValue(includedById, albumId, "title");
        var albumType = albumId is null ? null : GetIncludedAttributeValue(includedById, albumId, "albumType");
        var albumItemCount = albumId is null ? null : GetIncludedAttributeIntValue(includedById, albumId, "numberOfItems");
        var albumReleaseDate = albumId is null ? null : GetIncludedAttributeValue(includedById, albumId, "releaseDate");

        return new TrackCandidate(
            trackId,
            searchRank,
            title,
            version,
            isrc,
            duration,
            trackPopularity,
            artistNames,
            primaryArtistId,
            albumId,
            albumTitle,
            albumType,
            albumItemCount,
            albumReleaseDate);
    }

    private async Task<VideoCandidate?> GetVideoCandidateAsync(string videoId, int searchRank, CancellationToken cancellationToken)
    {
        var path = $"{ApiBaseUrl}/videos/{Uri.EscapeDataString(videoId)}?countryCode={Uri.EscapeDataString(_options.TidalCountryCode)}&include=artists,thumbnailArt";
        using var document = await SendJsonGetAsync(path, cancellationToken);

        if (!document.RootElement.TryGetProperty("data", out var dataElement))
        {
            return null;
        }

        var title = dataElement.TryGetProperty("attributes", out var attributesElement)
            && attributesElement.TryGetProperty("title", out var titleElement)
            ? titleElement.GetString()
            : null;
        var duration = attributesElement.TryGetProperty("duration", out var durationElement)
            ? ParseIso8601Duration(durationElement.GetString())
            : null;

        var includedById = BuildIncludedLookup(document.RootElement);
        var artistIds = GetRelationshipIds(dataElement, "artists");
        var artistNames = artistIds
            .Select(artistId => GetIncludedAttributeValue(includedById, artistId, "name"))
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Cast<string>()
            .ToArray();
        var primaryArtistId = artistIds.FirstOrDefault();
        var thumbnailUrl = GetBestIncludedArtworkUrl(document.RootElement);

        return new VideoCandidate(
            videoId,
            searchRank,
            title,
            duration,
            artistNames,
            primaryArtistId,
            thumbnailUrl);
    }

    private async Task<string?> GetAlbumArtworkUrlAsync(string albumId, CancellationToken cancellationToken)
    {
        var path = $"{ApiBaseUrl}/albums/{Uri.EscapeDataString(albumId)}?countryCode={Uri.EscapeDataString(_options.TidalCountryCode)}&include=coverArt";
        using var document = await SendJsonGetAsync(path, cancellationToken);

        return GetBestIncludedArtworkUrl(document.RootElement);
    }

    private async Task<JsonDocument> SendJsonGetAsync(string url, CancellationToken cancellationToken)
    {
        var token = await GetAccessTokenAsync(cancellationToken);
        for (var attempt = 1; attempt <= MaxTransientRequestAttempts; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.api+json"));

            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            }

            if (!IsTransientStatusCode(response.StatusCode) || attempt >= MaxTransientRequestAttempts)
            {
                response.EnsureSuccessStatusCode();
            }

            var retryDelay = GetRetryDelay(response, attempt);
            Console.WriteLine(
                $"[Artwork Resolver] Transient {(int)response.StatusCode} ({response.ReasonPhrase}) for '{url}'. Retrying in {retryDelay.TotalMilliseconds:0}ms ({attempt}/{MaxTransientRequestAttempts}).");
            await Task.Delay(retryDelay, cancellationToken);
        }

        throw new InvalidOperationException("Transient request retry loop exited unexpectedly.");
    }

    private async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(_accessToken) && DateTimeOffset.UtcNow < _accessTokenExpiresAtUtc)
        {
            return _accessToken;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, TokenUrl);
        var basicCredentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_options.TidalClientId}:{_options.TidalClientSecret}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basicCredentials);
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials"
        });

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        _accessToken = document.RootElement.GetProperty("access_token").GetString()
            ?? throw new InvalidOperationException("TIDAL client credentials flow returned no access token.");

        var expiresInSeconds = document.RootElement.TryGetProperty("expires_in", out var expiresInElement)
            && expiresInElement.TryGetInt32(out var parsedExpiresIn)
            ? parsedExpiresIn
            : 3600;

        _accessTokenExpiresAtUtc = DateTimeOffset.UtcNow.AddSeconds(Math.Max(0, expiresInSeconds - 60));
        return _accessToken;
    }

    private static bool IsStrictMatch(NowPlayingSnapshot snapshot, TrackCandidate candidate)
    {
        if (!IsTrackTitleMatch(snapshot.TrackTitle, candidate))
        {
            return false;
        }

        if (!IsArtistMatch(snapshot.ArtistName, candidate.ArtistNames))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(snapshot.AlbumTitle))
        {
            return true;
        }

        return string.Equals(Normalize(snapshot.AlbumTitle), Normalize(candidate.AlbumTitle), StringComparison.Ordinal);
    }

    private static bool IsStrictVideoMatch(NowPlayingSnapshot snapshot, VideoCandidate candidate)
    {
        if (!IsVideoTitleMatch(snapshot.TrackTitle, candidate.Title))
        {
            return false;
        }

        if (!IsArtistMatch(snapshot.ArtistName, candidate.ArtistNames))
        {
            return false;
        }

        if (snapshot.Duration.HasValue && candidate.Duration.HasValue)
        {
            var durationDelta = snapshot.Duration.Value - candidate.Duration.Value;
            if (durationDelta < TimeSpan.Zero)
            {
                durationDelta = -durationDelta;
            }

            return durationDelta <= TimeSpan.FromSeconds(5);
        }

        return true;
    }

    private static string GetCandidateDisplayTitle(TrackCandidate candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate.Version))
        {
            return candidate.Title ?? string.Empty;
        }

        return string.IsNullOrWhiteSpace(candidate.Title)
            ? candidate.Version
            : $"{candidate.Title} ({candidate.Version})";
    }

    private static bool IsArtistMatch(string snapshotArtist, IReadOnlyList<string> candidateArtists)
    {
        if (candidateArtists.Count == 0)
        {
            return false;
        }

        var normalizedSnapshotArtist = Normalize(snapshotArtist);
        if (string.IsNullOrWhiteSpace(normalizedSnapshotArtist))
        {
            return false;
        }

        var normalizedJoinedArtists = Normalize(string.Join(", ", candidateArtists));
        if (string.Equals(normalizedJoinedArtists, normalizedSnapshotArtist, StringComparison.Ordinal))
        {
            return true;
        }

        return candidateArtists.Any(artistName =>
            string.Equals(Normalize(artistName), normalizedSnapshotArtist, StringComparison.Ordinal));
    }

    private static string BuildSearchQuery(NowPlayingSnapshot snapshot)
    {
        return string.Join(
            ' ',
            new[]
            {
                snapshot.TrackTitle,
                snapshot.ArtistName,
                snapshot.AlbumTitle
            }.Where(value => !string.IsNullOrWhiteSpace(value)));
    }

    private static IReadOnlyList<string> BuildSearchQueries(NowPlayingSnapshot snapshot)
    {
        var queries = new List<string>();
        var seenQueries = new HashSet<string>(StringComparer.Ordinal);

        void Add(string? query)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return;
            }

            var normalized = Normalize(query);
            if (string.IsNullOrWhiteSpace(normalized) || !seenQueries.Add(normalized))
            {
                return;
            }

            queries.Add(query);
        }

        Add(BuildSearchQuery(snapshot));
        Add(string.Join(
            ' ',
            new[]
            {
                snapshot.ArtistName,
                snapshot.TrackTitle,
                snapshot.AlbumTitle
            }.Where(value => !string.IsNullOrWhiteSpace(value))));

        var simplifiedTitle = SimplifyTrackTitleForSearch(snapshot.TrackTitle);
        if (!string.Equals(simplifiedTitle, snapshot.TrackTitle, StringComparison.Ordinal))
        {
            Add(string.Join(
                ' ',
                new[]
                {
                    simplifiedTitle,
                    snapshot.ArtistName,
                    snapshot.AlbumTitle
                }.Where(value => !string.IsNullOrWhiteSpace(value))));

            Add(string.Join(
                ' ',
                new[]
                {
                    snapshot.ArtistName,
                    simplifiedTitle,
                    snapshot.AlbumTitle
                }.Where(value => !string.IsNullOrWhiteSpace(value))));

            Add(string.Join(
                ' ',
                new[]
                {
                    simplifiedTitle,
                    snapshot.ArtistName
                }.Where(value => !string.IsNullOrWhiteSpace(value))));
        }

        return queries;
    }

    private static string BuildCacheKey(NowPlayingSnapshot snapshot)
    {
        return string.Join(
            "|",
            Normalize(snapshot.TrackTitle),
            Normalize(snapshot.ArtistName),
            Normalize(snapshot.AlbumTitle));
    }

    private static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length);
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

    private static bool IsTrackTitleMatch(string snapshotTrackTitle, TrackCandidate candidate)
    {
        var snapshotVariants = GetTrackTitleMatchVariants(snapshotTrackTitle);
        var candidateVariants = GetTrackTitleMatchVariants(GetCandidateDisplayTitle(candidate));

        return snapshotVariants.Overlaps(candidateVariants);
    }

    private static bool IsVideoTitleMatch(string snapshotTrackTitle, string? candidateTitle)
    {
        var snapshotVariants = GetTrackTitleMatchVariants(snapshotTrackTitle);
        var candidateVariants = GetTrackTitleMatchVariants(candidateTitle);

        return snapshotVariants.Overlaps(candidateVariants);
    }

    private static HashSet<string> GetTrackTitleMatchVariants(string? title)
    {
        var variants = new HashSet<string>(StringComparer.Ordinal);
        AddNormalizedVariant(variants, title);

        var strippedQualifierTitle = StripSafeCatalogQualifier(title);
        if (!string.Equals(strippedQualifierTitle, title, StringComparison.Ordinal))
        {
            AddNormalizedVariant(variants, strippedQualifierTitle);
        }

        return variants;
    }

    private static void AddNormalizedVariant(HashSet<string> variants, string? value)
    {
        var normalized = Normalize(value);
        if (!string.IsNullOrWhiteSpace(normalized))
        {
            variants.Add(normalized);
        }
    }

    private static string SimplifyTrackTitleForSearch(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return string.Empty;
        }

        var trimmed = title.Trim();
        return TryStripTrailingParenthetical(trimmed, out var strippedTitle, out _)
            ? strippedTitle.TrimEnd()
            : trimmed;
    }

    private static string StripSafeCatalogQualifier(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return string.Empty;
        }

        var trimmed = title.Trim();

        if (TryStripTrailingParenthetical(trimmed, out var strippedTitle, out var qualifier)
            && IsSafeCatalogQualifier(qualifier))
        {
            return strippedTitle.TrimEnd();
        }

        return trimmed;
    }

    private static bool TryStripTrailingParenthetical(string value, out string strippedTitle, out string qualifier)
    {
        strippedTitle = value;
        qualifier = string.Empty;

        if (string.IsNullOrWhiteSpace(value) || value[^1] != ')')
        {
            return false;
        }

        var closingIndex = value.Length - 1;
        var openingIndex = value.LastIndexOf('(');
        if (openingIndex < 0 || openingIndex >= closingIndex)
        {
            return false;
        }

        qualifier = value[(openingIndex + 1)..closingIndex];
        strippedTitle = value[..openingIndex];
        return !string.IsNullOrWhiteSpace(qualifier) && !string.IsNullOrWhiteSpace(strippedTitle);
    }

    private static bool IsSafeCatalogQualifier(string qualifier)
    {
        var normalizedQualifier = Normalize(qualifier);
        return normalizedQualifier.Contains("remaster", StringComparison.Ordinal)
               || normalizedQualifier.Contains("remastered", StringComparison.Ordinal);
    }

    private static Dictionary<string, JsonElement> BuildIncludedLookup(JsonElement rootElement)
    {
        var lookup = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (!rootElement.TryGetProperty("included", out var includedElement))
        {
            return lookup;
        }

        foreach (var includedItem in includedElement.EnumerateArray())
        {
            if (!includedItem.TryGetProperty("id", out var idElement))
            {
                continue;
            }

            var id = idElement.GetString();
            if (!string.IsNullOrWhiteSpace(id))
            {
                lookup[id] = includedItem;
            }
        }

        return lookup;
    }

    private static string? GetIncludedAttributeValue(
        IReadOnlyDictionary<string, JsonElement> includedLookup,
        string includedId,
        string attributeName)
    {
        return includedLookup.TryGetValue(includedId, out var includedElement)
               && includedElement.TryGetProperty("attributes", out var attributesElement)
               && attributesElement.TryGetProperty(attributeName, out var valueElement)
            ? valueElement.GetString()
            : null;
    }

    private static IReadOnlyList<string> GetRelationshipIds(JsonElement dataElement, string relationshipName)
    {
        if (!dataElement.TryGetProperty("relationships", out var relationshipsElement)
            || !relationshipsElement.TryGetProperty(relationshipName, out var relationshipElement)
            || !relationshipElement.TryGetProperty("data", out var relationshipDataElement))
        {
            return [];
        }

        return relationshipDataElement.EnumerateArray()
            .Select(item => item.TryGetProperty("id", out var idElement) ? idElement.GetString() : null)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Cast<string>()
            .ToArray();
    }

    private static bool IsIncludedType(JsonElement includedItem, string expectedType)
    {
        return includedItem.TryGetProperty("type", out var typeElement)
               && string.Equals(typeElement.GetString(), expectedType, StringComparison.OrdinalIgnoreCase);
    }

    private static TrackCandidate? SelectPreferredMatch(IReadOnlyList<TrackCandidate> matches)
    {
        if (matches.Count == 0)
        {
            return null;
        }

        if (matches.Count == 1)
        {
            return matches[0];
        }

        var distinctAlbumIds = matches
            .Select(match => match.AlbumId)
            .Where(albumId => !string.IsNullOrWhiteSpace(albumId))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (distinctAlbumIds.Length == 1)
        {
            return matches[0];
        }

        if (AreEquivalentReleaseVariants(matches))
        {
            var orderedEquivalentMatches = OrderMatchesByPreference(matches);
            if (orderedEquivalentMatches.Length < 2)
            {
                return orderedEquivalentMatches[0];
            }

            return HasSameSelectionRank(orderedEquivalentMatches[0], orderedEquivalentMatches[1])
                ? SelectTopSearchRankedFallback(matches)
                : orderedEquivalentMatches[0];
        }

        var distinctIsrcs = matches
            .Select(match => Normalize(match.Isrc))
            .Where(isrc => !string.IsNullOrWhiteSpace(isrc))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (distinctIsrcs.Length != 1)
        {
            return SelectTopSearchRankedFallback(matches);
        }

        var ordered = OrderMatchesByPreference(matches);

        if (ordered.Length < 2)
        {
            return ordered[0];
        }

        return HasSameSelectionRank(ordered[0], ordered[1])
            ? SelectTopSearchRankedFallback(matches)
            : ordered[0];
    }

    private static TrackCandidate[] OrderMatchesByPreference(IReadOnlyList<TrackCandidate> matches)
    {
        return matches
            .OrderBy(match => GetAlbumTypePriority(match.AlbumType))
            .ThenBy(match => GetAlbumContextPriority(match.AlbumTitle))
            .ThenBy(match => match.AlbumItemCount ?? int.MaxValue)
            .ThenBy(match => ParseReleaseDate(match.AlbumReleaseDate) ?? DateTime.MaxValue)
            .ThenByDescending(match => match.TrackPopularity ?? double.MinValue)
            .ThenBy(match => match.AlbumId, StringComparer.Ordinal)
            .ThenBy(match => match.TrackId, StringComparer.Ordinal)
            .ToArray();
    }

    private static bool AreEquivalentReleaseVariants(IReadOnlyList<TrackCandidate> matches)
    {
        if (matches.Count < 2)
        {
            return false;
        }

        var distinctDisplayTitles = matches
            .Select(match => Normalize(GetCandidateDisplayTitle(match)))
            .Where(title => !string.IsNullOrWhiteSpace(title))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (distinctDisplayTitles.Length != 1)
        {
            return false;
        }

        var distinctArtistSignatures = matches
            .Select(GetArtistSignature)
            .Where(signature => !string.IsNullOrWhiteSpace(signature))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (distinctArtistSignatures.Length != 1)
        {
            return false;
        }

        var durations = matches
            .Select(match => match.Duration)
            .Where(duration => duration.HasValue)
            .Select(duration => duration!.Value)
            .ToArray();

        if (durations.Length > 0 && durations.Length != matches.Count)
        {
            return false;
        }

        if (durations.Length > 0)
        {
            var minimumDuration = durations.Min();
            var maximumDuration = durations.Max();
            if (maximumDuration - minimumDuration > TimeSpan.FromSeconds(2))
            {
                return false;
            }
        }

        var duplicatedAlbumTitlesExist = matches
            .Select(match => Normalize(match.AlbumTitle))
            .Where(title => !string.IsNullOrWhiteSpace(title))
            .GroupBy(title => title, StringComparer.Ordinal)
            .Any(group => group.Count() > 1);

        var duplicatedIsrcsExist = matches
            .Select(match => Normalize(match.Isrc))
            .Where(isrc => !string.IsNullOrWhiteSpace(isrc))
            .GroupBy(isrc => isrc, StringComparer.Ordinal)
            .Any(group => group.Count() > 1);

        if (!duplicatedAlbumTitlesExist && !duplicatedIsrcsExist)
        {
            if (!HasCompilationOrCollectionContext(matches))
            {
                return false;
            }
        }

        var distinctAlbumTypes = matches
            .Select(match => Normalize(match.AlbumType))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (distinctAlbumTypes.Length == 1)
        {
            return true;
        }

        return matches.Any(match => GetAlbumTypePriority(match.AlbumType) == 0);
    }

    private static int GetAlbumTypePriority(string? albumType)
    {
        return Normalize(albumType) switch
        {
            "single" => 0,
            "ep" => 1,
            "album" => 2,
            _ => 3
        };
    }

    private static int GetAlbumContextPriority(string? albumTitle)
    {
        var normalizedTitle = Normalize(albumTitle);
        if (string.IsNullOrWhiteSpace(normalizedTitle))
        {
            return 0;
        }

        string[] penalizedPhrases =
        [
            "best of",
            "very best",
            "greatest hits",
            "essentials",
            "anthology",
            "collection",
            "collected",
            "live",
            "unplugged",
            "karaoke",
            "tribute",
            "cover versions",
            "remixes"
        ];

        return penalizedPhrases.Any(phrase => normalizedTitle.Contains(phrase, StringComparison.Ordinal))
            ? 1
            : 0;
    }

    private static DateTime? ParseReleaseDate(string? value)
    {
        return DateTime.TryParse(value, out var parsed) ? parsed.Date : null;
    }

    private static TimeSpan? ParseIso8601Duration(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        try
        {
            return XmlConvert.ToTimeSpan(value);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static bool HasSameSelectionRank(TrackCandidate left, TrackCandidate right)
    {
        return GetAlbumTypePriority(left.AlbumType) == GetAlbumTypePriority(right.AlbumType)
               && GetAlbumContextPriority(left.AlbumTitle) == GetAlbumContextPriority(right.AlbumTitle)
               && left.AlbumItemCount == right.AlbumItemCount
               && Nullable.Equals(ParseReleaseDate(left.AlbumReleaseDate), ParseReleaseDate(right.AlbumReleaseDate))
               && Nullable.Equals(left.TrackPopularity, right.TrackPopularity);
    }

    private static string GetArtistSignature(TrackCandidate candidate)
    {
        return string.Join(
            "|",
            candidate.ArtistNames
                .Select(Normalize)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.Ordinal)
                .OrderBy(name => name, StringComparer.Ordinal));
    }

    private static bool HasCompilationOrCollectionContext(IReadOnlyList<TrackCandidate> matches)
    {
        return matches.Any(match => GetAlbumContextPriority(match.AlbumTitle) > 0);
    }

    private static TrackCandidate? SelectTopSearchRankedFallback(IReadOnlyList<TrackCandidate> matches)
    {
        if (matches.Count == 0 || !matches.All(HasSearchRankFallbackEvidence))
        {
            return null;
        }

        return matches
            .OrderBy(match => match.SearchRank)
            .FirstOrDefault();
    }

    private static bool HasSearchRankFallbackEvidence(TrackCandidate candidate)
    {
        return candidate.SearchRank >= 0
               && !string.IsNullOrWhiteSpace(candidate.Isrc)
               && candidate.Duration.HasValue
               && !string.IsNullOrWhiteSpace(candidate.AlbumId)
               && !string.IsNullOrWhiteSpace(candidate.AlbumTitle)
               && !string.IsNullOrWhiteSpace(candidate.AlbumType)
               && !string.IsNullOrWhiteSpace(candidate.AlbumReleaseDate)
               && candidate.TrackPopularity.HasValue;
    }

    private static bool IsTransientStatusCode(HttpStatusCode statusCode)
    {
        return statusCode == HttpStatusCode.TooManyRequests
               || (int)statusCode >= 500;
    }

    private static string? GetBestIncludedArtworkUrl(JsonElement rootElement)
    {
        if (!rootElement.TryGetProperty("included", out var includedElement))
        {
            return null;
        }

        string? bestUrl = null;
        int bestWidth = -1;

        foreach (var includedItem in includedElement.EnumerateArray())
        {
            if (!IsIncludedType(includedItem, "artworks"))
            {
                continue;
            }

            if (!includedItem.TryGetProperty("attributes", out var attributesElement))
            {
                continue;
            }

            if (!attributesElement.TryGetProperty("mediaType", out var mediaTypeElement)
                || !string.Equals(mediaTypeElement.GetString(), "IMAGE", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!attributesElement.TryGetProperty("files", out var filesElement))
            {
                continue;
            }

            foreach (var fileElement in filesElement.EnumerateArray())
            {
                var href = fileElement.TryGetProperty("href", out var hrefElement)
                    ? hrefElement.GetString()
                    : null;

                if (!ExternalArtworkUrlPolicy.IsAllowedExternalArtworkUrl(href))
                {
                    continue;
                }

                var width = fileElement.TryGetProperty("meta", out var metaElement)
                    && metaElement.TryGetProperty("width", out var widthElement)
                    && widthElement.TryGetInt32(out var parsedWidth)
                        ? parsedWidth
                        : 0;

                if (width <= bestWidth)
                {
                    continue;
                }

                bestWidth = width;
                bestUrl = href;
            }
        }

        return bestUrl;
    }

    private static string? BuildBrowseUrl(string entityType, string? entityId)
    {
        if (string.IsNullOrWhiteSpace(entityId))
        {
            return null;
        }

        return $"https://tidal.com/browse/{entityType}/{Uri.EscapeDataString(entityId)}";
    }

    private static TimeSpan GetRetryDelay(HttpResponseMessage response, int attempt)
    {
        var retryAfter = response.Headers.RetryAfter;
        if (retryAfter?.Delta is { } retryAfterDelta && retryAfterDelta > TimeSpan.Zero)
        {
            return retryAfterDelta;
        }

        if (retryAfter?.Date is { } retryAfterDate)
        {
            var retryDelay = retryAfterDate - DateTimeOffset.UtcNow;
            if (retryDelay > TimeSpan.Zero)
            {
                return retryDelay;
            }
        }

        return TimeSpan.FromMilliseconds(BaseTransientRetryDelayMs * attempt);
    }

    private static int? GetIncludedAttributeIntValue(
        IReadOnlyDictionary<string, JsonElement> includedLookup,
        string includedId,
        string attributeName)
    {
        return includedLookup.TryGetValue(includedId, out var includedElement)
               && includedElement.TryGetProperty("attributes", out var attributesElement)
               && attributesElement.TryGetProperty(attributeName, out var valueElement)
               && valueElement.TryGetInt32(out var parsed)
            ? parsed
            : null;
    }

    private sealed record TrackCandidate(
        string TrackId,
        int SearchRank,
        string? Title,
        string? Version,
        string? Isrc,
        TimeSpan? Duration,
        double? TrackPopularity,
        IReadOnlyList<string> ArtistNames,
        string? PrimaryArtistId,
        string? AlbumId,
        string? AlbumTitle,
        string? AlbumType,
        int? AlbumItemCount,
        string? AlbumReleaseDate);

    private sealed record VideoCandidate(
        string VideoId,
        int SearchRank,
        string? Title,
        TimeSpan? Duration,
        IReadOnlyList<string> ArtistNames,
        string? PrimaryArtistId,
        string? ThumbnailUrl);
}
