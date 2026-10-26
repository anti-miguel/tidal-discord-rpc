namespace TidalDiscordRpcHelper.Tests;

public sealed class AnimatedArtworkPlaylistSelectorTests
{
    [Fact]
    public void SelectPreferredVariantUrl_PicksConcreteSquareH264Stream_FromAppleMasterPlaylist()
    {
        const string masterUrl = "https://music.example.com/root/master.m3u8";
        const string playlist = """
#EXTM3U
#EXT-X-VERSION:7
#EXT-X-INDEPENDENT-SEGMENTS

#EXT-X-I-FRAME-STREAM-INF:AVERAGE-BANDWIDTH=189748,BANDWIDTH=191404,CODECS="avc1.64001f",RESOLUTION=486x486,URI="https://music.example.com/iframes-486.m3u8"
#EXT-X-I-FRAME-STREAM-INF:AVERAGE-BANDWIDTH=673088,BANDWIDTH=680788,CODECS="avc1.64001f",RESOLUTION=960x960,URI="https://music.example.com/iframes-960.m3u8"

#EXT-X-STREAM-INF:AVERAGE-BANDWIDTH=1955860,BANDWIDTH=2112011,VIDEO-RANGE=SDR,CLOSED-CAPTIONS=NONE,CODECS="avc1.64001f",FRAME-RATE=30.000,RESOLUTION=768x768
https://music.example.com/video-768.m3u8
#EXT-X-STREAM-INF:AVERAGE-BANDWIDTH=249335,BANDWIDTH=278691,VIDEO-RANGE=SDR,CLOSED-CAPTIONS=NONE,CODECS="avc1.64001f",FRAME-RATE=30.000,RESOLUTION=360x360
https://music.example.com/video-360.m3u8
#EXT-X-STREAM-INF:AVERAGE-BANDWIDTH=1889680,BANDWIDTH=2427275,VIDEO-RANGE=SDR,CLOSED-CAPTIONS=NONE,CODECS="hvc1.2.20000000.L123.B0",FRAME-RATE=30.000,RESOLUTION=768x768
https://music.example.com/video-hevc-768.m3u8
""";

        var resolved = AnimatedArtworkPlaylistSelector.SelectPreferredVariantUrl(masterUrl, playlist);

        Assert.Equal("https://music.example.com/video-768.m3u8", resolved);
    }

    [Fact]
    public void SelectPreferredVariantUrl_FallsBackToOriginalUrl_WhenPlaylistIsNotMaster()
    {
        const string playlistUrl = "https://music.example.com/video-768.m3u8";
        const string mediaPlaylist = """
#EXTM3U
#EXT-X-VERSION:7
#EXT-X-TARGETDURATION:6
#EXTINF:6.000000,
segment-1.mp4
#EXTINF:6.000000,
segment-2.mp4
""";

        var resolved = AnimatedArtworkPlaylistSelector.SelectPreferredVariantUrl(playlistUrl, mediaPlaylist);

        Assert.Equal(playlistUrl, resolved);
    }
}
