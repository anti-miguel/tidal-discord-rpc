using System.Diagnostics;

public static class AnimatedArtworkConverter
{
    public const int CacheVersion = 4;
    private static readonly HttpClient PlaylistHttpClient = new();

    public static async Task ConvertPlaylistAsync(
        string playlistUrl,
        string outputPath,
        AnimatedArtworkOutputFormat outputFormat,
        int clipSeconds,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        string resolvedPlaylistUrl;
        using (ArtworkLatencyTrace.Current.Value?.Measure("playlist"))
            resolvedPlaylistUrl = await ResolvePlaylistUrlAsync(playlistUrl, cancellationToken);
        var temporaryPath = outputPath + ".partial" + Path.GetExtension(outputPath);
        var arguments = BuildArguments(resolvedPlaylistUrl, temporaryPath, outputFormat, clipSeconds);

        var psi = new ProcessStartInfo
        {
            FileName = "ffmpeg",
            Arguments = arguments,
            UseShellExecute = false,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        using var conversionTiming = ArtworkLatencyTrace.Current.Value?.Measure("ffmpeg");
        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start ffmpeg.");
        var errorTask = process.StandardError.ReadToEndAsync();
        try
        {
            await process.WaitForExitAsync(cancellationToken);
            await errorTask;
            if (process.ExitCode != 0 || !File.Exists(temporaryPath) || new FileInfo(temporaryPath).Length == 0)
                throw new InvalidOperationException($"Animated artwork conversion failed (exit {process.ExitCode}).");
            File.Move(temporaryPath, outputPath, overwrite: true);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(CancellationToken.None);
            }
            await errorTask;
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }

    private static async Task<string> ResolvePlaylistUrlAsync(string playlistUrl, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(playlistUrl, UriKind.Absolute, out var playlistUri)
            || !playlistUri.AbsolutePath.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase))
        {
            return playlistUrl;
        }

        try
        {
            var playlistContent = await PlaylistHttpClient.GetStringAsync(playlistUri, cancellationToken);
            return AnimatedArtworkPlaylistSelector.SelectPreferredVariantUrl(playlistUrl, playlistContent);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return playlistUrl;
        }
    }

    public static string BuildArguments(
        string playlistUrl,
        string outputPath,
        AnimatedArtworkOutputFormat outputFormat,
        int clipSeconds)
    {
        var clipArgument = clipSeconds > 0 ? $"-t {clipSeconds} " : string.Empty;
        return outputFormat switch
        {
            AnimatedArtworkOutputFormat.Gif =>
                $"-y -loglevel error {clipArgument}-i \"{playlistUrl}\" -vf \"fps=18,scale=384:384:force_original_aspect_ratio=decrease:flags=lanczos,pad=384:384:(ow-iw)/2:(oh-ih)/2:black@0,split[s0][s1];[s0]palettegen=max_colors=128[p];[s1][p]paletteuse=dither=bayer:bayer_scale=2\" -loop 0 -an \"{outputPath}\"",
            _ =>
                $"-y -loglevel error {clipArgument}-i \"{playlistUrl}\" -vf \"fps=18,scale=448:448:force_original_aspect_ratio=decrease:flags=lanczos,pad=448:448:(ow-iw)/2:(oh-ih)/2:black@0\" -loop 0 -an -c:v libwebp_anim -q:v 88 -compression_level 5 \"{outputPath}\""
        };
    }

    public static string SanitizeFileName(string value)
    {
        var invalidChars = Path.GetInvalidFileNameChars();
        var sanitized = new string(value.Select(ch => invalidChars.Contains(ch) ? '_' : ch).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(sanitized) ? Guid.NewGuid().ToString("N") : sanitized;
    }

    public static string GetFileExtension(AnimatedArtworkOutputFormat outputFormat)
        => outputFormat == AnimatedArtworkOutputFormat.Gif ? ".gif" : ".webp";

    public static string GetContentType(AnimatedArtworkOutputFormat outputFormat)
        => outputFormat == AnimatedArtworkOutputFormat.Gif ? "image/gif" : "image/webp";

    public static string BuildCacheFileName(
        string stableKey,
        AnimatedArtworkOutputFormat outputFormat,
        int clipSeconds)
    {
        var safeFileName = SanitizeFileName(stableKey);
        return $"{safeFileName}--{BuildVariantKey(outputFormat, clipSeconds)}{GetFileExtension(outputFormat)}";
    }

    public static string BuildVariantKey(
        AnimatedArtworkOutputFormat outputFormat,
        int clipSeconds)
    {
        var clipSegment = clipSeconds > 0 ? $"{clipSeconds}s" : "full";
        var formatSegment = outputFormat.ToString().ToLowerInvariant();
        return $"v{CacheVersion}--{formatSegment}--{clipSegment}";
    }
}
