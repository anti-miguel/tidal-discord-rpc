using Microsoft.Extensions.Configuration;

namespace TidalDiscordRpcHelper.Tests;

public sealed class AppOptionsTests
{
    [Theory]
    [InlineData(0, 0, 0, "PollIntervalMs")]
    [InlineData(-1, 0, 0, "PollIntervalMs")]
    [InlineData(1000, -1, 0, "StabilizationDelayMs")]
    [InlineData(1000, 0, -1, "SessionGoneGracePeriodMs")]
    public void Validate_RejectsInvalidTiming(int poll, int stabilization, int grace, string field)
    {
        var options = new AppOptions
        {
            PollIntervalMs = poll,
            StabilizationDelayMs = stabilization,
            SessionGoneGracePeriodMs = grace
        };

        Assert.Contains(options.Validate(), error => error.StartsWith(field, StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_AllowsZeroStabilizationAndGrace()
    {
        Assert.Empty(new AppOptions { StabilizationDelayMs = 0, SessionGoneGracePeriodMs = 0 }.Validate());
    }

    [Fact]
    public void Validate_ReturnsError_WhenLiveModeHasNoDiscordClientId()
    {
        var options = new AppOptions
        {
            DryRun = false,
            DiscordClientId = "",
            AcceptedTidalAppIds = ["tidal.exe"],
            RejectedAppIds = ["chrome.exe"]
        };

        var errors = options.Validate().ToArray();

        Assert.Contains(errors, error => error.Contains("DiscordClientId", StringComparison.Ordinal));
    }

    [Fact]
    public void IsDiscoveryMode_IsTrue_WhenAcceptedTidalAppIdsAreEmpty()
    {
        var options = new AppOptions
        {
            DryRun = true,
            AcceptedTidalAppIds = [],
            RejectedAppIds = ["chrome.exe"]
        };

        Assert.True(options.IsDiscoveryMode);
    }

    [Fact]
    public void Normalize_StandardizesRejectedAppIds()
    {
        var options = new AppOptions
        {
            DryRun = true,
            AcceptedTidalAppIds = [" TIDAL.EXE "],
            RejectedAppIds = [" Chrome.EXE ", "msedge.exe", ""]
        };

        var normalized = options.Normalize();

        Assert.Equal(["tidal.exe"], normalized.AcceptedTidalAppIds);
        Assert.Equal(["chrome.exe", "msedge.exe"], normalized.RejectedAppIds);
    }

    [Fact]
    public void Load_BindsExternalArtworkSettings_WhenConfigured()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["App:AcceptedTidalAppIds:0"] = " com.squirrel.TIDAL.TIDAL ",
                ["App:RejectedAppIds:0"] = " chrome.exe ",
                ["App:EnableExternalArtworkUrls"] = "true",
                ["App:ArtworkMode"] = "ExternalUrl",
                ["App:AlbumDisplayMode"] = "VisibleLine",
                ["App:StaticLargeImageKey"] = " tidal_logo ",
                ["App:StaticLargeImageText"] = " TIDAL ",
                ["App:TidalClientId"] = " tidal-client ",
                ["App:TidalClientSecret"] = " tidal-secret ",
                ["App:TidalCountryCode"] = " no "
            })
            .Build();

        var options = AppOptions.Load(configuration);

        Assert.True(options.EnableExternalArtworkUrls);
        Assert.Equal(ArtworkMode.ExternalUrl, options.ArtworkMode);
        Assert.Equal(AlbumDisplayMode.VisibleLine, options.AlbumDisplayMode);
        Assert.Equal("tidal_logo", options.StaticLargeImageKey);
        Assert.Equal("TIDAL", options.StaticLargeImageText);
        Assert.Equal("tidal-client", options.TidalClientId);
        Assert.Equal("tidal-secret", options.TidalClientSecret);
        Assert.Equal("NO", options.TidalCountryCode);
    }

    [Fact]
    public void WithRuntimeMenuSettings_UpdatesSelectedFields_AndPreservesCredentials()
    {
        var options = new AppOptions
        {
            AcceptedTidalAppIds = ["com.squirrel.tidal.tidal"],
            RejectedAppIds = ["chrome.exe"],
            DiscordClientId = "discord-app-id",
            DryRun = false,
            EnableTimestamps = true,
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            AlbumDisplayMode = AlbumDisplayMode.Hidden,
            EnableExactStreamProbe = true,
            ExactStreamDisplayMode = ExactStreamDisplayMode.TrayOnly,
            ExactStreamFormatMode = ExactStreamFormatMode.Compact,
            ExactStreamRequireFreshCorrelation = true,
            ExactStreamFreshnessSeconds = 5,
            ExactStreamLogPath = @"logs\player.log",
            StaticLargeImageKey = "tidal_logo",
            StaticLargeImageText = "TIDAL",
            TidalClientId = "tidal-client",
            TidalClientSecret = "tidal-secret",
            TidalCountryCode = "es"
        };

        var updated = options.WithRuntimeMenuSettings(
            dryRun: true,
            enableTimestamps: false,
            enableExternalArtworkUrls: false,
            artworkMode: ArtworkMode.StaticLogo,
            albumDisplayMode: AlbumDisplayMode.VisibleLine,
            enableExactStreamProbe: false,
            exactStreamDisplayMode: ExactStreamDisplayMode.Both,
            exactStreamFormatMode: ExactStreamFormatMode.Detailed);

        Assert.True(updated.DryRun);
        Assert.False(updated.EnableTimestamps);
        Assert.False(updated.EnableExternalArtworkUrls);
        Assert.Equal(ArtworkMode.StaticLogo, updated.ArtworkMode);
        Assert.Equal(AlbumDisplayMode.VisibleLine, updated.AlbumDisplayMode);
        Assert.False(updated.EnableExactStreamProbe);
        Assert.Equal(ExactStreamDisplayMode.Both, updated.ExactStreamDisplayMode);
        Assert.Equal(ExactStreamFormatMode.Detailed, updated.ExactStreamFormatMode);
        Assert.Equal("discord-app-id", updated.DiscordClientId);
        Assert.Equal("tidal-client", updated.TidalClientId);
        Assert.Equal("tidal-secret", updated.TidalClientSecret);
        Assert.Equal("ES", updated.TidalCountryCode);
    }

    [Fact]
    public void Load_BindsExactStreamSettings_WhenConfigured()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["App:AcceptedTidalAppIds:0"] = " com.squirrel.TIDAL.TIDAL ",
                ["App:RejectedAppIds:0"] = " chrome.exe ",
                ["App:EnableExactStreamProbe"] = "true",
                ["App:ExactStreamDisplayMode"] = "Both",
                ["App:ExactStreamFormatMode"] = "Detailed",
                ["App:ExactStreamRequireFreshCorrelation"] = "true",
                ["App:ExactStreamFreshnessSeconds"] = "7",
                ["App:ExactStreamLogPath"] = " logs\\player.log "
            })
            .Build();

        var options = AppOptions.Load(configuration);

        Assert.True(options.EnableExactStreamProbe);
        Assert.Equal(ExactStreamDisplayMode.Both, options.ExactStreamDisplayMode);
        Assert.Equal(ExactStreamFormatMode.Detailed, options.ExactStreamFormatMode);
        Assert.True(options.ExactStreamRequireFreshCorrelation);
        Assert.Equal(7, options.ExactStreamFreshnessSeconds);
        Assert.Equal(@"logs\player.log", options.ExactStreamLogPath);
    }

    [Fact]
    public void Load_BindsObjectStorageSettings_WhenConfigured()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["App:ObjectStorageEndpoint"] = " https://abc123.r2.cloudflarestorage.com ",
                ["App:ObjectStorageRegion"] = " auto ",
                ["App:ObjectStorageBucket"] = " tidal-rpc-artwork ",
                ["App:ObjectStorageAccessKeyId"] = " key-id ",
                ["App:ObjectStorageSecretAccessKey"] = " secret-key ",
                ["App:ObjectStoragePublicBaseUrl"] = " https://cdn.example.com/tidal ",
                ["App:ObjectStoragePrefix"] = " animated ",
                ["App:ObjectStorageForcePathStyle"] = "true",
                ["App:EnableCloudflaredAnimatedArtworkDevFallback"] = "true",
                ["App:AnimatedArtworkOutputFormat"] = "WebP"
            })
            .Build();

        var options = AppOptions.Load(configuration);

        Assert.Equal("https://abc123.r2.cloudflarestorage.com", options.ObjectStorageEndpoint);
        Assert.Equal("auto", options.ObjectStorageRegion);
        Assert.Equal("tidal-rpc-artwork", options.ObjectStorageBucket);
        Assert.Equal("key-id", options.ObjectStorageAccessKeyId);
        Assert.Equal("secret-key", options.ObjectStorageSecretAccessKey);
        Assert.Equal("https://cdn.example.com/tidal", options.ObjectStoragePublicBaseUrl);
        Assert.Equal("animated", options.ObjectStoragePrefix);
        Assert.True(options.ObjectStorageForcePathStyle);
        Assert.True(options.EnableCloudflaredAnimatedArtworkDevFallback);
        Assert.Equal(AnimatedArtworkOutputFormat.WebP, options.AnimatedArtworkOutputFormat);
    }

    [Fact]
    public void Load_BindsAnimatedArtworkClipSeconds_WhenConfigured()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["App:AnimatedArtworkClipSeconds"] = " 12 "
            })
            .Build();

        var options = AppOptions.Load(configuration);

        Assert.Equal(12, options.AnimatedArtworkClipSeconds);
    }
}
