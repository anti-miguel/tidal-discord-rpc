using Microsoft.Extensions.Configuration;

public sealed class AppOptions
{
    public string[] AcceptedTidalAppIds { get; init; } = [];

    public string[] RejectedAppIds { get; init; } = [];

    public string DiscordClientId { get; init; } = string.Empty;

    public bool DryRun { get; init; } = true;

    public int StabilizationDelayMs { get; init; } = 1500;

    public int PollIntervalMs { get; init; } = 1000;

    public int SessionGoneGracePeriodMs { get; init; } = 7000;

    public bool EnableTimestamps { get; init; } = true;

    public bool EnableExternalArtworkUrls { get; init; }

    public ArtworkMode ArtworkMode { get; init; } = ArtworkMode.StaticLogo;

    public bool EnableAppleAnimatedArtwork { get; init; }

    public AlbumDisplayMode AlbumDisplayMode { get; init; } = AlbumDisplayMode.Hidden;

    public bool EnableExactStreamProbe { get; init; } = true;

    public ExactStreamDisplayMode ExactStreamDisplayMode { get; init; } = ExactStreamDisplayMode.TrayOnly;

    public ExactStreamFormatMode ExactStreamFormatMode { get; init; } = ExactStreamFormatMode.Compact;

    public bool ExactStreamRequireFreshCorrelation { get; init; } = true;

    public int ExactStreamFreshnessSeconds { get; init; } = 5;

    public string ExactStreamLogPath { get; init; } = AppPaths.GetDefaultTidalPlayerLogPath();

    public string StaticLargeImageKey { get; init; } = "tidal_logo";

    public string StaticLargeImageText { get; init; } = "TIDAL";

    public string TidalClientId { get; init; } = string.Empty;

    public string TidalClientSecret { get; init; } = string.Empty;

    public string TidalCountryCode { get; init; } = "US";

    public string AppleAnimatedArtworkApiBaseUrl { get; init; } = "https://artwork.m8tec.top";

    public int AnimatedArtworkServerPort { get; init; } = 45831;

    public int AnimatedArtworkClipSeconds { get; init; }

    public string AnimatedArtworkPublicBaseUrl { get; init; } = string.Empty;

    public string CloudflaredPath { get; init; } = "cloudflared";

    public bool EnableCloudflaredAnimatedArtworkDevFallback { get; init; }

    public string ObjectStorageEndpoint { get; init; } = string.Empty;

    public string ObjectStorageRegion { get; init; } = string.Empty;

    public string ObjectStorageBucket { get; init; } = string.Empty;

    public string ObjectStorageAccessKeyId { get; init; } = string.Empty;

    public string ObjectStorageSecretAccessKey { get; init; } = string.Empty;

    public string ObjectStoragePublicBaseUrl { get; init; } = string.Empty;

    public string ObjectStoragePrefix { get; init; } = "animated-artwork";

    public bool ObjectStorageForcePathStyle { get; init; }

    public AnimatedArtworkOutputFormat AnimatedArtworkOutputFormat { get; init; } = AnimatedArtworkOutputFormat.Gif;

    public bool IsDiscoveryMode => AcceptedTidalAppIds.Length == 0;

    public bool HasObjectStorageConfiguration =>
        !string.IsNullOrWhiteSpace(ObjectStorageEndpoint)
        && !string.IsNullOrWhiteSpace(ObjectStorageRegion)
        && !string.IsNullOrWhiteSpace(ObjectStorageBucket)
        && !string.IsNullOrWhiteSpace(ObjectStorageAccessKeyId)
        && !string.IsNullOrWhiteSpace(ObjectStorageSecretAccessKey)
        && !string.IsNullOrWhiteSpace(ObjectStoragePublicBaseUrl);

    public static AppOptions Load(IConfiguration configuration)
    {
        var options = configuration.GetSection("App").Get<AppOptions>() ?? new AppOptions();
        return options.Normalize();
    }

    public AppOptions Normalize()
    {
        return new AppOptions
        {
            AcceptedTidalAppIds = NormalizeValues(AcceptedTidalAppIds),
            RejectedAppIds = NormalizeValues(RejectedAppIds),
            DiscordClientId = DiscordClientId.Trim(),
            DryRun = DryRun,
            StabilizationDelayMs = StabilizationDelayMs,
            PollIntervalMs = PollIntervalMs,
            SessionGoneGracePeriodMs = SessionGoneGracePeriodMs,
            EnableTimestamps = EnableTimestamps,
            EnableExternalArtworkUrls = EnableExternalArtworkUrls,
            ArtworkMode = ArtworkMode,
            EnableAppleAnimatedArtwork = EnableAppleAnimatedArtwork,
            AlbumDisplayMode = AlbumDisplayMode,
            EnableExactStreamProbe = EnableExactStreamProbe,
            ExactStreamDisplayMode = ExactStreamDisplayMode,
            ExactStreamFormatMode = ExactStreamFormatMode,
            ExactStreamRequireFreshCorrelation = ExactStreamRequireFreshCorrelation,
            ExactStreamFreshnessSeconds = NormalizeFreshnessSeconds(ExactStreamFreshnessSeconds),
            ExactStreamLogPath = NormalizeExactStreamLogPath(ExactStreamLogPath),
            StaticLargeImageKey = NormalizeStaticLargeImageKey(StaticLargeImageKey),
            StaticLargeImageText = NormalizeStaticLargeImageText(StaticLargeImageText),
            TidalClientId = TidalClientId.Trim(),
            TidalClientSecret = TidalClientSecret.Trim(),
            TidalCountryCode = NormalizeCountryCode(TidalCountryCode),
            AppleAnimatedArtworkApiBaseUrl = NormalizeAppleAnimatedArtworkApiBaseUrl(AppleAnimatedArtworkApiBaseUrl),
            AnimatedArtworkServerPort = NormalizeAnimatedArtworkServerPort(AnimatedArtworkServerPort),
            AnimatedArtworkClipSeconds = NormalizeAnimatedArtworkClipSeconds(AnimatedArtworkClipSeconds),
            AnimatedArtworkPublicBaseUrl = NormalizeAnimatedArtworkPublicBaseUrl(AnimatedArtworkPublicBaseUrl),
            CloudflaredPath = NormalizeCloudflaredPath(CloudflaredPath),
            EnableCloudflaredAnimatedArtworkDevFallback = EnableCloudflaredAnimatedArtworkDevFallback,
            ObjectStorageEndpoint = NormalizeObjectStorageEndpoint(ObjectStorageEndpoint),
            ObjectStorageRegion = NormalizeObjectStorageRegion(ObjectStorageRegion),
            ObjectStorageBucket = NormalizeObjectStorageBucket(ObjectStorageBucket),
            ObjectStorageAccessKeyId = ObjectStorageAccessKeyId.Trim(),
            ObjectStorageSecretAccessKey = ObjectStorageSecretAccessKey.Trim(),
            ObjectStoragePublicBaseUrl = NormalizeObjectStoragePublicBaseUrl(ObjectStoragePublicBaseUrl),
            ObjectStoragePrefix = NormalizeObjectStoragePrefix(ObjectStoragePrefix),
            ObjectStorageForcePathStyle = ObjectStorageForcePathStyle,
            AnimatedArtworkOutputFormat = AnimatedArtworkOutputFormat
        };
    }

    public IEnumerable<string> Validate()
    {
        if (PollIntervalMs <= 0)
        {
            yield return "PollIntervalMs must be greater than zero.";
        }

        if (StabilizationDelayMs < 0)
        {
            yield return "StabilizationDelayMs must be zero or greater.";
        }

        if (SessionGoneGracePeriodMs < 0)
        {
            yield return "SessionGoneGracePeriodMs must be zero or greater.";
        }

        if (!DryRun && string.IsNullOrWhiteSpace(DiscordClientId))
        {
            yield return "DiscordClientId is required when DryRun is false.";
        }
    }

    public AppOptions WithRuntimeMenuSettings(
        bool? dryRun = null,
        bool? enableTimestamps = null,
        bool? enableExternalArtworkUrls = null,
        ArtworkMode? artworkMode = null,
        bool? enableAppleAnimatedArtwork = null,
        AlbumDisplayMode? albumDisplayMode = null,
        bool? enableExactStreamProbe = null,
        ExactStreamDisplayMode? exactStreamDisplayMode = null,
        ExactStreamFormatMode? exactStreamFormatMode = null)
    {
        return new AppOptions
        {
            AcceptedTidalAppIds = AcceptedTidalAppIds,
            RejectedAppIds = RejectedAppIds,
            DiscordClientId = DiscordClientId,
            DryRun = dryRun ?? DryRun,
            StabilizationDelayMs = StabilizationDelayMs,
            PollIntervalMs = PollIntervalMs,
            SessionGoneGracePeriodMs = SessionGoneGracePeriodMs,
            EnableTimestamps = enableTimestamps ?? EnableTimestamps,
            EnableExternalArtworkUrls = enableExternalArtworkUrls ?? EnableExternalArtworkUrls,
            ArtworkMode = artworkMode ?? ArtworkMode,
            EnableAppleAnimatedArtwork = enableAppleAnimatedArtwork ?? EnableAppleAnimatedArtwork,
            AlbumDisplayMode = albumDisplayMode ?? AlbumDisplayMode,
            EnableExactStreamProbe = enableExactStreamProbe ?? EnableExactStreamProbe,
            ExactStreamDisplayMode = exactStreamDisplayMode ?? ExactStreamDisplayMode,
            ExactStreamFormatMode = exactStreamFormatMode ?? ExactStreamFormatMode,
            ExactStreamRequireFreshCorrelation = ExactStreamRequireFreshCorrelation,
            ExactStreamFreshnessSeconds = ExactStreamFreshnessSeconds,
            ExactStreamLogPath = ExactStreamLogPath,
            StaticLargeImageKey = StaticLargeImageKey,
            StaticLargeImageText = StaticLargeImageText,
            TidalClientId = TidalClientId,
            TidalClientSecret = TidalClientSecret,
            TidalCountryCode = TidalCountryCode,
            AppleAnimatedArtworkApiBaseUrl = AppleAnimatedArtworkApiBaseUrl,
            AnimatedArtworkServerPort = AnimatedArtworkServerPort,
            AnimatedArtworkClipSeconds = AnimatedArtworkClipSeconds,
            AnimatedArtworkPublicBaseUrl = AnimatedArtworkPublicBaseUrl,
            CloudflaredPath = CloudflaredPath,
            EnableCloudflaredAnimatedArtworkDevFallback = EnableCloudflaredAnimatedArtworkDevFallback,
            ObjectStorageEndpoint = ObjectStorageEndpoint,
            ObjectStorageRegion = ObjectStorageRegion,
            ObjectStorageBucket = ObjectStorageBucket,
            ObjectStorageAccessKeyId = ObjectStorageAccessKeyId,
            ObjectStorageSecretAccessKey = ObjectStorageSecretAccessKey,
            ObjectStoragePublicBaseUrl = ObjectStoragePublicBaseUrl,
            ObjectStoragePrefix = ObjectStoragePrefix,
            ObjectStorageForcePathStyle = ObjectStorageForcePathStyle,
            AnimatedArtworkOutputFormat = AnimatedArtworkOutputFormat
        }.Normalize();
    }

    private static string[] NormalizeValues(IEnumerable<string>? values)
    {
        return (values ?? [])
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim().ToLowerInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    private static string NormalizeCountryCode(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? "US"
            : value.Trim().ToUpperInvariant();
    }

    private static int NormalizeFreshnessSeconds(int value)
    {
        return value <= 0 ? 5 : value;
    }

    private static int NormalizeAnimatedArtworkServerPort(int value)
    {
        return value is > 0 and <= 65535 ? value : 45831;
    }

    private static int NormalizeAnimatedArtworkClipSeconds(int value)
    {
        if (value <= 0)
        {
            return 0;
        }

        return value;
    }

    private static string NormalizeExactStreamLogPath(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? AppPaths.GetDefaultTidalPlayerLogPath()
            : value.Trim();
    }

    private static string NormalizeStaticLargeImageKey(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? "tidal_logo"
            : value.Trim();
    }

    private static string NormalizeStaticLargeImageText(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? "TIDAL"
            : value.Trim();
    }

    private static string NormalizeAppleAnimatedArtworkApiBaseUrl(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? "https://artwork.m8tec.top"
            : value.Trim().TrimEnd('/');
    }

    private static string NormalizeAnimatedArtworkPublicBaseUrl(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : value.Trim().TrimEnd('/');
    }

    private static string NormalizeCloudflaredPath(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? "cloudflared"
            : value.Trim();
    }

    private static string NormalizeObjectStorageEndpoint(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : value.Trim().TrimEnd('/');
    }

    private static string NormalizeObjectStorageRegion(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : value.Trim();
    }

    private static string NormalizeObjectStorageBucket(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : value.Trim();
    }

    private static string NormalizeObjectStoragePublicBaseUrl(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : value.Trim().TrimEnd('/');
    }

    private static string NormalizeObjectStoragePrefix(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "animated-artwork";
        }

        return value.Trim().Trim('/');
    }
}
