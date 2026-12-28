# TIDAL Discord RPC Helper

This is a Windows .NET 8 WinForms tray app that reads the currently playing track from the TIDAL desktop app through Windows media sessions (GSMTC) and publishes it as Discord Rich Presence. It shows track and artist links when catalog metadata is available, playback timestamps, and optional album artwork. When you close the window, the app hides in the tray, and when you click Exit, it stops the helper.

## What it does

The app keeps polling Windows media sessions for TIDAL playback, waits for track changes to settle down, tolerates short session gaps, suppresses duplicate updates, and follows playback seeks. It publishes track text first, then resolves catalog covers and optional animated artwork as background work finishes. The app reuses converted artwork and upload manifests across sessions, and it records per-stage latency in a diagnostic dialog and local logs.

## Artwork modes

| Mode | Behavior |
| --- | --- |
| `StaticLogo` | Uses a Discord application asset (default `tidal_logo`). |
| `StaticCover` | Uses a public HTTPS cover URL from the TIDAL catalog. |
| `TidalAnimatedExperimental` | Keeps the TIDAL catalog artwork path. Currently resolves static cover art; animation is not guaranteed. |
| `AppleAnimatedExperimental` | Publishes the TIDAL static cover as soon as it resolves, then swaps to Apple animated artwork if a matching album and a public publication destination are available. |

Track text can appear before catalog artwork is ready. If animation fails, the static cover stays. Without catalog credentials or a cover match, text appears without a cover.

## Capability support

| Capability | Support |
| --- | --- |
| Native TIDAL playback on Windows 10 build 19041+ or Windows 11 | Implemented |
| Discord presence, timestamps, static logo | Implemented |
| TIDAL covers and track/artist links | Implemented (needs TIDAL developer credentials and a catalog match) |
| Apple motion artwork | Experimental (needs FFmpeg and a public HTTPS destination) |
| Native TIDAL animation | Not guaranteed |
| Exact-stream quality hints | Best effort, based on local player log |
| Browser playback, macOS, Linux | Unsupported |

## Animated artwork publishing

The app uploads converted artwork to S3-compatible object storage or serves it through a cloudflared development tunnel. The output format is GIF or WebP. You can pick the full source or a clipped duration. The app reuses completed outputs and manifests, but it does not cache failed conversions.

## Latency diagnostics

A diagnostic dialog shows a per-stage breakdown of the last artwork resolution, including catalog lookup, Apple matching, playlist fetch, FFmpeg conversion, upload, and presence publishing. The app also writes the same data to a local log file. Measurements stop at the local presence publisher, so Discord IPC, remote image fetching, and client rendering can add delay that the helper cannot measure.

## Privacy

Discord receives track metadata, timestamps, public artwork URLs, and optional track/artist links. It never receives local thumbnail paths or local file URLs. Catalog queries go to TIDAL and, when enabled, Apple. The app uploads converted artwork to your public storage or serves it through the tunnel. Settings, logs, caches, and runtime artwork live locally and are excluded from the repository.

## Limitations

- There is no installer, autostart registration, or automatic updates.
- Media sessions can omit metadata and timelines, and the helper does not control playback or discover the next track.
- Catalog matching and Apple data depend on upstream formats, regional availability, and metadata, so some albums have no animation.
- Animated artwork needs public HTTPS hosting, and upload time, conversion, tunnel availability, and Discord image caching can delay or prevent it.
- Exact-stream hints depend on undocumented local log content and are not an authoritative audio-quality measurement.
- Logs, disk artwork, and in-memory caches have no automatic retention limit.

## More detail

The project documents its architecture and tests its core playback and artwork decisions with offline fixtures. See [Architecture](ARCHITECTURE.md) and [Changelog](CHANGELOG.md).
