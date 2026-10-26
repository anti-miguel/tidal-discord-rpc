# Changelog

## Unreleased

### Current capabilities

- Windows .NET 8 tray application with native TIDAL session discovery and Discord Rich Presence.
- Playback stabilization, session-loss grace periods, timestamps, duplicate suppression and optional player-log quality hints.
- TIDAL catalogue covers and links, with experimental Apple motion artwork converted through FFmpeg.
- S3-compatible publication, opt-in tunnel fallback, conversion/manifest reuse and per-stage latency diagnostics.

### Quality pass

- Recover from runtime construction, synchronous run and disposal failures; clean up owned resources and stop logging before writer disposal.
- Preserve complete session metadata, refresh changed catalogue URLs and discard stale stream-quality evidence after pauses or track changes.
- Require complete artist names for Apple artwork matching rather than accepting shared first words or substrings.
- Propagate catalogue cancellation, avoid extending short-lived token expiry, validate polling timings and tolerate malformed log metadata.
- Keep concurrent log lines intact and preserve existing settings when file replacement fails.
- Separate domain, application, configuration, adapters and presentation folders; move runtime wiring into a composition factory.
- Expand fast offline regression coverage and replace loopback HTTP requests with direct path-validation checks.
- Add Windows CI, .NET 8 SDK selection, formatting conventions, coverage instructions and architecture documentation.

Screenshots and license selection remain with the owner. Animated artwork remains experimental; the project has no installer or automatic update mechanism.
