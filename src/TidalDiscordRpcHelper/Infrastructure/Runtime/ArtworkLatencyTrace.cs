using System.Globalization;

public sealed class ArtworkLatencyTrace
{
    public static readonly AsyncLocal<ArtworkLatencyTrace?> Current = new();
    private readonly TimeProvider _clock;
    private readonly long _started;
    private readonly object _gate = new();
    private readonly List<string> _stages = [];
    private bool _reported;
    private double? _firstPresenceMs;

    public ArtworkLatencyTrace(TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
        _started = _clock.GetTimestamp();
        StartedAtUtc = _clock.GetUtcNow();
    }

    public DateTimeOffset StartedAtUtc { get; }
    public bool ResolutionFinished { get; private set; }
    public string? FinalArtworkUrl { get; private set; }
    public string Outcome { get; private set; } = "pending";

    public IDisposable Measure(string stage) => new Stage(this, stage);

    public void CacheHit(string cache)
    {
        lock (_gate) _stages.Add($"cache={cache}");
    }

    public void PresencePublished()
    {
        lock (_gate) _firstPresenceMs ??= ElapsedMs();
    }

    public void ResolutionCompleted(string? finalArtworkUrl, string outcome)
    {
        lock (_gate)
        {
            FinalArtworkUrl = finalArtworkUrl;
            Outcome = outcome;
            ResolutionFinished = true;
        }
    }

    public bool IsReadyToReport(string? artworkUrl)
    {
        lock (_gate) return ResolutionFinished && _firstPresenceMs.HasValue
            && string.Equals(FinalArtworkUrl, artworkUrl, StringComparison.Ordinal);
    }

    public string? Complete(string? outcome = null)
    {
        lock (_gate)
        {
            if (_reported) return null;
            _reported = true;
            var firstPresence = _firstPresenceMs is { } elapsed
                ? elapsed.ToString("F0", CultureInfo.InvariantCulture) + "ms" : "n/a";
            return FormattableString.Invariant($"[Artwork Latency] start={StartedAtUtc:O} total={ElapsedMs():F0}ms firstPresence={firstPresence} outcome={outcome ?? Outcome} {string.Join(" ", _stages)}");
        }
    }

    private double ElapsedMs() => _clock.GetElapsedTime(_started).TotalMilliseconds;

    private sealed class Stage : IDisposable
    {
        private readonly ArtworkLatencyTrace _trace;
        private readonly string _name;
        private readonly double _offset;
        private bool _disposed;

        public Stage(ArtworkLatencyTrace trace, string name)
        {
            _trace = trace;
            _name = name;
            _offset = trace.ElapsedMs();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            lock (_trace._gate)
                _trace._stages.Add(FormattableString.Invariant($"{_name}@{_offset:F0}ms={_trace.ElapsedMs() - _offset:F0}ms"));
        }
    }
}
