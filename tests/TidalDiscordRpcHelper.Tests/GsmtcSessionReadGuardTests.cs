using System.Runtime.InteropServices;

namespace TidalDiscordRpcHelper.Tests;

public sealed class GsmtcSessionReadGuardTests
{
    [Fact]
    public async Task TryReadAsync_ReturnsObservation_WhenSessionReadSucceeds()
    {
        var expectedObservation = new SessionObservation(
            "com.squirrel.TIDAL.TIDAL",
            "Track",
            "Artist",
            null,
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromMinutes(3),
            new DateTimeOffset(2026, 5, 13, 15, 0, 0, TimeSpan.Zero));

        var result = await GsmtcSessionReadGuard.TryReadAsync(
            "com.squirrel.TIDAL.TIDAL",
            () => Task.FromResult<SessionObservation?>(expectedObservation));

        Assert.Same(expectedObservation, result);
    }

    [Fact]
    public async Task TryReadAsync_ReturnsNull_AndLogsDetailedWarning_WhenSessionReadThrowsComException()
    {
        var warnings = new List<string>();

        var result = await GsmtcSessionReadGuard.TryReadAsync(
            "308046B0AF4A39CB",
            () => throw new COMException(string.Empty, unchecked((int)0x8001010E)),
            warnings.Add);

        Assert.Null(result);
        var warning = Assert.Single(warnings);
        Assert.Contains("308046B0AF4A39CB", warning, StringComparison.Ordinal);
        Assert.Contains("COMException", warning, StringComparison.Ordinal);
        Assert.Contains("0x8001010E", warning, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("no message", warning, StringComparison.OrdinalIgnoreCase);
    }
}
