public sealed record ExactStreamObservation(
    string? StreamUrl,
    string? CodecOrContainer,
    int? SampleRateHz,
    int? BitDepth,
    int? Channels,
    TimeSpan? Duration,
    string? MediaState,
    DateTimeOffset ObservedAtUtc,
    DateTimeOffset? ActivatedAtUtc = null);
