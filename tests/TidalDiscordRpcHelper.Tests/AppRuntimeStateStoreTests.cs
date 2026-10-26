namespace TidalDiscordRpcHelper.Tests;

public sealed class AppRuntimeStateStoreTests
{
    [Fact]
    public void SetConfig_UpdatesModeIndicator()
    {
        var store = new AppRuntimeStateStore(@"fixtures\appsettings.json");

        store.SetConfig(new AppOptions
        {
            DryRun = false,
            AcceptedTidalAppIds = ["com.squirrel.tidal.tidal"],
            RejectedAppIds = ["chrome.exe"]
        });

        Assert.Equal("Live", store.Current.ModeIndicator);
        Assert.Equal(@"fixtures\appsettings.json", store.Current.ConfigPath);
    }

    [Fact]
    public void SetConfig_ReportsAppleAnimatedExperimentalMode_WhenEnabled()
    {
        var store = new AppRuntimeStateStore(@"fixtures\appsettings.json");

        store.SetConfig(new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.AppleAnimatedExperimental,
            EnableAppleAnimatedArtwork = true
        });

        Assert.Equal("Apple animated experimental mode enabled.", store.Current.ArtworkStatus);
    }

    [Fact]
    public void OnAcceptedSnapshot_UpdatesTrackFields_AndArtworkStatus()
    {
        var store = new AppRuntimeStateStore(@"fixtures\appsettings.json");

        store.OnAcceptedSnapshot(new NowPlayingSnapshot(
            "Track",
            "Artist",
            "Album",
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromMinutes(3),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 13, 18, 0, 0, TimeSpan.Zero),
            @"Artwork\cover.png",
            "https://resources.tidal.com/images/cover/1280x1280.jpg"));

        Assert.Equal("com.squirrel.TIDAL.TIDAL", store.Current.DetectedSourceAppId);
        Assert.Equal("Track", store.Current.TrackTitle);
        Assert.Equal("Artist", store.Current.ArtistName);
        Assert.Equal("Album", store.Current.AlbumTitle);
        Assert.Equal("Playing", store.Current.PlaybackState);
        Assert.Equal("External artwork URL resolved.", store.Current.ArtworkStatus);
    }

    [Fact]
    public void AppendLog_UpdatesDiscordStatus_FromKnownDiscordMessages()
    {
        var store = new AppRuntimeStateStore(@"fixtures\appsettings.json");

        store.AppendLog("[Discord RPC] IPC connection established.");
        store.AppendLog("[Discord RPC] Ready.");

        Assert.Equal("Ready", store.Current.DiscordStatus);
        Assert.Equal("Stopped", store.Current.RunningStatus);
    }

    [Fact]
    public void SetExactStreamStatus_UpdatesExactStreamFields()
    {
        var store = new AppRuntimeStateStore(@"fixtures\appsettings.json");

        store.SetExactStreamStatus("FLAC · 24-bit · 96.0 kHz", "player.log");

        Assert.Equal("FLAC · 24-bit · 96.0 kHz", store.Current.ExactStream);
        Assert.Equal("player.log", store.Current.ExactStreamSource);
    }
}
