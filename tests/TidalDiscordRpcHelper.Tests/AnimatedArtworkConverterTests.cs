namespace TidalDiscordRpcHelper.Tests;

public sealed class AnimatedArtworkConverterTests
{
    [Fact]
    public void BuildArguments_UsesConfiguredClipLength_ForGifOutput()
    {
        var arguments = AnimatedArtworkConverter.BuildArguments(
            "https://example.com/playlist.m3u8",
            @"fixtures\cover.gif",
            AnimatedArtworkOutputFormat.Gif,
            8);

        Assert.Contains("-t 8", arguments, StringComparison.Ordinal);
        Assert.Contains("palettegen", arguments, StringComparison.Ordinal);
        Assert.Contains("fps=18", arguments, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildArguments_UsesFullSourceDuration_WhenClipLengthIsZero()
    {
        var arguments = AnimatedArtworkConverter.BuildArguments(
            "https://example.com/playlist.m3u8",
            @"fixtures\cover.webp",
            AnimatedArtworkOutputFormat.WebP,
            0);

        Assert.DoesNotContain("-t ", arguments, StringComparison.Ordinal);
        Assert.Contains("libwebp_anim", arguments, StringComparison.Ordinal);
        Assert.Contains("fps=18", arguments, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildCacheFileName_EncodesVariantSettings()
    {
        var fileName = AnimatedArtworkConverter.BuildCacheFileName(
            "fixture-artist-tau--los-suenos-de-nube",
            AnimatedArtworkOutputFormat.Gif,
            0);

        Assert.Contains("fixture-artist-tau--los-suenos-de-nube", fileName, StringComparison.Ordinal);
        Assert.Contains("full", fileName, StringComparison.Ordinal);
        Assert.Contains("v", fileName, StringComparison.Ordinal);
        Assert.EndsWith(".gif", fileName, StringComparison.Ordinal);
    }
}
