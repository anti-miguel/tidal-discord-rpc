# TIDAL Discord RPC Helper

A Windows .NET 8 WinForms tray app that reads the current track from the TIDAL desktop app through Windows media sessions (GSMTC) and publishes Discord Rich Presence. It shows track and artist links when catalog metadata is available, playback timestamps, and optional album artwork. Closing the window hides it in the tray; **Exit** stops the helper.

## Features and support

- Stabilizes track changes, tolerates short session gaps, suppresses duplicate updates and follows playback seeks.
- Publishes text first, then catalogue covers and optional animated artwork as background work completes.
- Reuses converted artwork and upload manifests; records per-stage latency in a selectable diagnostic dialog and local logs.
- Offers dry-run discovery, tray controls and configuration reload without restarting the process.

| Capability | Support | Conditions |
| --- | --- | --- |
| Native TIDAL playback on Windows | Implemented | Windows 10 build 19041+ or Windows 11; configure the detected app ID. |
| Discord presence and timestamps | Implemented | Discord desktop and a Discord application ID; timestamps need a valid media timeline. |
| Static logo | Implemented | Upload the matching asset to your Discord application. |
| TIDAL covers and track/artist links | Implemented | TIDAL developer application credentials, a catalogue match and regional availability. |
| Apple motion artwork | Experimental | Matching album with motion artwork, FFmpeg and a public publication destination; Discord rendering varies. |
| Native TIDAL animation | Not guaranteed | Experimental mode currently resolves static catalogue artwork. |
| Exact-stream quality hints | Best effort | Optional local player log; freshness correlation cannot prove stream identity. |
| Browser playback, macOS and Linux | Unsupported | The observer targets native Windows media sessions. |

Implementation and offline tests do not guarantee external API availability. See [Architecture](ARCHITECTURE.md) for component boundaries and [Changelog](CHANGELOG.md) for the current state.

## Artwork modes

| Mode | Behavior |
| --- | --- |
| `StaticLogo` | Uses the Discord application asset named by `StaticLargeImageKey` (default `tidal_logo`). |
| `StaticCover` | Uses a public HTTPS cover URL from the TIDAL catalog when configured. |
| `TidalAnimatedExperimental` | Keeps the TIDAL catalog artwork path. The current resolver returns cover art; animation is not guaranteed. |
| `AppleAnimatedExperimental` | Publishes the TIDAL static cover as soon as it resolves, then swaps to Apple animated artwork if a matching album and publication service are available. Requires `EnableAppleAnimatedArtwork=true`. |

`EnableExternalArtworkUrls` controls public artwork in every cover mode. Local GSMTC thumbnails stay local. Track text can publish before catalog artwork is ready, after the configured stabilization delay. Artwork updates use the next poll and preserve the playback timeline. If animation fails, the static cover stays available. Without catalog credentials or a cover match, text can appear without a cover.

## Setup

Requires Windows 10 (build 19041 or later), the .NET 8 SDK, the TIDAL desktop app, and Discord desktop for live presence.

```powershell
dotnet build TidalDiscordRpcHelper.sln
dotnet run --project src/TidalDiscordRpcHelper
```

The app reads `appsettings.json` beside its executable. A fresh build copies the sanitized `appsettings.example.json` there if no source `appsettings.json` exists. An existing source settings file takes precedence. Use **Settings > Open Config** to edit the active file, then **Reload Config**. Keep your local settings out of source control.

1. Leave `DryRun=true` initially. With `AcceptedTidalAppIds=[]`, discovery reports media-session app IDs without publishing. Play a track in TIDAL, then add its detected native app ID to `AcceptedTidalAppIds`. Browser sessions should remain rejected.
2. Create a Discord application in the Discord Developer Portal. Put its application ID in `DiscordClientId`. For logo mode, upload an application asset matching `StaticLargeImageKey`.
3. For catalog covers and track/artist links, provide your TIDAL developer application `TidalClientId` and `TidalClientSecret`; set `TidalCountryCode` for your catalog. These are application credentials, not your TIDAL account password.
4. Select the artwork mode. Set `EnableExternalArtworkUrls=true` for covers. For Apple animation, enable `EnableAppleAnimatedArtwork`, install FFmpeg on `PATH`, and configure one of the publication options below.
5. Set `DryRun=false` when ready to publish to Discord. Dry run prevents Discord publishing, but enabled catalog and artwork features can still make network requests.

The tray settings also control timestamps, album hover text, and the optional exact-stream log probe. The example disables that probe. Enabling it reads TIDAL's local player log; an empty `ExactStreamLogPath` uses the normal application-data location. There is no installer or Windows autostart registration.

## Configuration

The full [example settings file](src/TidalDiscordRpcHelper/appsettings.example.json) contains defaults and blank credential fields. To keep a private source configuration across builds:

```powershell
Copy-Item src/TidalDiscordRpcHelper/appsettings.example.json src/TidalDiscordRpcHelper/appsettings.json
```

This file is ignored by Git. Edit your local copy, then build again. Alternatively, **Open Config** edits the file beside the running executable. **Reload Config** validates it and restarts a running session with the new options. Menu changes save known settings; comments and unknown JSON fields are not preserved.

This minimal example uses placeholders only. Leave live publishing disabled until you replace them:

```json
{
  "App": {
    "AcceptedTidalAppIds": ["<detected-native-app-id>"],
    "DiscordClientId": "<discord-application-id>",
    "DryRun": true,
    "EnableExternalArtworkUrls": false,
    "ArtworkMode": "StaticLogo",
    "EnableAppleAnimatedArtwork": false,
    "EnableExactStreamProbe": false,
    "TidalClientId": "<tidal-developer-client-id>",
    "TidalClientSecret": "<tidal-developer-client-secret>"
  }
}
```

| Settings | Meaning |
| --- | --- |
| `AcceptedTidalAppIds`, `RejectedAppIds` | Native allowlist and exclusions. Empty allowlist enables discovery; explicit rejection wins. |
| `DryRun`, `DiscordClientId` | Log payloads or publish through Discord IPC. Live mode requires an application ID. |
| `PollIntervalMs`, `StabilizationDelayMs`, `SessionGoneGracePeriodMs` | Defaults: 1000, 1500 and 7000 milliseconds. Poll interval must be positive; delays must be nonnegative. |
| `EnableTimestamps` | Include progress when the playing session provides a sane position/duration. |
| `ArtworkMode`, `EnableExternalArtworkUrls`, `EnableAppleAnimatedArtwork` | Select artwork behavior and opt into public URLs/Apple processing separately. `ExternalUrl` remains an alias for `StaticCover`. |
| `AlbumDisplayMode` | `Hidden`, `VisibleLine` or `AssetHoverHint`. Both visible options currently use image hover text in Discord. |
| `TidalClientId`, `TidalClientSecret`, `TidalCountryCode` | Catalogue client credentials and region; the example uses `US`. |
| `EnableExactStreamProbe`, `ExactStreamDisplayMode`, `ExactStreamFormatMode` | Opt into local log hints; display modes are `Hidden`, `TrayOnly`, `DiscordOnly`, `Both`; formats are `Compact`, `Detailed`. |
| `ExactStreamRequireFreshCorrelation`, `ExactStreamFreshnessSeconds`, `ExactStreamLogPath` | Require fresh evidence initially, then reuse it for the same uninterrupted playing track. Default freshness: 5 seconds. |
| `StaticLargeImageKey`, `StaticLargeImageText` | Discord application asset name and hover text in logo mode. |
| `AnimatedArtworkOutputFormat`, `AnimatedArtworkClipSeconds` | `Gif` or `WebP`; zero converts the full source, a positive number limits seconds. |
| `ObjectStorage*`, `AnimatedArtwork*`, `CloudflaredPath` | Publication and conversion options described below. |
| `AppleAnimatedArtworkApiBaseUrl` | Legacy setting retained for compatibility. The current resolver accesses Apple directly and does not use this value. |

## Running

```powershell
dotnet run --project src/TidalDiscordRpcHelper
```

The window attempts to start the helper when shown. **Start** and **Stop** control polling; closing the window hides it. Use the tray icon to restore it and **Exit** to cancel background work, clear presence and close the process. A named mutex prevents a second instance in the same Windows session.

## Publishing animated artwork

For S3-compatible object storage, fill all of these settings: `ObjectStorageEndpoint`, `ObjectStorageRegion`, `ObjectStorageBucket`, `ObjectStorageAccessKeyId`, `ObjectStorageSecretAccessKey`, and `ObjectStoragePublicBaseUrl`. The public base URL must serve the uploaded objects over HTTPS without authentication. Optional settings include `ObjectStoragePrefix` and `ObjectStorageForcePathStyle`. Use credentials scoped to the artwork bucket.

Alternatively, enable `EnableCloudflaredAnimatedArtworkDevFallback` and install `cloudflared` on `PATH` (or set `CloudflaredPath`). This development fallback runs a loopback artwork server and starts a tunnel in the background when the Apple artwork runtime starts. `AnimatedArtworkServerPort` selects its preferred local port. A configured `AnimatedArtworkPublicBaseUrl` uses that public server address instead of starting a quick tunnel. Object storage takes precedence when fully configured. Quick-tunnel URLs are temporary, so Discord may need a new URL after a restart.

`AnimatedArtworkOutputFormat` accepts `Gif` or `WebP`. `AnimatedArtworkClipSeconds=0` converts the full source; a positive value limits the clip. FFmpeg downloads the selected square H.264 HLS variant when available and converts it. Completed output files and the object-storage manifest are reused by album and conversion settings. Changing format or clip length selects a different cache variant. Failed conversions do not become cached outputs.

## Latency diagnostics

Open **Artwork latency...** from the tray or window menu for the last breakdown, including the empty state before a track has been measured. The read-only text supports selection and copying. The same single-line `[Artwork Latency]` breakdown is written to `%APPDATA%/TidalDiscordRpcHelper/Logs/TidalDiscordRpcHelper.log`.

Each line has a UTC `start`, total elapsed time, `firstPresence`, and an outcome. Stage entries use `stage@offsetms=durationms`, measured with a monotonic clock:

- `tidalCatalog`: primary catalog metadata lookup.
- `appleCatalog`: Apple album matching and animated-playlist discovery.
- `playlist`: HLS playlist fetch and variant selection.
- `ffmpeg`: media download and conversion.
- `upload` or `tunnel`: object-storage upload or waiting for the public tunnel address.
- `resolve`: complete resolver duration; includes its child stages.
- `presence`: each call to the presence publisher.

Cache hits are named explicitly. Stages that did not run are omitted, and overlapping or nested durations should not be added together. `total` includes stabilization and polling after the helper first observes a valid track. It excludes time before observation. A superseded or stopped track produces a partial breakdown. Failed/static fallback attempts can retry after one minute. Windows media sessions expose no next-track metadata here, so next-track prefetch is unavailable.

These measurements stop at the local presence publisher. Discord IPC, remote image fetching, caching, and client rendering can add delay that the helper cannot measure. Check a few uncached album changes and then revisit an album: confirm static artwork appears first, compare the stages, and look for cache hits on repeat plays.

## Privacy

Discord receives track metadata, timestamps, public artwork URLs, and optional public track/artist links. It never receives local thumbnail paths or local file URLs. Album/artist/track queries go to TIDAL and, when enabled, Apple. Converted artwork is uploaded to your public storage or served through the development tunnel. The tunnel exposes the artwork server, not arbitrary local files.

Settings can contain credentials. Logs can contain listening history and local diagnostic paths. Settings, build outputs, caches, logs, and third-party reference folders are excluded from this repository. Runtime artwork, the manifest, and logs live under `%APPDATA%/TidalDiscordRpcHelper`; do not publish that directory. The committed example has blank credential fields.

## Build and test

Use the .NET 8 SDK selected by `global.json`. Restore downloads NuGet dependencies; test execution requires no network requests or accounts.

```powershell
dotnet restore TidalDiscordRpcHelper.sln
dotnet build TidalDiscordRpcHelper.sln --configuration Release --no-restore --warnaserror
dotnet test TidalDiscordRpcHelper.sln --configuration Release --no-build --no-restore
dotnet format TidalDiscordRpcHelper.sln --no-restore --verify-no-changes
```

Generate a Cobertura coverage report with the existing collector:

```powershell
dotnet test TidalDiscordRpcHelper.sln --configuration Release --no-build --no-restore --collect:"XPlat Code Coverage" --results-directory TestResults
```

The report is `TestResults/<run-id>/coverage.cobertura.xml`; coverage tools can read this XML directly. Git ignores the results. [Windows CI](.github/workflows/ci.yml) runs formatting, a build with warnings as errors and the tests, then uploads TRX/coverage artifacts.

Run tests on Windows. Tests use fake HTTP handlers, artwork publishers and storage clients, a controlled clock, and a fake presence publisher. They send no network requests, run no FFmpeg/cloudflared processes, and never connect to Discord. Port-allocation tests bind local sockets without connecting; the diagnostics check briefly opens and closes a native window. Apply formatting with `dotnet format TidalDiscordRpcHelper.sln --no-restore`.

## Limitations

- This is a source-built Windows utility, with no installer, autostart registration or automatic updates.
- Media sessions can omit metadata and timelines. Discovery needs owner confirmation of the native app ID; the helper does not control playback or discover the next track.
- Catalogue matching and experimental Apple web data depend on upstream formats, regional availability and metadata. Some albums have no animation. Restarting the runtime clears in-memory matches and cached Apple token state.
- Animated artwork needs public HTTPS hosting. Uploads, conversion time, tunnel availability and Discord image caching can delay or prevent it; static cover/text fallback remains available.
- Exact-stream hints depend on undocumented local log content and timing. They are not an authoritative audio-quality measurement.
- Logs, disk artwork and in-memory catalogue caches have no automatic retention limit. Clear local runtime files when needed; reload restarts in-memory caches.
- CI validates offline logic and the Windows build. Live session behavior, media conversion, storage permissions, tunnels and Discord rendering require manual checks.

## How it was built

Developed by the owner with AI coding agents. The owner defined the requirements, made the design decisions and reviewed the work. The project documents its architecture and tests its core playback and artwork decisions with offline fixtures.

