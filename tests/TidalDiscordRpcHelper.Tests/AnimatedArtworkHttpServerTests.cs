namespace TidalDiscordRpcHelper.Tests;

public sealed class AnimatedArtworkHttpServerTests
{
    [Theory]
    [InlineData("/artwork/%2e%2e%5cprivate.txt")]
    [InlineData("/artwork/cover.gif%3astream")]
    [InlineData("/artwork/settings.json")]
    [InlineData("/artwork/folder/cover.gif")]
    [InlineData("/artwork/")]
    [InlineData("/other/cover.gif")]
    public void GetArtworkFileName_RejectsPathsOutsideFlatArtworkFiles(string requestPath)
    {
        Assert.Null(AnimatedArtworkHttpServer.GetArtworkFileName(requestPath));
    }

    [Theory]
    [InlineData("/artwork/cover.gif", "cover.gif")]
    [InlineData("/artwork/cover%20art.webp", "cover art.webp")]
    [InlineData("/ARTWORK/Cover.GIF", "Cover.GIF")]
    public void GetArtworkFileName_DecodesSupportedArtworkNames(string requestPath, string expected)
    {
        Assert.Equal(expected, AnimatedArtworkHttpServer.GetArtworkFileName(requestPath));
    }

    [Theory]
    [InlineData("cover.gif", "image/gif")]
    [InlineData("cover.webp", "image/webp")]
    [InlineData("cover.bin", "application/octet-stream")]
    public void GetContentType_ReturnsExpectedValue(string fileName, string expectedContentType)
    {
        var contentType = AnimatedArtworkHttpServer.GetContentType(fileName);

        Assert.Equal(expectedContentType, contentType);
    }
}
