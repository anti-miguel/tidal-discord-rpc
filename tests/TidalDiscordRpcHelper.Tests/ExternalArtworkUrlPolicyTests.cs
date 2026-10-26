namespace TidalDiscordRpcHelper.Tests;

public sealed class ExternalArtworkUrlPolicyTests
{
    [Theory]
    [InlineData("https://resources.tidal.com/images/abc/640x640.jpg", true)]
    [InlineData("https://cdn.example.com/cover.webp", true)]
    [InlineData("http://resources.tidal.com/images/abc/640x640.jpg", false)]
    [InlineData("file:///artwork/cover.jpg", false)]
    [InlineData("https://localhost/cover.jpg", false)]
    [InlineData("https://127.0.0.1/cover.jpg", false)]
    [InlineData("https://192.168.1.10/cover.jpg", false)]
    public void IsAllowedExternalArtworkUrl_ValidatesPublicHttpsUrls(string input, bool expected)
    {
        Assert.Equal(expected, ExternalArtworkUrlPolicy.IsAllowedExternalArtworkUrl(input));
    }
}
