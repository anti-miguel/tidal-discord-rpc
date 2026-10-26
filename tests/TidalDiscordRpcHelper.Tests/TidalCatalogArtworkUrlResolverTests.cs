using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace TidalDiscordRpcHelper.Tests;

public sealed class TidalCatalogArtworkUrlResolverTests
{
    [Fact]
    public async Task ResolveAsync_PropagatesCallerCancellation_AndAllowsRetry()
    {
        var calls = 0;
        var handler = new StubHttpMessageHandler((_, ct) =>
        {
            calls++;
            ct.ThrowIfCancellationRequested();
            throw new HttpRequestException("Offline failure");
        });
        using var httpClient = new HttpClient(handler);
        var resolver = new TidalCatalogArtworkUrlResolver(httpClient, new AppOptions
        {
            TidalClientId = "placeholder",
            TidalClientSecret = "placeholder"
        });
        var snapshot = new NowPlayingSnapshot("Track", "Artist", null, SessionPlaybackState.Playing,
            null, null, "tidal.exe", DateTimeOffset.UtcNow);
        using var lifetime = new CancellationTokenSource();
        lifetime.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => resolver.ResolveAsync(snapshot, lifetime.Token));
        Assert.Null(await resolver.ResolveAsync(snapshot));
        Assert.True(calls > 0);
    }

    [Fact]
    public async Task ResolveAsync_ReturnsOfficialArtworkUrl_WhenSingleTrackMatchIsFound()
    {
        var handler = new StubHttpMessageHandler((request, cancellationToken) =>
        {
            var uri = request.RequestUri!.ToString();

            if (uri == "https://auth.tidal.com/v1/oauth2/token")
            {
                return CreateJsonResponse("""
                    {
                      "access_token": "test-token",
                      "token_type": "Bearer",
                      "expires_in": 3600
                    }
                    """);
            }

            if (uri.Contains("/searchResults/owls eye fixture artist alpha album/relationships/tracks?", StringComparison.OrdinalIgnoreCase))
            {
                Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
                Assert.Equal("test-token", request.Headers.Authorization?.Parameter);
                return CreateJsonResponse("""
                    {
                      "data": [
                        { "id": "track-1", "type": "tracks" }
                      ],
                      "included": [],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-1",
                        "type": "tracks",
                        "attributes": { "title": "owls eye" },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-1", "type": "albums" }] }
                        }
                      },
                      "included": [
                        {
                          "id": "artist-1",
                          "type": "artists",
                          "attributes": { "name": "fixture artist alpha" }
                        },
                        {
                          "id": "album-1",
                          "type": "albums",
                          "attributes": { "title": "album" },
                          "relationships": {
                            "coverArt": { "data": [{ "id": "art-1", "type": "artworks" }] }
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/albums/album-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "album-1",
                        "type": "albums",
                        "attributes": { "title": "album" },
                        "relationships": {
                          "coverArt": { "data": [{ "id": "art-1", "type": "artworks" }] }
                        }
                      },
                      "included": [
                        {
                          "id": "art-1",
                          "type": "artworks",
                          "attributes": {
                            "mediaType": "IMAGE",
                            "files": [
                              {
                                "href": "https://resources.tidal.com/images/abc/640x640.jpg",
                                "meta": { "width": 640, "height": 640 }
                              }
                            ]
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            throw new InvalidOperationException($"Unexpected request: {uri}");
        });

        using var httpClient = new HttpClient(handler);
        var resolver = new TidalCatalogArtworkUrlResolver(httpClient, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            TidalClientId = "client-id",
            TidalClientSecret = "client-secret",
            TidalCountryCode = "NO"
        });

        var url = await resolver.ResolveAsync(new NowPlayingSnapshot(
            "owls eye",
            "fixture artist alpha",
            "album",
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromMinutes(3),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 13, 17, 0, 0, TimeSpan.Zero)));

        Assert.Equal("https://resources.tidal.com/images/abc/640x640.jpg", url);
    }

    [Fact]
    public async Task ResolveMetadataAsync_ReturnsOfficialTrackAndArtistBrowseUrls_WhenMatchIsFound()
    {
        var handler = new StubHttpMessageHandler((request, cancellationToken) =>
        {
            var uri = request.RequestUri!.ToString();

            if (uri == "https://auth.tidal.com/v1/oauth2/token")
            {
                return CreateJsonResponse("""
                    {
                      "access_token": "test-token",
                      "token_type": "Bearer",
                      "expires_in": 3600
                    }
                    """);
            }

            if (uri.Contains("/searchResults/owls eye fixture artist alpha album/relationships/tracks?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": [
                        { "id": "track-1", "type": "tracks" }
                      ],
                      "included": [],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-1",
                        "type": "tracks",
                        "attributes": { "title": "owls eye" },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-1", "type": "albums" }] }
                        }
                      },
                      "included": [
                        {
                          "id": "artist-1",
                          "type": "artists",
                          "attributes": { "name": "fixture artist alpha" }
                        },
                        {
                          "id": "album-1",
                          "type": "albums",
                          "attributes": { "title": "album" }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/albums/album-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "album-1",
                        "type": "albums",
                        "attributes": { "title": "album" }
                      },
                      "included": [
                        {
                          "id": "art-1",
                          "type": "artworks",
                          "attributes": {
                            "mediaType": "IMAGE",
                            "files": [
                              {
                                "href": "https://resources.tidal.com/images/abc/640x640.jpg",
                                "meta": { "width": 640, "height": 640 }
                              }
                            ]
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            throw new InvalidOperationException($"Unexpected request: {uri}");
        });

        using var httpClient = new HttpClient(handler);
        var resolver = new TidalCatalogArtworkUrlResolver(httpClient, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            TidalClientId = "client-id",
            TidalClientSecret = "client-secret",
            TidalCountryCode = "NO"
        });

        var resolution = await resolver.ResolveMetadataAsync(new NowPlayingSnapshot(
            "owls eye",
            "fixture artist alpha",
            "album",
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromMinutes(3),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 13, 17, 0, 0, TimeSpan.Zero)));

        Assert.Equal("https://tidal.com/browse/track/track-1", resolution.TrackUrl);
        Assert.Equal("https://tidal.com/browse/artist/artist-1", resolution.ArtistUrl);
    }

    [Fact]
    public async Task ResolveMetadataAsync_FallsBackToVideoThumbnail_WhenTrackMatchIsUnavailable()
    {
        var handler = new StubHttpMessageHandler((request, cancellationToken) =>
        {
            var uri = request.RequestUri!.ToString();

            if (uri == "https://auth.tidal.com/v1/oauth2/token")
            {
                return CreateJsonResponse("""
                    {
                      "access_token": "test-token",
                      "token_type": "Bearer",
                      "expires_in": 3600
                    }
                    """);
            }

            if (uri.Contains("/relationships/tracks?", StringComparison.OrdinalIgnoreCase)
                && uri.Contains("Present", StringComparison.OrdinalIgnoreCase)
                && uri.Contains("Fixture Band Gamma", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": [],
                      "included": [],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/relationships/videos?", StringComparison.OrdinalIgnoreCase)
                && uri.Contains("Present", StringComparison.OrdinalIgnoreCase)
                && uri.Contains("Fixture Band Gamma", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": [
                        { "id": "video-1", "type": "videos" }
                      ],
                      "included": [],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/videos/video-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "video-1",
                        "type": "videos",
                        "attributes": {
                          "title": "Present Tense: Jonny, Thom & a CR78",
                          "duration": "PT5M26S"
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "thumbnailArt": { "data": [{ "id": "art-1", "type": "artworks" }] }
                        }
                      },
                      "included": [
                        {
                          "id": "artist-1",
                          "type": "artists",
                          "attributes": { "name": "Fixture Band Gamma" }
                        },
                        {
                          "id": "art-1",
                          "type": "artworks",
                          "attributes": {
                            "mediaType": "IMAGE",
                            "files": [
                              {
                                "href": "https://resources.tidal.com/images/presenttensevideo/1280x720.jpg",
                                "meta": { "width": 1280, "height": 720 }
                              }
                            ]
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            throw new InvalidOperationException($"Unexpected request: {uri}");
        });

        using var httpClient = new HttpClient(handler);
        var resolver = new TidalCatalogArtworkUrlResolver(httpClient, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            TidalClientId = "client-id",
            TidalClientSecret = "client-secret",
            TidalCountryCode = "ES"
        });

        var resolution = await resolver.ResolveMetadataAsync(new NowPlayingSnapshot(
            "Present Tense: Jonny, Thom & a CR78",
            "Fixture Band Gamma",
            null,
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(53),
            TimeSpan.FromSeconds(326),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 16, 9, 45, 0, TimeSpan.Zero)));

        Assert.Equal("https://resources.tidal.com/images/presenttensevideo/1280x720.jpg", resolution.ArtworkUrl);
        Assert.Null(resolution.AlbumTitle);
        Assert.Equal("Fixture Band Gamma", resolution.ArtistName);
        Assert.Equal("https://tidal.com/browse/video/video-1", resolution.TrackUrl);
        Assert.Equal("https://tidal.com/browse/artist/artist-1", resolution.ArtistUrl);
    }

    [Fact]
    public async Task ResolveMetadataAsync_ReturnsOfficialLinks_EvenWhenStaticLogoModeIsSelected()
    {
        var handler = new StubHttpMessageHandler((request, cancellationToken) =>
        {
            var uri = request.RequestUri!.ToString();

            if (uri == "https://auth.tidal.com/v1/oauth2/token")
            {
                return CreateJsonResponse("""
                    {
                      "access_token": "test-token",
                      "token_type": "Bearer",
                      "expires_in": 3600
                    }
                    """);
            }

            if (uri.Contains("/searchResults/owls eye fixture artist alpha album/relationships/tracks?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": [
                        { "id": "track-1", "type": "tracks" }
                      ],
                      "included": [],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-1",
                        "type": "tracks",
                        "attributes": { "title": "owls eye" },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-1", "type": "albums" }] }
                        }
                      },
                      "included": [
                        {
                          "id": "artist-1",
                          "type": "artists",
                          "attributes": { "name": "fixture artist alpha" }
                        },
                        {
                          "id": "album-1",
                          "type": "albums",
                          "attributes": { "title": "album" }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/albums/album-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "album-1",
                        "type": "albums",
                        "attributes": { "title": "album" }
                      },
                      "included": [],
                      "links": {}
                    }
                    """);
            }

            throw new InvalidOperationException($"Unexpected request: {uri}");
        });

        using var httpClient = new HttpClient(handler);
        var resolver = new TidalCatalogArtworkUrlResolver(httpClient, new AppOptions
        {
            EnableExternalArtworkUrls = false,
            ArtworkMode = ArtworkMode.StaticLogo,
            TidalClientId = "client-id",
            TidalClientSecret = "client-secret",
            TidalCountryCode = "NO"
        });

        var resolution = await resolver.ResolveMetadataAsync(new NowPlayingSnapshot(
            "owls eye",
            "fixture artist alpha",
            "album",
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromMinutes(3),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 13, 17, 0, 0, TimeSpan.Zero)));

        Assert.Equal("https://tidal.com/browse/track/track-1", resolution.TrackUrl);
        Assert.Equal("https://tidal.com/browse/artist/artist-1", resolution.ArtistUrl);
    }

    [Fact]
    public async Task ResolveMetadataAsync_ReturnsAlbumTitle_WhenSnapshotAlbumIsMissing()
    {
        var handler = new StubHttpMessageHandler((request, cancellationToken) =>
        {
            var uri = request.RequestUri!.ToString();

            if (uri == "https://auth.tidal.com/v1/oauth2/token")
            {
                return CreateJsonResponse("""
                    {
                      "access_token": "test-token",
                      "token_type": "Bearer",
                      "expires_in": 3600
                    }
                    """);
            }

            if (uri.Contains("/searchResults/", StringComparison.OrdinalIgnoreCase)
                && uri.Contains("/relationships/tracks?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": [
                        { "id": "track-1", "type": "tracks" }
                      ],
                      "included": [],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-1",
                        "type": "tracks",
                        "attributes": { "title": "Pana-vision" },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-1", "type": "albums" }] }
                        }
                      },
                      "included": [
                        {
                          "id": "artist-1",
                          "type": "artists",
                          "attributes": { "name": "Fixture Band Delta" }
                        },
                        {
                          "id": "album-1",
                          "type": "albums",
                          "attributes": { "title": "A Light for Attracting Attention" }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/albums/album-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "album-1",
                        "type": "albums",
                        "attributes": { "title": "A Light for Attracting Attention" }
                      },
                      "included": [
                        {
                          "id": "art-1",
                          "type": "artworks",
                          "attributes": {
                            "mediaType": "IMAGE",
                            "files": [
                              {
                                "href": "https://resources.tidal.com/images/pana/1280x1280.jpg",
                                "meta": { "width": 1280, "height": 1280 }
                              }
                            ]
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            throw new InvalidOperationException($"Unexpected request: {uri}");
        });

        using var httpClient = new HttpClient(handler);
        var resolver = new TidalCatalogArtworkUrlResolver(httpClient, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            TidalClientId = "client-id",
            TidalClientSecret = "client-secret",
            TidalCountryCode = "ES"
        });

        var resolution = await resolver.ResolveMetadataAsync(new NowPlayingSnapshot(
            "Pana-vision",
            "Fixture Band Delta",
            null,
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromMinutes(4),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 13, 17, 0, 0, TimeSpan.Zero)));

        Assert.Equal("A Light for Attracting Attention", resolution.AlbumTitle);
    }

    [Fact]
    public async Task ResolveMetadataAsync_ReturnsArtworkAndCanonicalArtists_WhenSnapshotArtistMatchesOneArtistInMultiArtistTrack()
    {
        var handler = new StubHttpMessageHandler((request, cancellationToken) =>
        {
            var uri = request.RequestUri!.ToString();

            if (uri == "https://auth.tidal.com/v1/oauth2/token")
            {
                return CreateJsonResponse("""
                    {
                      "access_token": "test-token",
                      "token_type": "Bearer",
                      "expires_in": 3600
                    }
                    """);
            }

            if (uri.Contains("/searchResults/glow worms fixture artist alpha/relationships/tracks?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": [
                        { "id": "track-1", "type": "tracks" }
                      ],
                      "included": [],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-1",
                        "type": "tracks",
                        "attributes": { "title": "glow worms" },
                        "relationships": {
                          "artists": {
                            "data": [
                              { "id": "artist-1", "type": "artists" },
                              { "id": "artist-2", "type": "artists" }
                            ]
                          },
                          "albums": { "data": [{ "id": "album-1", "type": "albums" }] }
                        }
                      },
                      "included": [
                        {
                          "id": "artist-1",
                          "type": "artists",
                          "attributes": { "name": "fixture artist alpha" }
                        },
                        {
                          "id": "artist-2",
                          "type": "artists",
                          "attributes": { "name": "Fixture Artist Beta" }
                        },
                        {
                          "id": "album-1",
                          "type": "albums",
                          "attributes": { "title": "glow worms" }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/albums/album-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "album-1",
                        "type": "albums",
                        "attributes": { "title": "glow worms" }
                      },
                      "included": [
                        {
                          "id": "art-1",
                          "type": "artworks",
                          "attributes": {
                            "mediaType": "IMAGE",
                            "files": [
                              {
                                "href": "https://resources.tidal.com/images/glow/1280x1280.jpg",
                                "meta": { "width": 1280, "height": 1280 }
                              }
                            ]
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            throw new InvalidOperationException($"Unexpected request: {uri}");
        });

        using var httpClient = new HttpClient(handler);
        var resolver = new TidalCatalogArtworkUrlResolver(httpClient, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            TidalClientId = "client-id",
            TidalClientSecret = "client-secret",
            TidalCountryCode = "ES"
        });

        var resolution = await resolver.ResolveMetadataAsync(new NowPlayingSnapshot(
            "glow worms",
            "fixture artist alpha",
            null,
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromMinutes(2),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 13, 17, 0, 0, TimeSpan.Zero)));

        Assert.Equal("https://resources.tidal.com/images/glow/1280x1280.jpg", resolution.ArtworkUrl);
        Assert.Equal("fixture artist alpha, Fixture Artist Beta", resolution.ArtistName);
    }

    [Fact]
    public async Task ResolveAsync_ReturnsNull_WhenMultipleDifferentAlbumsMatch()
    {
        var handler = new StubHttpMessageHandler((request, cancellationToken) =>
        {
            var uri = request.RequestUri!.ToString();

            if (uri == "https://auth.tidal.com/v1/oauth2/token")
            {
                return CreateJsonResponse("""
                    {
                      "access_token": "test-token",
                      "token_type": "Bearer",
                      "expires_in": 3600
                    }
                    """);
            }

            if (uri.Contains("/searchResults/owls eye fixture artist alpha/relationships/tracks?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": [
                        { "id": "track-1", "type": "tracks" },
                        { "id": "track-2", "type": "tracks" }
                      ],
                      "included": [],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-1",
                        "type": "tracks",
                        "attributes": { "title": "owls eye" },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-1", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "fixture artist alpha" } },
                        { "id": "album-1", "type": "albums", "attributes": { "title": "album a" } }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-2?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-2",
                        "type": "tracks",
                        "attributes": { "title": "owls eye" },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-2", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "fixture artist alpha" } },
                        { "id": "album-2", "type": "albums", "attributes": { "title": "album b" } }
                      ],
                      "links": {}
                    }
                    """);
            }

            throw new InvalidOperationException($"Unexpected request: {uri}");
        });

        using var httpClient = new HttpClient(handler);
        var resolver = new TidalCatalogArtworkUrlResolver(httpClient, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            TidalClientId = "client-id",
            TidalClientSecret = "client-secret",
            TidalCountryCode = "NO"
        });

        var url = await resolver.ResolveAsync(new NowPlayingSnapshot(
            "owls eye",
            "fixture artist alpha",
            null,
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromMinutes(3),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 13, 17, 0, 0, TimeSpan.Zero)));

        Assert.Null(url);
    }

    [Fact]
    public async Task ResolveMetadataAsync_PrefersOriginalSingle_WhenExactMatchesShareTheSameIsrc()
    {
        var handler = new StubHttpMessageHandler((request, cancellationToken) =>
        {
            var uri = request.RequestUri!.ToString();

            if (uri == "https://auth.tidal.com/v1/oauth2/token")
            {
                return CreateJsonResponse("""
                    {
                      "access_token": "test-token",
                      "token_type": "Bearer",
                      "expires_in": 3600
                    }
                    """);
            }

            if (uri.Contains("/searchResults/sunday Fixture Band Epsilon/relationships/tracks?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": [
                        { "id": "track-1", "type": "tracks" },
                        { "id": "track-2", "type": "tracks" }
                      ],
                      "included": [],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-1",
                        "type": "tracks",
                        "attributes": {
                          "title": "sunday",
                          "isrc": "GBUM71900716",
                          "popularity": 0.41
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-1", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Band Epsilon" } },
                        {
                          "id": "album-1",
                          "type": "albums",
                          "attributes": {
                            "title": "spaceships mixtape",
                            "albumType": "SINGLE",
                            "numberOfItems": 6,
                            "releaseDate": "2019-03-18"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-2?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-2",
                        "type": "tracks",
                        "attributes": {
                          "title": "sunday",
                          "isrc": "GBUM71900716",
                          "popularity": 0.13
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-2", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-2", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-2", "type": "artists", "attributes": { "name": "fixture band epsilon" } },
                        {
                          "id": "album-2",
                          "type": "albums",
                          "attributes": {
                            "title": "New Pop Hits",
                            "albumType": "ALBUM",
                            "numberOfItems": 30,
                            "releaseDate": "2022-03-18"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/albums/album-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "album-1",
                        "type": "albums",
                        "attributes": { "title": "spaceships mixtape" }
                      },
                      "included": [
                        {
                          "id": "art-1",
                          "type": "artworks",
                          "attributes": {
                            "mediaType": "IMAGE",
                            "files": [
                              {
                                "href": "https://resources.tidal.com/images/sunday/1280x1280.jpg",
                                "meta": { "width": 1280, "height": 1280 }
                              }
                            ]
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            throw new InvalidOperationException($"Unexpected request: {uri}");
        });

        using var httpClient = new HttpClient(handler);
        var resolver = new TidalCatalogArtworkUrlResolver(httpClient, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            TidalClientId = "client-id",
            TidalClientSecret = "client-secret",
            TidalCountryCode = "ES"
        });

        var resolution = await resolver.ResolveMetadataAsync(new NowPlayingSnapshot(
            "sunday",
            "Fixture Band Epsilon",
            null,
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromMinutes(3),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 13, 17, 0, 0, TimeSpan.Zero)));

        Assert.Equal("https://resources.tidal.com/images/sunday/1280x1280.jpg", resolution.ArtworkUrl);
        Assert.Equal("spaceships mixtape", resolution.AlbumTitle);
        Assert.Equal("Fixture Band Epsilon", resolution.ArtistName);
    }

    [Fact]
    public async Task ResolveMetadataAsync_PrefersSingle_WhenExactMatchesShareTheSameIsrcAndIncludeFeaturedArtists()
    {
        var handler = new StubHttpMessageHandler((request, cancellationToken) =>
        {
            var uri = request.RequestUri!.ToString();

            if (uri == "https://auth.tidal.com/v1/oauth2/token")
            {
                return CreateJsonResponse("""
                    {
                      "access_token": "test-token",
                      "token_type": "Bearer",
                      "expires_in": 3600
                    }
                    """);
            }

            if (uri.Contains("/searchResults/sangria Fixture Band Epsilon/relationships/tracks?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": [
                        { "id": "track-1", "type": "tracks" },
                        { "id": "track-2", "type": "tracks" }
                      ],
                      "included": [],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-1",
                        "type": "tracks",
                        "attributes": {
                          "title": "sangria",
                          "isrc": "GBUM71905743",
                          "popularity": 0.48
                        },
                        "relationships": {
                          "artists": {
                            "data": [
                              { "id": "artist-1", "type": "artists" },
                              { "id": "artist-2", "type": "artists" }
                            ]
                          },
                          "albums": { "data": [{ "id": "album-1", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Band Epsilon" } },
                        { "id": "artist-2", "type": "artists", "attributes": { "name": "Fixture Artist Zeta" } },
                        {
                          "id": "album-1",
                          "type": "albums",
                          "attributes": {
                            "title": "sangria",
                            "albumType": "SINGLE",
                            "numberOfItems": 1,
                            "releaseDate": "2019-11-07"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-2?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-2",
                        "type": "tracks",
                        "attributes": {
                          "title": "sangria",
                          "isrc": "GBUM71905743",
                          "popularity": 0.11
                        },
                        "relationships": {
                          "artists": {
                            "data": [
                              { "id": "artist-3", "type": "artists" },
                              { "id": "artist-4", "type": "artists" }
                            ]
                          },
                          "albums": { "data": [{ "id": "album-2", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-3", "type": "artists", "attributes": { "name": "fixture band epsilon" } },
                        { "id": "artist-4", "type": "artists", "attributes": { "name": "Fixture Artist Zeta" } },
                        {
                          "id": "album-2",
                          "type": "albums",
                          "attributes": {
                            "title": "Van Vibes",
                            "albumType": "ALBUM",
                            "numberOfItems": 33,
                            "releaseDate": "2021-08-29"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/albums/album-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "album-1",
                        "type": "albums",
                        "attributes": { "title": "sangria" }
                      },
                      "included": [
                        {
                          "id": "art-1",
                          "type": "artworks",
                          "attributes": {
                            "mediaType": "IMAGE",
                            "files": [
                              {
                                "href": "https://resources.tidal.com/images/sangria/1280x1280.jpg",
                                "meta": { "width": 1280, "height": 1280 }
                              }
                            ]
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            throw new InvalidOperationException($"Unexpected request: {uri}");
        });

        using var httpClient = new HttpClient(handler);
        var resolver = new TidalCatalogArtworkUrlResolver(httpClient, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            TidalClientId = "client-id",
            TidalClientSecret = "client-secret",
            TidalCountryCode = "ES"
        });

        var resolution = await resolver.ResolveMetadataAsync(new NowPlayingSnapshot(
            "sangria",
            "Fixture Band Epsilon",
            null,
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromMinutes(3),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 14, 8, 0, 0, TimeSpan.Zero)));

        Assert.Equal("https://resources.tidal.com/images/sangria/1280x1280.jpg", resolution.ArtworkUrl);
        Assert.Equal("sangria", resolution.AlbumTitle);
        Assert.Equal("Fixture Band Epsilon, Fixture Artist Zeta", resolution.ArtistName);
    }

    [Fact]
    public async Task ResolveMetadataAsync_PrefersEquivalentReleaseVariant_WhenExactMatchesDifferOnlyByParallelAlbumVariant()
    {
        var handler = new StubHttpMessageHandler((request, cancellationToken) =>
        {
            var uri = request.RequestUri!.ToString();

            if (uri == "https://auth.tidal.com/v1/oauth2/token")
            {
                return CreateJsonResponse("""
                    {
                      "access_token": "test-token",
                      "token_type": "Bearer",
                      "expires_in": 3600
                    }
                    """);
            }

            if (uri.Contains("/searchResults/Head Rush Fixture Artist Eta/relationships/tracks?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": [
                        { "id": "track-1", "type": "tracks" },
                        { "id": "track-2", "type": "tracks" }
                      ],
                      "included": [],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-1",
                        "type": "tracks",
                        "attributes": {
                          "title": "Head Rush",
                          "isrc": "USRC12401893",
                          "popularity": 0.29425432698855236
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-1", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Artist Eta" } },
                        {
                          "id": "album-1",
                          "type": "albums",
                          "attributes": {
                            "title": "Head Rush",
                            "albumType": "ALBUM",
                            "numberOfItems": 17,
                            "releaseDate": "2024-06-28"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-2?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-2",
                        "type": "tracks",
                        "attributes": {
                          "title": "Head Rush",
                          "isrc": "USRC12402129",
                          "popularity": 0.23194710910320282
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-2", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Artist Eta" } },
                        {
                          "id": "album-2",
                          "type": "albums",
                          "attributes": {
                            "title": "Head Rush",
                            "albumType": "ALBUM",
                            "numberOfItems": 17,
                            "releaseDate": "2024-06-28"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/albums/album-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "album-1",
                        "type": "albums",
                        "attributes": { "title": "Head Rush" }
                      },
                      "included": [
                        {
                          "id": "art-1",
                          "type": "artworks",
                          "attributes": {
                            "mediaType": "IMAGE",
                            "files": [
                              {
                                "href": "https://resources.tidal.com/images/head-rush/1280x1280.jpg",
                                "meta": { "width": 1280, "height": 1280 }
                              }
                            ]
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            throw new InvalidOperationException($"Unexpected request: {uri}");
        });

        using var httpClient = new HttpClient(handler);
        var resolver = new TidalCatalogArtworkUrlResolver(httpClient, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            TidalClientId = "client-id",
            TidalClientSecret = "client-secret",
            TidalCountryCode = "ES"
        });

        var resolution = await resolver.ResolveMetadataAsync(new NowPlayingSnapshot(
            "Head Rush",
            "Fixture Artist Eta",
            null,
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(8),
            TimeSpan.FromMinutes(4),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 14, 8, 0, 0, TimeSpan.Zero)));

        Assert.Equal("https://resources.tidal.com/images/head-rush/1280x1280.jpg", resolution.ArtworkUrl);
        Assert.Equal("Head Rush", resolution.AlbumTitle);
        Assert.Equal("Fixture Artist Eta", resolution.ArtistName);
    }

    [Fact]
    public async Task ResolveMetadataAsync_IgnoresVersionedRemixCandidate_WhenSnapshotMatchesBaseTrackTitle()
    {
        var handler = new StubHttpMessageHandler((request, cancellationToken) =>
        {
            var uri = request.RequestUri!.ToString();

            if (uri == "https://auth.tidal.com/v1/oauth2/token")
            {
                return CreateJsonResponse("""
                    {
                      "access_token": "test-token",
                      "token_type": "Bearer",
                      "expires_in": 3600
                    }
                    """);
            }

            if (uri.Contains("/searchResults/Let It Happen Fixture Band Theta/relationships/tracks?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": [
                        { "id": "track-1", "type": "tracks" },
                        { "id": "track-2", "type": "tracks" }
                      ],
                      "included": [],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-1",
                        "type": "tracks",
                        "attributes": {
                          "title": "Let It Happen",
                          "version": null,
                          "isrc": "AUUM71500292",
                          "popularity": 0.76
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-1", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Band Theta" } },
                        {
                          "id": "album-1",
                          "type": "albums",
                          "attributes": {
                            "title": "Currents",
                            "albumType": "ALBUM",
                            "numberOfItems": 13,
                            "releaseDate": "2015-07-17"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-2?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-2",
                        "type": "tracks",
                        "attributes": {
                          "title": "Let It Happen",
                          "version": "Soulwax Remix",
                          "isrc": "AUUM71501365",
                          "popularity": 0.60
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-2", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Band Theta" } },
                        {
                          "id": "album-2",
                          "type": "albums",
                          "attributes": {
                            "title": "Currents B-Sides & Remixes",
                            "albumType": "SINGLE",
                            "numberOfItems": 5,
                            "releaseDate": "2017-11-17"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/albums/album-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "album-1",
                        "type": "albums",
                        "attributes": { "title": "Currents" }
                      },
                      "included": [
                        {
                          "id": "art-1",
                          "type": "artworks",
                          "attributes": {
                            "mediaType": "IMAGE",
                            "files": [
                              {
                                "href": "https://resources.tidal.com/images/currents/1280x1280.jpg",
                                "meta": { "width": 1280, "height": 1280 }
                              }
                            ]
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            throw new InvalidOperationException($"Unexpected request: {uri}");
        });

        using var httpClient = new HttpClient(handler);
        var resolver = new TidalCatalogArtworkUrlResolver(httpClient, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            TidalClientId = "client-id",
            TidalClientSecret = "client-secret",
            TidalCountryCode = "ES"
        });

        var resolution = await resolver.ResolveMetadataAsync(new NowPlayingSnapshot(
            "Let It Happen",
            "Fixture Band Theta",
            null,
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(8),
            TimeSpan.FromMinutes(7),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 14, 9, 0, 0, TimeSpan.Zero)));

        Assert.Equal("https://resources.tidal.com/images/currents/1280x1280.jpg", resolution.ArtworkUrl);
        Assert.Equal("Currents", resolution.AlbumTitle);
        Assert.Equal("Fixture Band Theta", resolution.ArtistName);
    }

    [Fact]
    public async Task ResolveMetadataAsync_PrefersSingle_WhenExactMatchesUseDifferentIsrcsAcrossReleaseVariants()
    {
        var handler = new StubHttpMessageHandler((request, cancellationToken) =>
        {
            var uri = request.RequestUri!.ToString();

            if (uri == "https://auth.tidal.com/v1/oauth2/token")
            {
                return CreateJsonResponse("""
                    {
                      "access_token": "test-token",
                      "token_type": "Bearer",
                      "expires_in": 3600
                    }
                    """);
            }

            if (uri.Contains("/searchResults/skeletons fixture band epsilon/relationships/tracks?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": [
                        { "id": "track-1", "type": "tracks" },
                        { "id": "track-2", "type": "tracks" },
                        { "id": "track-3", "type": "tracks" },
                        { "id": "track-4", "type": "tracks" }
                      ],
                      "included": [],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-1",
                        "type": "tracks",
                        "attributes": {
                          "title": "skeletons",
                          "version": null,
                          "isrc": "GBUM72006405",
                          "duration": "PT2M58S",
                          "popularity": 0.3615544561222189
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-1", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "fixture band epsilon" } },
                        {
                          "id": "album-1",
                          "type": "albums",
                          "attributes": {
                            "title": "life's a beach",
                            "albumType": "ALBUM",
                            "numberOfItems": 12,
                            "releaseDate": "2021-05-28"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-2?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-2",
                        "type": "tracks",
                        "attributes": {
                          "title": "skeletons",
                          "version": null,
                          "isrc": "GBUM72006405",
                          "duration": "PT2M58S",
                          "popularity": 0.42623057082757226
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-2", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-2", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-2", "type": "artists", "attributes": { "name": "Fixture Band Epsilon" } },
                        {
                          "id": "album-2",
                          "type": "albums",
                          "attributes": {
                            "title": "skeletons",
                            "albumType": "SINGLE",
                            "numberOfItems": 4,
                            "releaseDate": "2021-04-13"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-3?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-3",
                        "type": "tracks",
                        "attributes": {
                          "title": "skeletons",
                          "version": null,
                          "isrc": "GBUM72102695",
                          "duration": "PT2M58S",
                          "popularity": 0.19415518641471863
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-3", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-3", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-3", "type": "artists", "attributes": { "name": "fixture band epsilon" } },
                        {
                          "id": "album-3",
                          "type": "albums",
                          "attributes": {
                            "title": "life's a beach",
                            "albumType": "ALBUM",
                            "numberOfItems": 12,
                            "releaseDate": "2021-05-28"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-4?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-4",
                        "type": "tracks",
                        "attributes": {
                          "title": "skeletons",
                          "version": "Y U QT remix",
                          "isrc": "GBUM72102791",
                          "duration": "PT2M58S",
                          "popularity": 0.11152791540527847
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-4", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-4", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-4", "type": "artists", "attributes": { "name": "Fixture Band Epsilon" } },
                        {
                          "id": "album-4",
                          "type": "albums",
                          "attributes": {
                            "title": "skeletons (Y U QT remix)",
                            "albumType": "SINGLE",
                            "numberOfItems": 5,
                            "releaseDate": "2021-04-13"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/albums/album-2?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "album-2",
                        "type": "albums",
                        "attributes": { "title": "skeletons" }
                      },
                      "included": [
                        {
                          "id": "art-1",
                          "type": "artworks",
                          "attributes": {
                            "mediaType": "IMAGE",
                            "files": [
                              {
                                "href": "https://resources.tidal.com/images/skeletons/1280x1280.jpg",
                                "meta": { "width": 1280, "height": 1280 }
                              }
                            ]
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            throw new InvalidOperationException($"Unexpected request: {uri}");
        });

        using var httpClient = new HttpClient(handler);
        var resolver = new TidalCatalogArtworkUrlResolver(httpClient, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            TidalClientId = "client-id",
            TidalClientSecret = "client-secret",
            TidalCountryCode = "ES"
        });

        var resolution = await resolver.ResolveMetadataAsync(new NowPlayingSnapshot(
            "skeletons",
            "fixture band epsilon",
            null,
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(4),
            TimeSpan.FromSeconds(178),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 14, 10, 34, 47, TimeSpan.Zero)));

        Assert.Equal("https://resources.tidal.com/images/skeletons/1280x1280.jpg", resolution.ArtworkUrl);
        Assert.Equal("skeletons", resolution.AlbumTitle);
        Assert.Equal("Fixture Band Epsilon", resolution.ArtistName);
    }

    [Fact]
    public async Task ResolveMetadataAsync_PrefersBestSingle_WhenFeaturedArtistTrackHasParallelSingleAndAlbumMatchesWithDifferentIsrcs()
    {
        var handler = new StubHttpMessageHandler((request, cancellationToken) =>
        {
            var uri = request.RequestUri!.ToString();

            if (uri == "https://auth.tidal.com/v1/oauth2/token")
            {
                return CreateJsonResponse("""
                    {
                      "access_token": "test-token",
                      "token_type": "Bearer",
                      "expires_in": 3600
                    }
                    """);
            }

            if (uri.Contains("/searchResults/ANTIFREEZE Fixture Band Epsilon/relationships/tracks?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": [
                        { "id": "track-1", "type": "tracks" },
                        { "id": "track-2", "type": "tracks" },
                        { "id": "track-3", "type": "tracks" }
                      ],
                      "included": [],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-1",
                        "type": "tracks",
                        "attributes": {
                          "title": "ANTIFREEZE",
                          "version": null,
                          "isrc": "GBUM72201569",
                          "duration": "PT3M29S",
                          "popularity": 0.2910838370091149
                        },
                        "relationships": {
                          "artists": {
                            "data": [
                              { "id": "artist-1", "type": "artists" },
                              { "id": "artist-2", "type": "artists" }
                            ]
                          },
                          "albums": { "data": [{ "id": "album-1", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Band Epsilon" } },
                        { "id": "artist-2", "type": "artists", "attributes": { "name": "Fixture Artist Iota" } },
                        {
                          "id": "album-1",
                          "type": "albums",
                          "attributes": {
                            "title": "ANTIFREEZE",
                            "albumType": "SINGLE",
                            "numberOfItems": 1,
                            "releaseDate": "2022-09-14"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-2?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-2",
                        "type": "tracks",
                        "attributes": {
                          "title": "ANTIFREEZE",
                          "version": null,
                          "isrc": "GBUM72202416",
                          "duration": "PT3M29S",
                          "popularity": 0.03313143573814574
                        },
                        "relationships": {
                          "artists": {
                            "data": [
                              { "id": "artist-3", "type": "artists" },
                              { "id": "artist-4", "type": "artists" }
                            ]
                          },
                          "albums": { "data": [{ "id": "album-2", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-3", "type": "artists", "attributes": { "name": "Fixture Band Epsilon" } },
                        { "id": "artist-4", "type": "artists", "attributes": { "name": "Fixture Artist Iota" } },
                        {
                          "id": "album-2",
                          "type": "albums",
                          "attributes": {
                            "title": "MAYBE IN ANOTHER LIFE...",
                            "albumType": "ALBUM",
                            "numberOfItems": 15,
                            "releaseDate": "2022-10-07"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-3?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-3",
                        "type": "tracks",
                        "attributes": {
                          "title": "ANTIFREEZE",
                          "version": null,
                          "isrc": "GBUM72202416",
                          "duration": "PT3M29S",
                          "popularity": 0.14850786328315735
                        },
                        "relationships": {
                          "artists": {
                            "data": [
                              { "id": "artist-5", "type": "artists" },
                              { "id": "artist-6", "type": "artists" }
                            ]
                          },
                          "albums": { "data": [{ "id": "album-3", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-5", "type": "artists", "attributes": { "name": "Fixture Band Epsilon" } },
                        { "id": "artist-6", "type": "artists", "attributes": { "name": "Fixture Artist Iota" } },
                        {
                          "id": "album-3",
                          "type": "albums",
                          "attributes": {
                            "title": "ANTIFREEZE",
                            "albumType": "SINGLE",
                            "numberOfItems": 1,
                            "releaseDate": "2022-09-14"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/albums/album-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "album-1",
                        "type": "albums",
                        "attributes": { "title": "ANTIFREEZE" }
                      },
                      "included": [
                        {
                          "id": "art-1",
                          "type": "artworks",
                          "attributes": {
                            "mediaType": "IMAGE",
                            "files": [
                              {
                                "href": "https://resources.tidal.com/images/antifreeze/1280x1280.jpg",
                                "meta": { "width": 1280, "height": 1280 }
                              }
                            ]
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            throw new InvalidOperationException($"Unexpected request: {uri}");
        });

        using var httpClient = new HttpClient(handler);
        var resolver = new TidalCatalogArtworkUrlResolver(httpClient, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            TidalClientId = "client-id",
            TidalClientSecret = "client-secret",
            TidalCountryCode = "ES"
        });

        var resolution = await resolver.ResolveMetadataAsync(new NowPlayingSnapshot(
            "ANTIFREEZE",
            "Fixture Band Epsilon",
            null,
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(209),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 14, 10, 34, 28, TimeSpan.Zero)));

        Assert.Equal("https://resources.tidal.com/images/antifreeze/1280x1280.jpg", resolution.ArtworkUrl);
        Assert.Equal("ANTIFREEZE", resolution.AlbumTitle);
        Assert.Equal("Fixture Band Epsilon, Fixture Artist Iota", resolution.ArtistName);
    }

    [Fact]
    public async Task ResolveMetadataAsync_PrefersEquivalentVariant_WhenDurationsDifferByOneSecondAcrossSingleAndAlbumVariants()
    {
        var handler = new StubHttpMessageHandler((request, cancellationToken) =>
        {
            var uri = request.RequestUri!.ToString();

            if (uri == "https://auth.tidal.com/v1/oauth2/token")
            {
                return CreateJsonResponse("""
                    {
                      "access_token": "test-token",
                      "token_type": "Bearer",
                      "expires_in": 3600
                    }
                    """);
            }

            if (uri.Contains("/searchResults/YUKON %28INTERLUDE%29 Fixture Artist Kappa/relationships/tracks?", StringComparison.OrdinalIgnoreCase)
                || uri.Contains("/searchResults/YUKON (INTERLUDE) Fixture Artist Kappa/relationships/tracks?", StringComparison.OrdinalIgnoreCase)
                || uri.Contains("/searchResults/YUKON%20%28INTERLUDE%29%20Fixture Artist Kappa/relationships/tracks?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": [
                        { "id": "track-1", "type": "tracks" },
                        { "id": "track-2", "type": "tracks" },
                        { "id": "track-3", "type": "tracks" }
                      ],
                      "included": [],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-1",
                        "type": "tracks",
                        "attributes": {
                          "title": "YUKON (INTERLUDE)",
                          "version": null,
                          "isrc": "USWB12203738",
                          "duration": "PT2M21S",
                          "popularity": 0.42189068396682644
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-1", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Artist Kappa" } },
                        {
                          "id": "album-1",
                          "type": "albums",
                          "attributes": {
                            "title": "SMITHEREENS",
                            "albumType": "ALBUM",
                            "numberOfItems": 9,
                            "releaseDate": "2022-11-04"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-2?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-2",
                        "type": "tracks",
                        "attributes": {
                          "title": "YUKON (INTERLUDE)",
                          "version": null,
                          "isrc": "USWB12203748",
                          "duration": "PT2M20S",
                          "popularity": 0.04608110776710783
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-2", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Artist Kappa" } },
                        {
                          "id": "album-2",
                          "type": "albums",
                          "attributes": {
                            "title": "YUKON (INTERLUDE)",
                            "albumType": "SINGLE",
                            "numberOfItems": 1,
                            "releaseDate": "2022-08-26"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-3?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-3",
                        "type": "tracks",
                        "attributes": {
                          "title": "YUKON (INTERLUDE)",
                          "version": null,
                          "isrc": "USWB12203749",
                          "duration": "PT2M20S",
                          "popularity": 0.03715459997845309
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-3", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Artist Kappa" } },
                        {
                          "id": "album-3",
                          "type": "albums",
                          "attributes": {
                            "title": "YUKON (INTERLUDE)",
                            "albumType": "SINGLE",
                            "numberOfItems": 1,
                            "releaseDate": "2022-08-26"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/albums/album-2?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "album-2",
                        "type": "albums",
                        "attributes": { "title": "YUKON (INTERLUDE)" }
                      },
                      "included": [
                        {
                          "id": "art-1",
                          "type": "artworks",
                          "attributes": {
                            "mediaType": "IMAGE",
                            "files": [
                              {
                                "href": "https://resources.tidal.com/images/yukon/1280x1280.jpg",
                                "meta": { "width": 1280, "height": 1280 }
                              }
                            ]
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            throw new InvalidOperationException($"Unexpected request: {uri}");
        });

        using var httpClient = new HttpClient(handler);
        var resolver = new TidalCatalogArtworkUrlResolver(httpClient, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            TidalClientId = "client-id",
            TidalClientSecret = "client-secret",
            TidalCountryCode = "ES"
        });

        var resolution = await resolver.ResolveMetadataAsync(new NowPlayingSnapshot(
            "YUKON (INTERLUDE)",
            "Fixture Artist Kappa",
            null,
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(141),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 14, 10, 42, 37, TimeSpan.Zero)));

        Assert.Equal("https://resources.tidal.com/images/yukon/1280x1280.jpg", resolution.ArtworkUrl);
        Assert.Equal("YUKON (INTERLUDE)", resolution.AlbumTitle);
        Assert.Equal("Fixture Artist Kappa", resolution.ArtistName);
    }

    [Fact]
    public async Task ResolveMetadataAsync_PrefersOriginalAlbum_WhenCompilationAndOriginalStudioTrackAreBothExactMatches()
    {
        var handler = new StubHttpMessageHandler((request, cancellationToken) =>
        {
            var uri = request.RequestUri!.ToString();

            if (uri == "https://auth.tidal.com/v1/oauth2/token")
            {
                return CreateJsonResponse("""
                    {
                      "access_token": "test-token",
                      "token_type": "Bearer",
                      "expires_in": 3600
                    }
                    """);
            }

            if (uri.Contains("/searchResults/Money For Nothing Fixture Band Lambda/relationships/tracks?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": [
                        { "id": "track-1", "type": "tracks" },
                        { "id": "track-2", "type": "tracks" },
                        { "id": "track-3", "type": "tracks" }
                      ],
                      "included": [],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-1",
                        "type": "tracks",
                        "attributes": {
                          "title": "Money For Nothing",
                          "version": null,
                          "isrc": "GBF088500674",
                          "duration": "PT8M24S",
                          "popularity": 0.8639391416801591
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-1", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Band Lambda" } },
                        {
                          "id": "album-1",
                          "type": "albums",
                          "attributes": {
                            "title": "The Best Of Fixture Band Lambda & Mark Knopfler - Private Investigations",
                            "albumType": "ALBUM",
                            "numberOfItems": 22,
                            "releaseDate": "2005-11-15"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-2?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-2",
                        "type": "tracks",
                        "attributes": {
                          "title": "Money For Nothing",
                          "version": null,
                          "isrc": "GBUM72300949",
                          "duration": "PT8M25S",
                          "popularity": 0.4988169845936252
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-2", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Band Lambda" } },
                        {
                          "id": "album-2",
                          "type": "albums",
                          "attributes": {
                            "title": "Brothers In Arms",
                            "albumType": "ALBUM",
                            "numberOfItems": 9,
                            "releaseDate": "1985-05-01"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-3?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-3",
                        "type": "tracks",
                        "attributes": {
                          "title": "Money For Nothing",
                          "version": "Edit",
                          "isrc": "GBF088890016",
                          "duration": "PT4M7S",
                          "popularity": 0.6652028648977892
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-3", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Band Lambda" } },
                        {
                          "id": "album-3",
                          "type": "albums",
                          "attributes": {
                            "title": "Sultans Of Swing - The Very Best Of Fixture Band Lambda",
                            "albumType": "ALBUM",
                            "numberOfItems": 23,
                            "releaseDate": "1998-11-10"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/albums/album-2?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "album-2",
                        "type": "albums",
                        "attributes": { "title": "Brothers In Arms" }
                      },
                      "included": [
                        {
                          "id": "art-1",
                          "type": "artworks",
                          "attributes": {
                            "mediaType": "IMAGE",
                            "files": [
                              {
                                "href": "https://resources.tidal.com/images/brothers/1280x1280.jpg",
                                "meta": { "width": 1280, "height": 1280 }
                              }
                            ]
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            throw new InvalidOperationException($"Unexpected request: {uri}");
        });

        using var httpClient = new HttpClient(handler);
        var resolver = new TidalCatalogArtworkUrlResolver(httpClient, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            TidalClientId = "client-id",
            TidalClientSecret = "client-secret",
            TidalCountryCode = "ES"
        });

        var resolution = await resolver.ResolveMetadataAsync(new NowPlayingSnapshot(
            "Money For Nothing",
            "Fixture Band Lambda",
            null,
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(504),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 14, 10, 43, 14, TimeSpan.Zero)));

        Assert.Equal("https://resources.tidal.com/images/brothers/1280x1280.jpg", resolution.ArtworkUrl);
        Assert.Equal("Brothers In Arms", resolution.AlbumTitle);
        Assert.Equal("Fixture Band Lambda", resolution.ArtistName);
    }

    [Fact]
    public async Task ResolveMetadataAsync_FallsBackToTopSearchRankedExactMatch_WhenSingleAndAlbumVariantsRemainAmbiguous()
    {
        var handler = new StubHttpMessageHandler((request, cancellationToken) =>
        {
            var uri = request.RequestUri!.ToString();

            if (uri == "https://auth.tidal.com/v1/oauth2/token")
            {
                return CreateJsonResponse("""
                    {
                      "access_token": "test-token",
                      "token_type": "Bearer",
                      "expires_in": 3600
                    }
                    """);
            }

            if (uri.Contains("/searchResults/Real Love Song Fixture Band Mu/relationships/tracks?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": [
                        { "id": "track-1", "type": "tracks" },
                        { "id": "track-2", "type": "tracks" },
                        { "id": "track-3", "type": "tracks" }
                      ],
                      "included": [],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-1",
                        "type": "tracks",
                        "attributes": {
                          "title": "Real Love Song",
                          "version": null,
                          "isrc": "GBARL2000647",
                          "duration": "PT3M43S",
                          "popularity": 0.4308032658061826
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-1", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Band Mu" } },
                        {
                          "id": "album-1",
                          "type": "albums",
                          "attributes": {
                            "title": "Real Love Song",
                            "albumType": "SINGLE",
                            "numberOfItems": 1,
                            "releaseDate": "2020-06-23"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-2?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-2",
                        "type": "tracks",
                        "attributes": {
                          "title": "Real Love Song",
                          "version": "Alternative Version",
                          "isrc": "GBARL2000827",
                          "duration": "PT3M37S",
                          "popularity": 0.22286133902732788
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-2", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Band Mu" } },
                        {
                          "id": "album-2",
                          "type": "albums",
                          "attributes": {
                            "title": "Real Love Song (Alternative Version)",
                            "albumType": "SINGLE",
                            "numberOfItems": 1,
                            "releaseDate": "2020-07-31"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-3?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-3",
                        "type": "tracks",
                        "attributes": {
                          "title": "Real Love Song",
                          "version": null,
                          "isrc": "GBARL2401423",
                          "duration": "PT3M43S",
                          "popularity": 0.27181819135671226
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-3", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Band Mu" } },
                        {
                          "id": "album-3",
                          "type": "albums",
                          "attributes": {
                            "title": "Moral Panic",
                            "albumType": "ALBUM",
                            "numberOfItems": 11,
                            "releaseDate": "2020-10-23"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/albums/album-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "album-1",
                        "type": "albums",
                        "attributes": { "title": "Real Love Song" }
                      },
                      "included": [
                        {
                          "id": "art-1",
                          "type": "artworks",
                          "attributes": {
                            "mediaType": "IMAGE",
                            "files": [
                              {
                                "href": "https://resources.tidal.com/images/reallovesong/1280x1280.jpg",
                                "meta": { "width": 1280, "height": 1280 }
                              }
                            ]
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            throw new InvalidOperationException($"Unexpected request: {uri}");
        });

        using var httpClient = new HttpClient(handler);
        var resolver = new TidalCatalogArtworkUrlResolver(httpClient, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            TidalClientId = "client-id",
            TidalClientSecret = "client-secret",
            TidalCountryCode = "ES"
        });

        var resolution = await resolver.ResolveMetadataAsync(new NowPlayingSnapshot(
            "Real Love Song",
            "Fixture Band Mu",
            null,
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(8),
            TimeSpan.FromSeconds(223),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 14, 10, 45, 44, TimeSpan.Zero)));

        Assert.Equal("https://resources.tidal.com/images/reallovesong/1280x1280.jpg", resolution.ArtworkUrl);
        Assert.Equal("Real Love Song", resolution.AlbumTitle);
        Assert.Equal("Fixture Band Mu", resolution.ArtistName);
    }

    [Fact]
    public async Task ResolveMetadataAsync_FallsBackToTopSearchRankedExactMatch_WhenMultipleExactLegacyReleasesExist()
    {
        var handler = new StubHttpMessageHandler((request, cancellationToken) =>
        {
            var uri = request.RequestUri!.ToString();

            if (uri == "https://auth.tidal.com/v1/oauth2/token")
            {
                return CreateJsonResponse("""
                    {
                      "access_token": "test-token",
                      "token_type": "Bearer",
                      "expires_in": 3600
                    }
                    """);
            }

            if (uri.Contains("/searchResults/Sister Golden Hair Fixture Band Nu/relationships/tracks?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": [
                        { "id": "track-1", "type": "tracks" },
                        { "id": "track-2", "type": "tracks" },
                        { "id": "track-3", "type": "tracks" },
                        { "id": "track-4", "type": "tracks" },
                        { "id": "track-5", "type": "tracks" }
                      ],
                      "included": [],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-1",
                        "type": "tracks",
                        "attributes": {
                          "title": "Sister Golden Hair",
                          "version": null,
                          "isrc": "USWB19901801",
                          "duration": "PT3M17S",
                          "popularity": 0.7352187210107269
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-1", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Band Nu" } },
                        {
                          "id": "album-1",
                          "type": "albums",
                          "attributes": {
                            "title": "Fixture Band Nu's Greatest Hits - History",
                            "albumType": "ALBUM",
                            "numberOfItems": 12,
                            "releaseDate": "1975-01-01"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-2?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-2",
                        "type": "tracks",
                        "attributes": {
                          "title": "Sister Golden Hair (Live)",
                          "version": null,
                          "isrc": "USWB11401602",
                          "duration": "PT3M27S",
                          "popularity": 0.23653649613638844
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-2", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Band Nu" } },
                        {
                          "id": "album-2",
                          "type": "albums",
                          "attributes": {
                            "title": "Live",
                            "albumType": "ALBUM",
                            "numberOfItems": 14,
                            "releaseDate": "1977-11-01"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-3?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-3",
                        "type": "tracks",
                        "attributes": {
                          "title": "Sister Golden Hair (Demo Version)",
                          "version": null,
                          "isrc": "USWB11900582",
                          "duration": "PT3M22S",
                          "popularity": 0.1583880147917615
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-3", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Band Nu" } },
                        {
                          "id": "album-3",
                          "type": "albums",
                          "attributes": {
                            "title": "50th Anniversary: The Collection",
                            "albumType": "ALBUM",
                            "numberOfItems": 50,
                            "releaseDate": "2019-07-12"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-4?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-4",
                        "type": "tracks",
                        "attributes": {
                          "title": "Sister Golden Hair",
                          "version": "Live at XM Performance Theater, Washington D.C - October 2005",
                          "isrc": "USA820600121",
                          "duration": "PT3M25S",
                          "popularity": 0.23663230044668487
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-4", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Band Nu" } },
                        {
                          "id": "album-4",
                          "type": "albums",
                          "attributes": {
                            "title": "Here & Now (Expanded Edition)",
                            "albumType": "ALBUM",
                            "numberOfItems": 24,
                            "releaseDate": "2007-01-16"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-5?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-5",
                        "type": "tracks",
                        "attributes": {
                          "title": "Sister Golden Hair",
                          "version": null,
                          "isrc": "GBHQK0803007",
                          "duration": "PT3M36S",
                          "popularity": 0.18090114051599768
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-5", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Band Nu" } },
                        {
                          "id": "album-5",
                          "type": "albums",
                          "attributes": {
                            "title": "Ventura Highway",
                            "albumType": "ALBUM",
                            "numberOfItems": 14,
                            "releaseDate": "2012-01-01"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/albums/album-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "album-1",
                        "type": "albums",
                        "attributes": { "title": "Fixture Band Nu's Greatest Hits - History" }
                      },
                      "included": [
                        {
                          "id": "art-1",
                          "type": "artworks",
                          "attributes": {
                            "mediaType": "IMAGE",
                            "files": [
                              {
                                "href": "https://resources.tidal.com/images/sistergoldenhair/1280x1280.jpg",
                                "meta": { "width": 1280, "height": 1280 }
                              }
                            ]
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            throw new InvalidOperationException($"Unexpected request: {uri}");
        });

        using var httpClient = new HttpClient(handler);
        var resolver = new TidalCatalogArtworkUrlResolver(httpClient, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            TidalClientId = "client-id",
            TidalClientSecret = "client-secret",
            TidalCountryCode = "ES"
        });

        var resolution = await resolver.ResolveMetadataAsync(new NowPlayingSnapshot(
            "Sister Golden Hair",
            "Fixture Band Nu",
            null,
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(8),
            TimeSpan.FromSeconds(199),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 14, 10, 49, 39, TimeSpan.Zero)));

        Assert.Equal("https://resources.tidal.com/images/sistergoldenhair/1280x1280.jpg", resolution.ArtworkUrl);
        Assert.Equal("Fixture Band Nu's Greatest Hits - History", resolution.AlbumTitle);
        Assert.Equal("Fixture Band Nu", resolution.ArtistName);
    }

    [Fact]
    public async Task ResolveMetadataAsync_MatchesOriginalAlbumTrack_WhenCatalogStoresRemasterInTitleText()
    {
        var handler = new StubHttpMessageHandler((request, cancellationToken) =>
        {
            var uri = request.RequestUri!.ToString();

            if (uri == "https://auth.tidal.com/v1/oauth2/token")
            {
                return CreateJsonResponse("""
                    {
                      "access_token": "test-token",
                      "token_type": "Bearer",
                      "expires_in": 3600
                    }
                    """);
            }

            if (uri.Contains("/searchResults/There Is a Light That Never Goes Out Fixture Band Xi/relationships/tracks?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": [
                        { "id": "track-1", "type": "tracks" },
                        { "id": "track-2", "type": "tracks" },
                        { "id": "track-3", "type": "tracks" }
                      ],
                      "included": [],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-1",
                        "type": "tracks",
                        "attributes": {
                          "title": "There Is a Light That Never Goes Out (2011 Remaster)",
                          "version": null,
                          "isrc": "GBCRL1100054",
                          "duration": "PT4M5S",
                          "popularity": 0.861732430461129
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-1", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Band Xi" } },
                        {
                          "id": "album-1",
                          "type": "albums",
                          "attributes": {
                            "title": "The Queen Is Dead",
                            "albumType": "ALBUM",
                            "numberOfItems": 10,
                            "releaseDate": "1986-06-16"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-2?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-2",
                        "type": "tracks",
                        "attributes": {
                          "title": "There Is a Light That Never Goes Out",
                          "version": null,
                          "isrc": "GBCRL1100054",
                          "duration": "PT4M5S",
                          "popularity": 0.22498517543850696
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-2", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Band Xi" } },
                        {
                          "id": "album-2",
                          "type": "albums",
                          "attributes": {
                            "title": "80's Essentials",
                            "albumType": "ALBUM",
                            "numberOfItems": 50,
                            "releaseDate": "2024-02-28"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-3?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-3",
                        "type": "tracks",
                        "attributes": {
                          "title": "There Is a Light That Never Goes Out",
                          "version": null,
                          "isrc": "GBCRL1100054",
                          "duration": "PT4M5S",
                          "popularity": 0.15248685567123668
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-3", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Band Xi" } },
                        {
                          "id": "album-3",
                          "type": "albums",
                          "attributes": {
                            "title": "tired, trying, crying",
                            "albumType": "ALBUM",
                            "numberOfItems": 21,
                            "releaseDate": "2025-03-11"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/albums/album-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "album-1",
                        "type": "albums",
                        "attributes": { "title": "The Queen Is Dead" }
                      },
                      "included": [
                        {
                          "id": "art-1",
                          "type": "artworks",
                          "attributes": {
                            "mediaType": "IMAGE",
                            "files": [
                              {
                                "href": "https://resources.tidal.com/images/thequeenisdead/1280x1280.jpg",
                                "meta": { "width": 1280, "height": 1280 }
                              }
                            ]
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            throw new InvalidOperationException($"Unexpected request: {uri}");
        });

        using var httpClient = new HttpClient(handler);
        var resolver = new TidalCatalogArtworkUrlResolver(httpClient, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            TidalClientId = "client-id",
            TidalClientSecret = "client-secret",
            TidalCountryCode = "ES"
        });

        var resolution = await resolver.ResolveMetadataAsync(new NowPlayingSnapshot(
            "There Is a Light That Never Goes Out",
            "Fixture Band Xi",
            null,
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(13),
            TimeSpan.FromSeconds(244),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 14, 10, 54, 27, TimeSpan.Zero)));

        Assert.Equal("https://resources.tidal.com/images/thequeenisdead/1280x1280.jpg", resolution.ArtworkUrl);
        Assert.Equal("The Queen Is Dead", resolution.AlbumTitle);
        Assert.Equal("Fixture Band Xi", resolution.ArtistName);
    }

    [Fact]
    public async Task ResolveMetadataAsync_RetriesWithSimplifiedTitleSearch_WhenDecoratedTitleSearchMissesCanonicalTrack()
    {
        var handler = new StubHttpMessageHandler((request, cancellationToken) =>
        {
            var uri = request.RequestUri!.ToString();

            if (uri == "https://auth.tidal.com/v1/oauth2/token")
            {
                return CreateJsonResponse("""
                    {
                      "access_token": "test-token",
                      "token_type": "Bearer",
                      "expires_in": 3600
                    }
                    """);
            }

            if (uri.Contains("/searchResults/Sunflower", StringComparison.OrdinalIgnoreCase)
                && uri.Contains("Spider-Verse", StringComparison.OrdinalIgnoreCase)
                && uri.Contains("Fixture Artist Sigma/relationships/tracks?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": [
                        { "id": "cover-1", "type": "tracks" },
                        { "id": "cover-2", "type": "tracks" }
                      ],
                      "included": [],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/searchResults/Fixture Artist Sigma Sunflower", StringComparison.OrdinalIgnoreCase)
                && uri.Contains("Spider-Verse", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": [
                        { "id": "cover-1", "type": "tracks" },
                        { "id": "cover-2", "type": "tracks" }
                      ],
                      "included": [],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/searchResults/Sunflower", StringComparison.OrdinalIgnoreCase)
                && !uri.Contains("Spider-Verse", StringComparison.OrdinalIgnoreCase)
                && uri.Contains("Fixture Artist Sigma/relationships/tracks?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": [
                        { "id": "track-1", "type": "tracks" },
                        { "id": "track-2", "type": "tracks" }
                      ],
                      "included": [],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/cover-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "cover-1",
                        "type": "tracks",
                        "attributes": {
                          "title": "Sunflower (Spider-Man: Into the Spider-Verse)",
                          "version": null,
                          "isrc": "AUXN21811561",
                          "duration": "PT2M35S",
                          "popularity": 0.08831129106911763
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-cover-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-cover-1", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-cover-1", "type": "artists", "attributes": { "name": "Fixture Artist Pi" } },
                        {
                          "id": "album-cover-1",
                          "type": "albums",
                          "attributes": {
                            "title": "Sunflower (Spider-Man: Into the Spider-Verse)",
                            "albumType": "SINGLE",
                            "numberOfItems": 1,
                            "releaseDate": "2018-10-24"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/cover-2?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "cover-2",
                        "type": "tracks",
                        "attributes": {
                          "title": "Sunflower - Spider-Man: Into the Spider-Verse",
                          "version": null,
                          "isrc": "USA2P1938738",
                          "duration": "PT2M43S",
                          "popularity": 0.14885927456666942
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-cover-2", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-cover-2", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-cover-2", "type": "artists", "attributes": { "name": "Fixture Band Omicron" } },
                        {
                          "id": "album-cover-2",
                          "type": "albums",
                          "attributes": {
                            "title": "8-Bit Hits 2019",
                            "albumType": "ALBUM",
                            "numberOfItems": 9,
                            "releaseDate": "2019-07-26"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-1",
                        "type": "tracks",
                        "attributes": {
                          "title": "Sunflower",
                          "version": "Spider-Man: Into the Spider-Verse",
                          "isrc": "AUBN21811561",
                          "duration": "PT2M38S",
                          "popularity": 0.8050488303509608
                        },
                        "relationships": {
                          "artists": {
                            "data": [
                              { "id": "artist-1", "type": "artists" },
                              { "id": "artist-2", "type": "artists" }
                            ]
                          },
                          "albums": { "data": [{ "id": "album-1", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Artist Sigma" } },
                        { "id": "artist-2", "type": "artists", "attributes": { "name": "Fixture Artist Upsilon" } },
                        {
                          "id": "album-1",
                          "type": "albums",
                          "attributes": {
                            "title": "Spider-Man: Into the Spider-Verse (Soundtrack From & Inspired by the Motion Picture)",
                            "albumType": "ALBUM",
                            "numberOfItems": 13,
                            "releaseDate": "2018-12-14"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-2?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-2",
                        "type": "tracks",
                        "attributes": {
                          "title": "Sunflower",
                          "version": "From \"Spider-Man: Into the Spider-Verse\" Soundtrack",
                          "isrc": "USUM71814888",
                          "duration": "PT2M39S",
                          "popularity": 0.4804931648810145
                        },
                        "relationships": {
                          "artists": {
                            "data": [
                              { "id": "artist-1", "type": "artists" },
                              { "id": "artist-2", "type": "artists" }
                            ]
                          },
                          "albums": { "data": [{ "id": "album-2", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Artist Sigma" } },
                        { "id": "artist-2", "type": "artists", "attributes": { "name": "Fixture Artist Upsilon" } },
                        {
                          "id": "album-2",
                          "type": "albums",
                          "attributes": {
                            "title": "Sunflower (From \"Spider-Man: Into the Spider-Verse\" Soundtrack)",
                            "albumType": "SINGLE",
                            "numberOfItems": 1,
                            "releaseDate": "2018-10-18"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/albums/album-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "album-1",
                        "type": "albums",
                        "attributes": { "title": "Spider-Man: Into the Spider-Verse (Soundtrack From & Inspired by the Motion Picture)" }
                      },
                      "included": [
                        {
                          "id": "art-1",
                          "type": "artworks",
                          "attributes": {
                            "mediaType": "IMAGE",
                            "files": [
                              {
                                "href": "https://resources.tidal.com/images/sunflower/1280x1280.jpg",
                                "meta": { "width": 1280, "height": 1280 }
                              }
                            ]
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            throw new InvalidOperationException($"Unexpected request: {uri}");
        });

        using var httpClient = new HttpClient(handler);
        var resolver = new TidalCatalogArtworkUrlResolver(httpClient, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            TidalClientId = "client-id",
            TidalClientSecret = "client-secret",
            TidalCountryCode = "ES"
        });

        var resolution = await resolver.ResolveMetadataAsync(new NowPlayingSnapshot(
            "Sunflower (Spider-Man: Into the Spider-Verse)",
            "Fixture Artist Sigma",
            null,
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(158),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 14, 11, 1, 57, TimeSpan.Zero)));

        Assert.Equal("https://resources.tidal.com/images/sunflower/1280x1280.jpg", resolution.ArtworkUrl);
        Assert.Equal("Spider-Man: Into the Spider-Verse (Soundtrack From & Inspired by the Motion Picture)", resolution.AlbumTitle);
        Assert.Equal("Fixture Artist Sigma, Fixture Artist Upsilon", resolution.ArtistName);
    }

    [Fact]
    public async Task ResolveMetadataAsync_RetriesWithArtistFirstSearch_WhenTitleFirstSearchMissesCommonTrackName()
    {
        var handler = new StubHttpMessageHandler((request, cancellationToken) =>
        {
            var uri = request.RequestUri!.ToString();

            if (uri == "https://auth.tidal.com/v1/oauth2/token")
            {
                return CreateJsonResponse("""
                    {
                      "access_token": "test-token",
                      "token_type": "Bearer",
                      "expires_in": 3600
                    }
                    """);
            }

            if (uri.Contains("/searchResults/For Real Fixture Artist Rho/relationships/tracks?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": [
                        { "id": "noise-1", "type": "tracks" },
                        { "id": "noise-2", "type": "tracks" }
                      ],
                      "included": [],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/searchResults/Fixture Artist Rho For Real/relationships/tracks?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": [
                        { "id": "track-1", "type": "tracks" },
                        { "id": "track-2", "type": "tracks" }
                      ],
                      "included": [],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/noise-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "noise-1",
                        "type": "tracks",
                        "attributes": {
                          "title": "XO Tour Llif3",
                          "version": null,
                          "isrc": "USAT21700684",
                          "duration": "PT3M3S",
                          "popularity": 0.7383382590007045
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-noise-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-noise-1", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-noise-1", "type": "artists", "attributes": { "name": "Fixture Artist Rho" } },
                        {
                          "id": "album-noise-1",
                          "type": "albums",
                          "attributes": {
                            "title": "XO Tour Llif3",
                            "albumType": "SINGLE",
                            "numberOfItems": 1,
                            "releaseDate": "2017-03-24"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/noise-2?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "noise-2",
                        "type": "tracks",
                        "attributes": {
                          "title": "20 Min",
                          "version": null,
                          "isrc": "USAT21704166",
                          "duration": "PT3M41S",
                          "popularity": 0.7024666483098796
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-noise-2", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-noise-2", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-noise-2", "type": "artists", "attributes": { "name": "Fixture Artist Rho" } },
                        {
                          "id": "album-noise-2",
                          "type": "albums",
                          "attributes": {
                            "title": "Luv Is Rage 2 (Deluxe)",
                            "albumType": "ALBUM",
                            "numberOfItems": 20,
                            "releaseDate": "2017-08-25"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-1",
                        "type": "tracks",
                        "attributes": {
                          "title": "For Real",
                          "version": null,
                          "isrc": "USAT21704163",
                          "duration": "PT2M57S",
                          "popularity": 0.36144229466149297
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-1", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Artist Rho" } },
                        {
                          "id": "album-1",
                          "type": "albums",
                          "attributes": {
                            "title": "Luv Is Rage 2",
                            "albumType": "ALBUM",
                            "numberOfItems": 16,
                            "releaseDate": "2017-08-25"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-2?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-2",
                        "type": "tracks",
                        "attributes": {
                          "title": "For Real",
                          "version": null,
                          "isrc": "USAT21704163",
                          "duration": "PT2M57S",
                          "popularity": 0.08352323392507348
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-2", "type": "albums" }] }
                        }
                      },
                      "included": [
                        { "id": "artist-1", "type": "artists", "attributes": { "name": "Fixture Artist Rho" } },
                        {
                          "id": "album-2",
                          "type": "albums",
                          "attributes": {
                            "title": "Luv Is Rage 2 (Deluxe)",
                            "albumType": "ALBUM",
                            "numberOfItems": 20,
                            "releaseDate": "2017-08-25"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/albums/album-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "album-1",
                        "type": "albums",
                        "attributes": { "title": "Luv Is Rage 2" }
                      },
                      "included": [
                        {
                          "id": "art-1",
                          "type": "artworks",
                          "attributes": {
                            "mediaType": "IMAGE",
                            "files": [
                              {
                                "href": "https://resources.tidal.com/images/forreal/1280x1280.jpg",
                                "meta": { "width": 1280, "height": 1280 }
                              }
                            ]
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            throw new InvalidOperationException($"Unexpected request: {uri}");
        });

        using var httpClient = new HttpClient(handler);
        var resolver = new TidalCatalogArtworkUrlResolver(httpClient, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            TidalClientId = "client-id",
            TidalClientSecret = "client-secret",
            TidalCountryCode = "ES"
        });

        var resolution = await resolver.ResolveMetadataAsync(new NowPlayingSnapshot(
            "For Real",
            "Fixture Artist Rho",
            null,
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(177),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 14, 11, 10, 36, TimeSpan.Zero)));

        Assert.Equal("https://resources.tidal.com/images/forreal/1280x1280.jpg", resolution.ArtworkUrl);
        Assert.Equal("Luv Is Rage 2", resolution.AlbumTitle);
        Assert.Equal("Fixture Artist Rho", resolution.ArtistName);
    }

    [Fact]
    public async Task ResolveMetadataAsync_RetriesTransientAlbumArtworkFailures_AndEventuallyReturnsArtwork()
    {
        var albumRequestCount = 0;

        var handler = new StubHttpMessageHandler((request, cancellationToken) =>
        {
            var uri = request.RequestUri!.ToString();

            if (uri == "https://auth.tidal.com/v1/oauth2/token")
            {
                return CreateJsonResponse("""
                    {
                      "access_token": "test-token",
                      "token_type": "Bearer",
                      "expires_in": 3600
                    }
                    """);
            }

            if (uri.Contains("/searchResults/skeletons fixture band epsilon/relationships/tracks?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": [
                        { "id": "track-1", "type": "tracks" }
                      ],
                      "included": [],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-1",
                        "type": "tracks",
                        "attributes": {
                          "title": "skeletons",
                          "isrc": "GBUM72006405",
                          "duration": "PT2M59S",
                          "popularity": 0.42
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-1", "type": "albums" }] }
                        }
                      },
                      "included": [
                        {
                          "id": "artist-1",
                          "type": "artists",
                          "attributes": { "name": "Fixture Band Epsilon" }
                        },
                        {
                          "id": "album-1",
                          "type": "albums",
                          "attributes": {
                            "title": "skeletons",
                            "albumType": "SINGLE",
                            "numberOfItems": 4,
                            "releaseDate": "2021-04-13"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/albums/album-1?", StringComparison.OrdinalIgnoreCase))
            {
                albumRequestCount++;
                if (albumRequestCount == 1)
                {
                    return CreateResponse(HttpStatusCode.TooManyRequests);
                }

                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "album-1",
                        "type": "albums",
                        "attributes": { "title": "skeletons" }
                      },
                      "included": [
                        {
                          "id": "art-1",
                          "type": "artworks",
                          "attributes": {
                            "mediaType": "IMAGE",
                            "files": [
                              {
                                "href": "https://resources.tidal.com/images/skeletons/1280x1280.jpg",
                                "meta": { "width": 1280, "height": 1280 }
                              }
                            ]
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            throw new InvalidOperationException($"Unexpected request: {uri}");
        });

        using var httpClient = new HttpClient(handler);
        var resolver = new TidalCatalogArtworkUrlResolver(httpClient, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            TidalClientId = "client-id",
            TidalClientSecret = "client-secret",
            TidalCountryCode = "ES"
        });

        var resolution = await resolver.ResolveMetadataAsync(new NowPlayingSnapshot(
            "skeletons",
            "fixture band epsilon",
            null,
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(6),
            TimeSpan.FromSeconds(178),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 14, 10, 34, 47, TimeSpan.Zero)));

        Assert.Equal("https://resources.tidal.com/images/skeletons/1280x1280.jpg", resolution.ArtworkUrl);
        Assert.Equal("skeletons", resolution.AlbumTitle);
        Assert.Equal("Fixture Band Epsilon", resolution.ArtistName);
        Assert.Equal(2, albumRequestCount);
    }

    [Fact]
    public async Task ResolveMetadataAsync_DoesNotCacheNullResolution_WhenTransientFailuresExhaustRetries()
    {
        var albumRequestCount = 0;

        var handler = new StubHttpMessageHandler((request, cancellationToken) =>
        {
            var uri = request.RequestUri!.ToString();

            if (uri == "https://auth.tidal.com/v1/oauth2/token")
            {
                return CreateJsonResponse("""
                    {
                      "access_token": "test-token",
                      "token_type": "Bearer",
                      "expires_in": 3600
                    }
                    """);
            }

            if (uri.Contains("/searchResults/skeletons fixture band epsilon/relationships/tracks?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": [
                        { "id": "track-1", "type": "tracks" }
                      ],
                      "included": [],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/tracks/track-1?", StringComparison.OrdinalIgnoreCase))
            {
                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "track-1",
                        "type": "tracks",
                        "attributes": {
                          "title": "skeletons",
                          "isrc": "GBUM72006405",
                          "duration": "PT2M59S",
                          "popularity": 0.42
                        },
                        "relationships": {
                          "artists": { "data": [{ "id": "artist-1", "type": "artists" }] },
                          "albums": { "data": [{ "id": "album-1", "type": "albums" }] }
                        }
                      },
                      "included": [
                        {
                          "id": "artist-1",
                          "type": "artists",
                          "attributes": { "name": "Fixture Band Epsilon" }
                        },
                        {
                          "id": "album-1",
                          "type": "albums",
                          "attributes": {
                            "title": "skeletons",
                            "albumType": "SINGLE",
                            "numberOfItems": 4,
                            "releaseDate": "2021-04-13"
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            if (uri.Contains("/albums/album-1?", StringComparison.OrdinalIgnoreCase))
            {
                albumRequestCount++;
                if (albumRequestCount <= 3)
                {
                    return CreateResponse(HttpStatusCode.InternalServerError);
                }

                return CreateJsonResponse("""
                    {
                      "data": {
                        "id": "album-1",
                        "type": "albums",
                        "attributes": { "title": "skeletons" }
                      },
                      "included": [
                        {
                          "id": "art-1",
                          "type": "artworks",
                          "attributes": {
                            "mediaType": "IMAGE",
                            "files": [
                              {
                                "href": "https://resources.tidal.com/images/skeletons/1280x1280.jpg",
                                "meta": { "width": 1280, "height": 1280 }
                              }
                            ]
                          }
                        }
                      ],
                      "links": {}
                    }
                    """);
            }

            throw new InvalidOperationException($"Unexpected request: {uri}");
        });

        using var httpClient = new HttpClient(handler);
        var resolver = new TidalCatalogArtworkUrlResolver(httpClient, new AppOptions
        {
            EnableExternalArtworkUrls = true,
            ArtworkMode = ArtworkMode.ExternalUrl,
            TidalClientId = "client-id",
            TidalClientSecret = "client-secret",
            TidalCountryCode = "ES"
        });

        var snapshot = new NowPlayingSnapshot(
            "skeletons",
            "fixture band epsilon",
            null,
            SessionPlaybackState.Playing,
            TimeSpan.FromSeconds(6),
            TimeSpan.FromSeconds(178),
            "com.squirrel.TIDAL.TIDAL",
            new DateTimeOffset(2026, 5, 14, 10, 34, 47, TimeSpan.Zero));

        var firstResolution = await resolver.ResolveMetadataAsync(snapshot);
        var secondResolution = await resolver.ResolveMetadataAsync(snapshot);

        Assert.Null(firstResolution.ArtworkUrl);
        Assert.Equal("https://resources.tidal.com/images/skeletons/1280x1280.jpg", secondResolution.ArtworkUrl);
        Assert.Equal(4, albumRequestCount);
    }

    private static HttpResponseMessage CreateJsonResponse(string json)
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
    }

    private static HttpResponseMessage CreateResponse(HttpStatusCode statusCode, string json = "{}")
    {
        return new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> handler)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(handler(request, cancellationToken));
    }
}
