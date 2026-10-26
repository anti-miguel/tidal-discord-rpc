public sealed record ExactStreamInfo(
    string? QualityLabel,
    string? CodecOrContainer,
    int? SampleRateHz,
    int? BitDepth,
    int? Channels,
    int? BandwidthBitsPerSecond,
    string Source,
    string? StreamUrl,
    DateTimeOffset ObservedAtUtc,
    DateTimeOffset? ActivatedAtUtc);
