using System.Text.Json;

namespace TidalDiscordRpcHelper.Tests;

public sealed class AppOptionsFileStoreTests
{
    [Fact]
    public void Save_PreservesExistingSettingsAndCleansTemporaryFile_WhenReplacementFails()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "appsettings.json");
            AppOptionsFileStore.Save(path, new AppOptions { PollIntervalMs = 1234 });
            var original = File.ReadAllText(path);
            using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var failure = Record.Exception(() => AppOptionsFileStore.Save(path, new AppOptions()));
                Assert.True(failure is IOException or UnauthorizedAccessException);
                Assert.Equal(original, File.ReadAllText(path));
                Assert.Single(Directory.GetFiles(directory.FullName));
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void Load_ReportsInvalidJsonWithoutThrowing()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "appsettings.json");
            File.WriteAllText(path, "{ malformed");
            var result = AppOptionsFileStore.Load(path);
            Assert.Null(result.Options);
            Assert.Single(result.Errors);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void Save_WritesMenuDrivenSettings_AndLoadRoundTripsThem()
    {
        var tempDirectory = Directory.CreateTempSubdirectory();
        try
        {
            var configPath = Path.Combine(tempDirectory.FullName, "appsettings.json");
            var options = new AppOptions
            {
                AcceptedTidalAppIds = ["com.squirrel.tidal.tidal"],
                RejectedAppIds = ["chrome.exe", "msedge.exe"],
                DiscordClientId = "discord-app-id",
                DryRun = false,
                StabilizationDelayMs = 1800,
                PollIntervalMs = 900,
                SessionGoneGracePeriodMs = 8000,
                EnableTimestamps = false,
                EnableExternalArtworkUrls = true,
                ArtworkMode = ArtworkMode.StaticCover,
                EnableAppleAnimatedArtwork = true,
                AlbumDisplayMode = AlbumDisplayMode.AssetHoverHint,
                EnableExactStreamProbe = true,
                ExactStreamDisplayMode = ExactStreamDisplayMode.Both,
                ExactStreamFormatMode = ExactStreamFormatMode.Detailed,
                ExactStreamRequireFreshCorrelation = true,
                ExactStreamFreshnessSeconds = 9,
                ExactStreamLogPath = @"logs\player.log",
                StaticLargeImageKey = "tidal_logo",
                StaticLargeImageText = "TIDAL",
                TidalClientId = "tidal-client",
                TidalClientSecret = "tidal-secret",
                TidalCountryCode = "es",
                ObjectStorageEndpoint = "https://abc123.r2.cloudflarestorage.com",
                ObjectStorageRegion = "auto",
                ObjectStorageBucket = "tidal-rpc-artwork",
                ObjectStorageAccessKeyId = "key-id",
                ObjectStorageSecretAccessKey = "secret-key",
                ObjectStoragePublicBaseUrl = "https://cdn.example.com/tidal",
                ObjectStoragePrefix = "animated",
                ObjectStorageForcePathStyle = true,
                EnableCloudflaredAnimatedArtworkDevFallback = true,
                AnimatedArtworkOutputFormat = AnimatedArtworkOutputFormat.Gif
            };

            AppOptionsFileStore.Save(configPath, options);

            using var document = JsonDocument.Parse(File.ReadAllText(configPath));
            var appElement = document.RootElement.GetProperty("App");
            Assert.Equal("StaticCover", appElement.GetProperty("ArtworkMode").GetString());
            Assert.True(appElement.GetProperty("EnableAppleAnimatedArtwork").GetBoolean());
            Assert.Equal("AssetHoverHint", appElement.GetProperty("AlbumDisplayMode").GetString());
            Assert.Equal("Both", appElement.GetProperty("ExactStreamDisplayMode").GetString());
            Assert.Equal("Detailed", appElement.GetProperty("ExactStreamFormatMode").GetString());
            Assert.False(appElement.GetProperty("DryRun").GetBoolean());
            Assert.False(appElement.GetProperty("EnableTimestamps").GetBoolean());
            Assert.Equal("https://abc123.r2.cloudflarestorage.com", appElement.GetProperty("ObjectStorageEndpoint").GetString());
            Assert.Equal("auto", appElement.GetProperty("ObjectStorageRegion").GetString());
            Assert.Equal("tidal-rpc-artwork", appElement.GetProperty("ObjectStorageBucket").GetString());
            Assert.Equal("key-id", appElement.GetProperty("ObjectStorageAccessKeyId").GetString());
            Assert.Equal("secret-key", appElement.GetProperty("ObjectStorageSecretAccessKey").GetString());
            Assert.Equal("https://cdn.example.com/tidal", appElement.GetProperty("ObjectStoragePublicBaseUrl").GetString());
            Assert.Equal("animated", appElement.GetProperty("ObjectStoragePrefix").GetString());
            Assert.True(appElement.GetProperty("ObjectStorageForcePathStyle").GetBoolean());
            Assert.True(appElement.GetProperty("EnableCloudflaredAnimatedArtworkDevFallback").GetBoolean());
            Assert.Equal("Gif", appElement.GetProperty("AnimatedArtworkOutputFormat").GetString());

            var loadResult = AppOptionsFileStore.Load(configPath);

            Assert.Empty(loadResult.Errors);
            Assert.NotNull(loadResult.Options);
            Assert.False(loadResult.Options!.DryRun);
            Assert.False(loadResult.Options.EnableTimestamps);
            Assert.True(loadResult.Options.EnableExternalArtworkUrls);
            Assert.Equal(ArtworkMode.StaticCover, loadResult.Options.ArtworkMode);
            Assert.True(loadResult.Options.EnableAppleAnimatedArtwork);
            Assert.Equal(AlbumDisplayMode.AssetHoverHint, loadResult.Options.AlbumDisplayMode);
            Assert.True(loadResult.Options.EnableExactStreamProbe);
            Assert.Equal(ExactStreamDisplayMode.Both, loadResult.Options.ExactStreamDisplayMode);
            Assert.Equal(ExactStreamFormatMode.Detailed, loadResult.Options.ExactStreamFormatMode);
            Assert.Equal(9, loadResult.Options.ExactStreamFreshnessSeconds);
            Assert.Equal(@"logs\player.log", loadResult.Options.ExactStreamLogPath);
            Assert.Equal("TIDAL", loadResult.Options.StaticLargeImageText);
            Assert.Equal("ES", loadResult.Options.TidalCountryCode);
            Assert.Equal("tidal-client", loadResult.Options.TidalClientId);
            Assert.Equal("tidal-secret", loadResult.Options.TidalClientSecret);
            Assert.Equal("https://abc123.r2.cloudflarestorage.com", loadResult.Options.ObjectStorageEndpoint);
            Assert.Equal("auto", loadResult.Options.ObjectStorageRegion);
            Assert.Equal("tidal-rpc-artwork", loadResult.Options.ObjectStorageBucket);
            Assert.Equal("key-id", loadResult.Options.ObjectStorageAccessKeyId);
            Assert.Equal("secret-key", loadResult.Options.ObjectStorageSecretAccessKey);
            Assert.Equal("https://cdn.example.com/tidal", loadResult.Options.ObjectStoragePublicBaseUrl);
            Assert.Equal("animated", loadResult.Options.ObjectStoragePrefix);
            Assert.True(loadResult.Options.ObjectStorageForcePathStyle);
            Assert.True(loadResult.Options.EnableCloudflaredAnimatedArtworkDevFallback);
            Assert.Equal(AnimatedArtworkOutputFormat.Gif, loadResult.Options.AnimatedArtworkOutputFormat);
        }
        finally
        {
            tempDirectory.Delete(recursive: true);
        }
    }
}
