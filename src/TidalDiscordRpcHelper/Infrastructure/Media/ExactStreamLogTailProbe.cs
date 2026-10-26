public sealed class ExactStreamLogTailProbe
{
    private readonly string _logPath;
    private readonly ExactStreamLogParser _parser;
    private readonly Action<string> _warningSink;
    private readonly Dictionary<string, ExactStreamObservation> _observationsByStreamKey = new(StringComparer.Ordinal);

    private long _lastPosition;
    private bool _initialized;
    private bool _missingFileWarningEmitted;
    private string? _currentContextStreamKey;
    private string? _currentActiveStreamKey;

    public ExactStreamLogTailProbe(
        string logPath,
        ExactStreamLogParser parser,
        Action<string> warningSink)
    {
        _logPath = logPath;
        _parser = parser;
        _warningSink = warningSink;
    }

    public async Task<ExactStreamObservation?> ReadLatestObservationAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_logPath))
        {
            if (!_missingFileWarningEmitted)
            {
                _warningSink($"Exact stream log file not found: {_logPath}");
                _missingFileWarningEmitted = true;
            }

            return null;
        }

        _missingFileWarningEmitted = false;

        using var stream = new FileStream(
            _logPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);

        var startPosition = DetermineStartPosition(stream);
        stream.Seek(startPosition, SeekOrigin.Begin);

        using var reader = new StreamReader(stream);
        while (!reader.EndOfStream)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = await reader.ReadLineAsync(cancellationToken);
            if (line is null)
            {
                continue;
            }

            ProcessLine(line);
        }

        _lastPosition = stream.Position;
        return GetLatestObservation();
    }

    private long DetermineStartPosition(FileStream stream)
    {
        if (!_initialized)
        {
            _initialized = true;
            return 0;
        }

        if (stream.Length < _lastPosition)
        {
            _observationsByStreamKey.Clear();
            _currentContextStreamKey = null;
            _currentActiveStreamKey = null;
            _lastPosition = 0;
            return 0;
        }

        return _lastPosition;
    }

    private void ProcessLine(string line)
    {
        var parsed = _parser.TryParse(line);
        if (parsed is null)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(parsed.StreamUrl))
        {
            var streamKey = BuildStreamKey(parsed.StreamUrl);
            _currentContextStreamKey = streamKey;
        }

        var effectiveStreamKey = !string.IsNullOrWhiteSpace(parsed.StreamUrl)
            ? BuildStreamKey(parsed.StreamUrl)
            : _currentContextStreamKey;
        if (string.IsNullOrWhiteSpace(effectiveStreamKey))
        {
            return;
        }

        var merged = MergeObservation(effectiveStreamKey, parsed);
        _observationsByStreamKey[effectiveStreamKey] = merged;

        if (!string.IsNullOrWhiteSpace(parsed.MediaState))
        {
            _currentActiveStreamKey = effectiveStreamKey;
        }
    }

    private ExactStreamObservation MergeObservation(string effectiveStreamKey, ExactStreamObservation parsed)
    {
        if (!_observationsByStreamKey.TryGetValue(effectiveStreamKey, out var current))
        {
            return parsed with
            {
                StreamUrl = parsed.StreamUrl,
                MediaState = parsed.MediaState ?? "active"
            };
        }

        return new ExactStreamObservation(
            parsed.StreamUrl ?? current.StreamUrl,
            parsed.CodecOrContainer ?? current.CodecOrContainer,
            parsed.SampleRateHz ?? current.SampleRateHz,
            parsed.BitDepth ?? current.BitDepth,
            parsed.Channels ?? current.Channels,
            parsed.Duration ?? current.Duration,
            parsed.MediaState ?? current.MediaState ?? "active",
            parsed.ObservedAtUtc >= current.ObservedAtUtc ? parsed.ObservedAtUtc : current.ObservedAtUtc,
            parsed.ActivatedAtUtc ?? current.ActivatedAtUtc);
    }

    private ExactStreamObservation? GetLatestObservation()
    {
        if (!string.IsNullOrWhiteSpace(_currentActiveStreamKey)
            && _observationsByStreamKey.TryGetValue(_currentActiveStreamKey, out var activeObservation))
        {
            return activeObservation;
        }

        return _observationsByStreamKey.Values
            .OrderByDescending(observation => observation.ObservedAtUtc)
            .FirstOrDefault();
    }

    private static string BuildStreamKey(string streamUrl)
    {
        if (!Uri.TryCreate(streamUrl, UriKind.Absolute, out var uri))
        {
            return streamUrl.Trim();
        }

        return $"{uri.Scheme}://{uri.Host}{uri.AbsolutePath}";
    }
}
