using System.Net;
using System.Text;

namespace TidalDiscordRpcHelper.Tests;

public sealed class AppleAnimatedArtworkUrlResolverTests
{
    [Theory]
    [InlineData("Fixture Band", "Fixture Band", true)]
    [InlineData("Fixture Band", "Fixture Band Extended", false)]
    [InlineData("Fixture Band Extended", "Fixture Band", false)]
    [InlineData("Fixture Artist, Guest Artist", "Fixture Artist", true)]
    [InlineData("Fixture Artist FEAT. Guest Artist", "Guest Artist", true)]
    [InlineData("Fixture Artist featuring Guest Artist", "Guest Artist", true)]
    [InlineData("", "Fixture Artist", false)]
    public void IsArtistMatch_RequiresACompleteArtistName(string snapshot, string candidate, bool expected)
    {
        Assert.Equal(expected, AppleAnimatedArtworkUrlResolver.IsArtistMatch(snapshot, candidate));
    }

    [Fact]
    public async Task ResolveMetadataAsync_FallsBackToAppleSearch_WhenItunesAlbumSearchMissesExactAlbum()
    {
        var handler = new StubHttpMessageHandler(request =>
        {
            var url = request.RequestUri!.ToString();

            if (url.Contains("itunes.apple.com/search", StringComparison.Ordinal))
            {
                return JsonResponse("""
                {
                  "resultCount": 0,
                  "results": []
                }
                """);
            }

            if (url.Contains("music.apple.com/es/search?term=", StringComparison.OrdinalIgnoreCase))
            {
                return HtmlResponse("""
                <html><body>
                <a href="https://music.apple.com/es/album/los-sue%C3%B1os-de-nube/1234567890">Los Sueños De Nube</a>
                </body></html>
                """);
            }

            if (url.Contains("music.apple.com/es/album/", StringComparison.OrdinalIgnoreCase))
            {
                return HtmlResponse("""
                <html><head><script src="/assets/index-test.js"></script></head><body></body></html>
                """);
            }

            if (url.Contains("/assets/index-test.js", StringComparison.OrdinalIgnoreCase))
            {
                return JavaScriptResponse("""const token = "eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJ0ZXN0In0.signature";""");
            }

            if (url.Contains("amp-api.music.apple.com", StringComparison.OrdinalIgnoreCase))
            {
                return JsonResponse("""
                {
                  "data": [
                    {
                      "attributes": {
                        "artistName": "Fixture Artist Tau",
                        "name": "Los Sueños De Nube",
                        "editorialVideo": {
                          "motionDetailSquare": {
                            "video": "https://mvod.itunes.apple.com/itunes-assets/HLSVideo211/example/P841486037_default.m3u8"
                          }
                        }
                      }
                    }
                  ]
                }
                """);
            }

            throw new InvalidOperationException($"Unexpected URL: {url}");
        });

        var publisher = new FakeAnimatedArtworkPublisher("https://example.trycloudflare.com/artwork/fixture-artist-tau-los-suenos-de-nube.webp");
        var resolver = new AppleAnimatedArtworkUrlResolver(
            new HttpClient(handler),
            new AppOptions
            {
                EnableAppleAnimatedArtwork = true,
                TidalCountryCode = "ES"
            },
            publisher);

        var resolution = await resolver.ResolveMetadataAsync(new NowPlayingSnapshot(
            "Fe en Rebelion",
            "Fixture Artist Tau",
            "Los Sueños De Nube",
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(30),
            TimeSpan.FromMinutes(4),
            "com.squirrel.TIDAL.TIDAL",
            DateTimeOffset.UtcNow));

        Assert.Equal("https://example.trycloudflare.com/artwork/fixture-artist-tau-los-suenos-de-nube.webp", resolution.ArtworkUrl);
        Assert.Equal("apple-direct-animated-search", resolution.ArtworkSource);
        Assert.Equal("1234567890", resolution.MatchedAlbumId);
        Assert.Equal("https://mvod.itunes.apple.com/itunes-assets/HLSVideo211/example/P841486037_default.m3u8", publisher.PlaylistUrl);
        Assert.Equal("1234567890", publisher.StableKey);
    }

    [Fact]
    public async Task ResolveMetadataAsync_FallsBackToAppleSearch_WhenSnapshotTrackHasFeaturedArtistButAlbumArtistMatches()
    {
        var handler = new StubHttpMessageHandler(request =>
        {
            var url = request.RequestUri!.ToString();

            if (url.Contains("itunes.apple.com/search", StringComparison.Ordinal))
            {
                return JsonResponse("""
                {
                  "resultCount": 0,
                  "results": []
                }
                """);
            }

            if (url.Contains("music.apple.com/es/search?term=", StringComparison.OrdinalIgnoreCase))
            {
                return HtmlResponse("""
                <html><body>
                <a href="https://music.apple.com/es/album/los-sue%C3%B1os-de-nube/1234567890">Los Sueños De Nube</a>
                </body></html>
                """);
            }

            if (url.Contains("music.apple.com/es/album/", StringComparison.OrdinalIgnoreCase))
            {
                return HtmlResponse("""
                <html><head><script src="/assets/index-test.js"></script></head><body></body></html>
                """);
            }

            if (url.Contains("/assets/index-test.js", StringComparison.OrdinalIgnoreCase))
            {
                return JavaScriptResponse("""const token = "eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJ0ZXN0In0.signature";""");
            }

            if (url.Contains("amp-api.music.apple.com", StringComparison.OrdinalIgnoreCase))
            {
                return JsonResponse("""
                {
                  "data": [
                    {
                      "attributes": {
                        "artistName": "Fixture Artist Tau",
                        "name": "Los Sueños De Nube",
                        "editorialVideo": {
                          "motionDetailSquare": {
                            "video": "https://mvod.itunes.apple.com/itunes-assets/HLSVideo211/example/P841486037_default.m3u8"
                          }
                        }
                      }
                    }
                  ]
                }
                """);
            }

            throw new InvalidOperationException($"Unexpected URL: {url}");
        });

        var publisher = new FakeAnimatedArtworkPublisher("https://example.trycloudflare.com/artwork/fixture-artist-tau-los-suenos-de-nube.gif");
        var resolver = new AppleAnimatedArtworkUrlResolver(
            new HttpClient(handler),
            new AppOptions
            {
                EnableAppleAnimatedArtwork = true,
                TidalCountryCode = "ES"
            },
            publisher);

        var resolution = await resolver.ResolveMetadataAsync(new NowPlayingSnapshot(
            "Corazón De Nube",
            "Fixture Artist Tau, Fixture Artist Phi",
            "Los Sueños De Nube",
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(19),
            TimeSpan.FromMinutes(3.6),
            "com.squirrel.TIDAL.TIDAL",
            DateTimeOffset.UtcNow));

        Assert.Equal("https://example.trycloudflare.com/artwork/fixture-artist-tau-los-suenos-de-nube.gif", resolution.ArtworkUrl);
        Assert.Equal("apple-direct-animated-search", resolution.ArtworkSource);
        Assert.Equal("1234567890", resolution.MatchedAlbumId);
        Assert.Equal("https://mvod.itunes.apple.com/itunes-assets/HLSVideo211/example/P841486037_default.m3u8", publisher.PlaylistUrl);
        Assert.Equal("1234567890", publisher.StableKey);
    }

    [Fact]
    public async Task ResolveMetadataAsync_DoesNotUseAppleSearch_WhenReturnedAlbumDoesNotExactlyMatch()
    {
        var handler = new StubHttpMessageHandler(request =>
        {
            var url = request.RequestUri!.ToString();

            if (url.Contains("itunes.apple.com/search", StringComparison.Ordinal))
            {
                return JsonResponse("""
                {
                  "resultCount": 0,
                  "results": []
                }
                """);
            }

            if (url.Contains("music.apple.com/es/search?term=", StringComparison.OrdinalIgnoreCase))
            {
                return HtmlResponse("""
                <html><body>
                <a href="https://music.apple.com/es/album/los-sue%C3%B1os/1234567890">Los Sueños</a>
                </body></html>
                """);
            }

            if (url.Contains("music.apple.com/es/album/", StringComparison.OrdinalIgnoreCase))
            {
                return HtmlResponse("""
                <html><head><script src="/assets/index-test.js"></script></head><body></body></html>
                """);
            }

            if (url.Contains("/assets/index-test.js", StringComparison.OrdinalIgnoreCase))
            {
                return JavaScriptResponse("""const token = "eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJ0ZXN0In0.signature";""");
            }

            if (url.Contains("amp-api.music.apple.com", StringComparison.OrdinalIgnoreCase))
            {
                return JsonResponse("""
                {
                  "data": [
                    {
                      "attributes": {
                        "artistName": "Fixture Artist Tau",
                        "name": "Los Sueños",
                        "editorialVideo": {
                          "motionDetailSquare": {
                            "video": "https://mvod.itunes.apple.com/itunes-assets/HLSVideo211/example/P841486037_default.m3u8"
                          }
                        }
                      }
                    }
                  ]
                }
                """);
            }

            throw new InvalidOperationException($"Unexpected URL: {url}");
        });

        var publisher = new FakeAnimatedArtworkPublisher("https://example.trycloudflare.com/artwork/should-not-be-used.webp");
        var resolver = new AppleAnimatedArtworkUrlResolver(
            new HttpClient(handler),
            new AppOptions
            {
                EnableAppleAnimatedArtwork = true,
                TidalCountryCode = "ES"
            },
            publisher);

        var resolution = await resolver.ResolveMetadataAsync(new NowPlayingSnapshot(
            "Fe en Rebelion",
            "Fixture Artist Tau",
            "Los Sueños De Nube",
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(30),
            TimeSpan.FromMinutes(4),
            "com.squirrel.TIDAL.TIDAL",
            DateTimeOffset.UtcNow));

        Assert.Null(resolution.ArtworkUrl);
        Assert.Null(resolution.ArtworkSource);
        Assert.Null(publisher.PlaylistUrl);
    }

    [Fact]
    public async Task ResolveMetadataAsync_CachesByCanonicalAlbumKey_AcrossFeaturedArtistVariants()
    {
        var requestCount = 0;
        var handler = new StubHttpMessageHandler(request =>
        {
            requestCount++;
            var url = request.RequestUri!.ToString();

            if (url.Contains("itunes.apple.com/search", StringComparison.Ordinal))
            {
                return JsonResponse("""
                {
                  "resultCount": 0,
                  "results": []
                }
                """);
            }

            if (url.Contains("music.apple.com/es/search?term=", StringComparison.OrdinalIgnoreCase))
            {
                return HtmlResponse("""
                <html><body>
                <a href="https://music.apple.com/es/album/los-sue%C3%B1os-de-nube/1234567890">Los Sueños De Nube</a>
                </body></html>
                """);
            }

            if (url.Contains("music.apple.com/es/album/", StringComparison.OrdinalIgnoreCase))
            {
                return HtmlResponse("""
                <html><head><script src="/assets/index-test.js"></script></head><body></body></html>
                """);
            }

            if (url.Contains("/assets/index-test.js", StringComparison.OrdinalIgnoreCase))
            {
                return JavaScriptResponse("""const token = "eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJ0ZXN0In0.signature";""");
            }

            if (url.Contains("amp-api.music.apple.com", StringComparison.OrdinalIgnoreCase))
            {
                return JsonResponse("""
                {
                  "data": [
                    {
                      "attributes": {
                        "artistName": "Fixture Artist Tau",
                        "name": "Los Sueños De Nube",
                        "editorialVideo": {
                          "motionDetailSquare": {
                            "video": "https://mvod.itunes.apple.com/itunes-assets/HLSVideo211/example/P841486037_default.m3u8"
                          }
                        }
                      }
                    }
                  ]
                }
                """);
            }

            throw new InvalidOperationException($"Unexpected URL: {url}");
        });

        var publisher = new CountingAnimatedArtworkPublisher("https://example.trycloudflare.com/artwork/fixture-artist-tau-los-suenos-de-nube.webp");
        var resolver = new AppleAnimatedArtworkUrlResolver(
            new HttpClient(handler),
            new AppOptions
            {
                EnableAppleAnimatedArtwork = true,
                TidalCountryCode = "ES"
            },
            publisher);

        var first = await resolver.ResolveMetadataAsync(new NowPlayingSnapshot(
            "Corazón De Nube",
            "Fixture Artist Tau, Fixture Artist Phi",
            "Los Sueños De Nube",
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(19),
            TimeSpan.FromMinutes(3.6),
            "com.squirrel.TIDAL.TIDAL",
            DateTimeOffset.UtcNow));

        var second = await resolver.ResolveMetadataAsync(new NowPlayingSnapshot(
            "Una Lágrima En El Destino",
            "Fixture Artist Tau, Fixture Artist Chi",
            "Los Sueños De Nube",
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(20),
            TimeSpan.FromMinutes(3.6),
            "com.squirrel.TIDAL.TIDAL",
            DateTimeOffset.UtcNow));

        Assert.Equal("https://example.trycloudflare.com/artwork/fixture-artist-tau-los-suenos-de-nube.webp", first.ArtworkUrl);
        Assert.Equal(first.ArtworkUrl, second.ArtworkUrl);
        Assert.Equal(1, publisher.PublishCount);
        Assert.Equal(5, requestCount);
    }

    private static HttpResponseMessage JsonResponse(string json)
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
    }

    private static HttpResponseMessage HtmlResponse(string html)
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(html, Encoding.UTF8, "text/html")
        };
    }

    private static HttpResponseMessage JavaScriptResponse(string script)
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(script, Encoding.UTF8, "application/javascript")
        };
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> handler)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(handler(request));
    }

    private sealed class FakeAnimatedArtworkPublisher(string? resultUrl) : IAnimatedArtworkPublisher
    {
        public string? PlaylistUrl { get; private set; }

        public string? StableKey { get; private set; }

        public Task<string?> PublishSquareArtworkAsync(string playlistUrl, string stableKey, CancellationToken cancellationToken)
        {
            PlaylistUrl = playlistUrl;
            StableKey = stableKey;
            return Task.FromResult(resultUrl);
        }
    }

    private sealed class CountingAnimatedArtworkPublisher(string? resultUrl) : IAnimatedArtworkPublisher
    {
        public int PublishCount { get; private set; }

        public Task<string?> PublishSquareArtworkAsync(string playlistUrl, string stableKey, CancellationToken cancellationToken)
        {
            PublishCount++;
            return Task.FromResult(resultUrl);
        }
    }
}
