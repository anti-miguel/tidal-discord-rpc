using System.Text.Json;
using Microsoft.Extensions.Configuration;

public static class AppOptionsFileStore
{
    public static AppOptionsLoadResult Load(string configPath)
    {
        try
        {
            var configuration = new ConfigurationBuilder()
                .SetBasePath(Path.GetDirectoryName(Path.GetFullPath(configPath))!)
                .AddJsonFile(Path.GetFileName(configPath), optional: false, reloadOnChange: false)
                .Build();
            using var configurationLifetime = configuration as IDisposable;

            var options = AppOptions.Load(configuration);
            var errors = options.Validate().ToArray();
            return new AppOptionsLoadResult(options, errors);
        }
        catch (Exception ex)
        {
            return new AppOptionsLoadResult(null, [$"Failed to load config: {ex.Message}"]);
        }
    }

    public static void Save(string configPath, AppOptions options)
    {
        configPath = Path.GetFullPath(configPath);
        Directory.CreateDirectory(Path.GetDirectoryName(configPath)!);

        var payload = new
        {
            App = new
            {
                AcceptedTidalAppIds = options.AcceptedTidalAppIds,
                RejectedAppIds = options.RejectedAppIds,
                DiscordClientId = options.DiscordClientId,
                DryRun = options.DryRun,
                StabilizationDelayMs = options.StabilizationDelayMs,
                PollIntervalMs = options.PollIntervalMs,
                SessionGoneGracePeriodMs = options.SessionGoneGracePeriodMs,
                EnableTimestamps = options.EnableTimestamps,
                EnableExternalArtworkUrls = options.EnableExternalArtworkUrls,
                ArtworkMode = options.ArtworkMode.ToString(),
                EnableAppleAnimatedArtwork = options.EnableAppleAnimatedArtwork,
                AlbumDisplayMode = options.AlbumDisplayMode.ToString(),
                EnableExactStreamProbe = options.EnableExactStreamProbe,
                ExactStreamDisplayMode = options.ExactStreamDisplayMode.ToString(),
                ExactStreamFormatMode = options.ExactStreamFormatMode.ToString(),
                ExactStreamRequireFreshCorrelation = options.ExactStreamRequireFreshCorrelation,
                ExactStreamFreshnessSeconds = options.ExactStreamFreshnessSeconds,
                ExactStreamLogPath = options.ExactStreamLogPath,
                StaticLargeImageKey = options.StaticLargeImageKey,
                StaticLargeImageText = options.StaticLargeImageText,
                TidalClientId = options.TidalClientId,
                TidalClientSecret = options.TidalClientSecret,
                TidalCountryCode = options.TidalCountryCode,
                AppleAnimatedArtworkApiBaseUrl = options.AppleAnimatedArtworkApiBaseUrl,
                AnimatedArtworkServerPort = options.AnimatedArtworkServerPort,
                AnimatedArtworkClipSeconds = options.AnimatedArtworkClipSeconds,
                AnimatedArtworkPublicBaseUrl = options.AnimatedArtworkPublicBaseUrl,
                CloudflaredPath = options.CloudflaredPath,
                EnableCloudflaredAnimatedArtworkDevFallback = options.EnableCloudflaredAnimatedArtworkDevFallback,
                ObjectStorageEndpoint = options.ObjectStorageEndpoint,
                ObjectStorageRegion = options.ObjectStorageRegion,
                ObjectStorageBucket = options.ObjectStorageBucket,
                ObjectStorageAccessKeyId = options.ObjectStorageAccessKeyId,
                ObjectStorageSecretAccessKey = options.ObjectStorageSecretAccessKey,
                ObjectStoragePublicBaseUrl = options.ObjectStoragePublicBaseUrl,
                ObjectStoragePrefix = options.ObjectStoragePrefix,
                ObjectStorageForcePathStyle = options.ObjectStorageForcePathStyle,
                AnimatedArtworkOutputFormat = options.AnimatedArtworkOutputFormat.ToString()
            }
        };

        var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions
        {
            WriteIndented = true
        });

        var temporaryPath = configPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporaryPath, json);
            File.Move(temporaryPath, configPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }
}
