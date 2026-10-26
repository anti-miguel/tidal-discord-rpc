using System.Text.RegularExpressions;

public static class AnimatedArtworkPlaylistSelector
{
    private static readonly Regex AttributeRegex = new(
        @"(?<key>[A-Z0-9-]+)=(?:""(?<quoted>[^""]*)""|(?<bare>[^,]+))",
        RegexOptions.Compiled);

    public static string SelectPreferredVariantUrl(string originalUrl, string playlistContent)
    {
        if (string.IsNullOrWhiteSpace(originalUrl) || string.IsNullOrWhiteSpace(playlistContent))
        {
            return originalUrl;
        }

        var candidates = ParseVariantCandidates(originalUrl, playlistContent);
        if (candidates.Count == 0)
        {
            return originalUrl;
        }

        return candidates
            .OrderByDescending(GetCodecScore)
            .ThenByDescending(candidate => candidate.IsSquare)
            .ThenBy(candidate => Math.Abs(candidate.Width - 768))
            .ThenByDescending(candidate => candidate.Width)
            .ThenByDescending(candidate => candidate.Height)
            .Select(candidate => candidate.Url)
            .FirstOrDefault() ?? originalUrl;
    }

    private static List<VariantCandidate> ParseVariantCandidates(string originalUrl, string playlistContent)
    {
        var baseUri = new Uri(originalUrl, UriKind.Absolute);
        var lines = playlistContent
            .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .ToArray();

        var candidates = new List<VariantCandidate>();

        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index];
            if (!line.StartsWith("#EXT-X-STREAM-INF:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var uriLine = lines
                .Skip(index + 1)
                .FirstOrDefault(next => !next.StartsWith('#'));

            if (string.IsNullOrWhiteSpace(uriLine))
            {
                continue;
            }

            var attributes = ParseAttributes(line["#EXT-X-STREAM-INF:".Length..]);
            if (!TryParseResolution(attributes, out var width, out var height))
            {
                width = 0;
                height = 0;
            }

            if (!Uri.TryCreate(baseUri, uriLine, out var resolvedUri))
            {
                continue;
            }

            candidates.Add(new VariantCandidate(
                resolvedUri.ToString(),
                attributes.TryGetValue("CODECS", out var codecs) ? codecs : string.Empty,
                width,
                height));
        }

        return candidates;
    }

    private static Dictionary<string, string> ParseAttributes(string attributeText)
    {
        var attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in AttributeRegex.Matches(attributeText))
        {
            var value = match.Groups["quoted"].Success
                ? match.Groups["quoted"].Value
                : match.Groups["bare"].Value;
            attributes[match.Groups["key"].Value] = value;
        }

        return attributes;
    }

    private static bool TryParseResolution(
        IReadOnlyDictionary<string, string> attributes,
        out int width,
        out int height)
    {
        width = 0;
        height = 0;

        if (!attributes.TryGetValue("RESOLUTION", out var resolution)
            || string.IsNullOrWhiteSpace(resolution))
        {
            return false;
        }

        var parts = resolution.Split('x', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length == 2
               && int.TryParse(parts[0], out width)
               && int.TryParse(parts[1], out height);
    }

    private static int GetCodecScore(VariantCandidate candidate)
    {
        if (candidate.Codecs.Contains("avc1", StringComparison.OrdinalIgnoreCase))
        {
            return 2;
        }

        if (candidate.Codecs.Contains("hvc1", StringComparison.OrdinalIgnoreCase)
            || candidate.Codecs.Contains("hev1", StringComparison.OrdinalIgnoreCase))
        {
            return 1;
        }

        return 0;
    }

    private sealed record VariantCandidate(string Url, string Codecs, int Width, int Height)
    {
        public bool IsSquare => Width > 0 && Width == Height;
    }
}
