public static class AppPaths
{
    public static string GetAppDataRoot()
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "TidalDiscordRpcHelper");
    }

    public static string GetArtworkCacheDirectory()
    {
        return Path.Combine(GetAppDataRoot(), "Artwork");
    }

    public static string GetAnimatedArtworkDirectory()
    {
        return Path.Combine(GetAppDataRoot(), "AnimatedArtwork");
    }

    public static string GetAnimatedArtworkObjectStorageDirectory()
    {
        return Path.Combine(GetAnimatedArtworkDirectory(), "object-storage");
    }

    public static string GetAnimatedArtworkManifestPath()
    {
        return Path.Combine(GetAppDataRoot(), "animated-artwork-manifest.json");
    }

    public static string GetLogsDirectory()
    {
        return Path.Combine(GetAppDataRoot(), "Logs");
    }

    public static string GetLogFilePath()
    {
        return Path.Combine(GetLogsDirectory(), "TidalDiscordRpcHelper.log");
    }

    public static string GetDefaultTidalPlayerLogPath()
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "TIDAL",
            "Logs",
            "player.log");
    }
}
