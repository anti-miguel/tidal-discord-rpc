using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

public sealed partial class ExactStreamLogParser
{
    public ExactStreamObservation? TryParse(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        if (!TryParseTimestamp(line, out var observedAtUtc))
        {
            return null;
        }

        var audioMetadataMatch = AudioMetadataRegex().Match(line);
        if (audioMetadataMatch.Success && !line.Contains("=>", StringComparison.Ordinal))
        {
            return new ExactStreamObservation(
                null,
                null,
                ParseInt(audioMetadataMatch, "sampleRate"),
                ParseInt(audioMetadataMatch, "bitDepth"),
                ParseInt(audioMetadataMatch, "channels"),
                null,
                null,
                observedAtUtc);
        }

        var urlMatch = UrlRegex().Match(line);
        if (urlMatch.Success)
        {
            var streamUrl = urlMatch.Groups["url"].Value.Trim();
            return new ExactStreamObservation(
                streamUrl,
                InferContainer(streamUrl),
                null,
                null,
                null,
                null,
                null,
                observedAtUtc);
        }

        var jsonStart = line.IndexOf('{');
        if (jsonStart < 0)
        {
            return null;
        }

        var jsonText = line[jsonStart..];
        try
        {
            using var document = JsonDocument.Parse(jsonText);
            var root = document.RootElement;
            if (!root.TryGetProperty("signal", out var signalElement))
            {
                return null;
            }

            var signal = signalElement.GetString();
            return signal switch
            {
                "media.state" => ParseMediaState(root, observedAtUtc),
                "media.duration" => ParseMediaDuration(root, observedAtUtc),
                _ => null
            };
        }
        catch (JsonException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static ExactStreamObservation? ParseMediaState(JsonElement root, DateTimeOffset observedAtUtc)
    {
        var state = root.TryGetProperty("state", out var stateElement)
            ? stateElement.GetString()
            : null;
        var streamUrl = root.TryGetProperty("url", out var urlElement)
            ? urlElement.GetString()
            : null;

        return new ExactStreamObservation(
            streamUrl,
            InferContainer(streamUrl),
            null,
            null,
            null,
            null,
            state,
            observedAtUtc,
            string.Equals(state, "active", StringComparison.OrdinalIgnoreCase) ? observedAtUtc : null);
    }

    private static ExactStreamObservation? ParseMediaDuration(JsonElement root, DateTimeOffset observedAtUtc)
    {
        if (!root.TryGetProperty("duration", out var durationElement))
        {
            return null;
        }

        if (durationElement.ValueKind != JsonValueKind.Number
            || !durationElement.TryGetDouble(out var durationSeconds)
            || !double.IsFinite(durationSeconds)
            || durationSeconds < 0
            || durationSeconds >= TimeSpan.MaxValue.TotalSeconds)
        {
            return null;
        }
        var streamUrl = root.TryGetProperty("url", out var urlElement)
            ? urlElement.GetString()
            : null;

        return new ExactStreamObservation(
            streamUrl,
            InferContainer(streamUrl),
            null,
            null,
            null,
            TimeSpan.FromSeconds(durationSeconds),
            null,
            observedAtUtc);
    }

    private static int? ParseInt(Match match, string groupName)
    {
        return int.TryParse(match.Groups[groupName].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }

    private static bool TryParseTimestamp(string line, out DateTimeOffset observedAtUtc)
    {
        var match = TimestampRegex().Match(line);
        if (match.Success
            && DateTime.TryParseExact(
                match.Groups["timestamp"].Value,
                "ddd MMM dd yyyy HH:mm:ss",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsedLocalTime))
        {
            var localOffset = TimeZoneInfo.Local.GetUtcOffset(parsedLocalTime);
            observedAtUtc = new DateTimeOffset(parsedLocalTime, localOffset).ToUniversalTime();
            return true;
        }

        observedAtUtc = default;
        return false;
    }

    private static string? InferContainer(string? streamUrl)
    {
        if (string.IsNullOrWhiteSpace(streamUrl))
        {
            return null;
        }

        if (!Uri.TryCreate(streamUrl, UriKind.Absolute, out var uri))
        {
            return null;
        }

        var extension = Path.GetExtension(uri.AbsolutePath);
        return string.IsNullOrWhiteSpace(extension)
            ? null
            : extension.TrimStart('.').ToUpperInvariant();
    }

    [GeneratedRegex(@"^\((?<timestamp>[^)]+)\)")]
    private static partial Regex TimestampRegex();

    [GeneratedRegex(@"AudioMetadata \[ channels: (?<channels>\d+) bitsPerSample: (?<bitDepth>\d+) sampleRate: (?<sampleRate>\d+) \]")]
    private static partial Regex AudioMetadataRegex();

    [GeneratedRegex(@"URL:\s+\[\s+(?<url>https://[^\s\]]+)")]
    private static partial Regex UrlRegex();
}
