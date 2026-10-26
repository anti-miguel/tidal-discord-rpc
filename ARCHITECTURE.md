# Architecture

The helper is a single Windows desktop process. Windows media sessions provide observations; a deterministic state machine decides when to publish; optional catalogue and artwork work enriches later polls. The WinForms window and tray display immutable runtime state and issue lifecycle commands.

## Components and data flow

```mermaid
flowchart TD
    UI[WinForms window and tray] --> Controller[HelperRuntimeController]
    Controller --> Factory[RuntimeSessionFactory]
    Factory --> Session[HelperRuntimeSession]
    Session --> Coordinator[AppCoordinator polling loop]
    Windows[Windows GSMTC sessions] --> Observer[GsmtcSessionObserver]
    Observer --> Matcher[TidalSessionMatcher]
    Matcher --> Coordinator
    Coordinator --> Stabilizer[SnapshotStabilizer]
    Stabilizer --> Payload[PresencePayload]
    Payload --> Publisher[Discord or dry-run publisher]
    Publisher --> Discord[Discord desktop IPC]
    Coordinator --> Composite[CompositeArtworkUrlResolver]
    Composite --> Tidal[TIDAL catalogue resolver]
    Tidal --> Cache[Track metadata cache]
    Composite --> Apple[Apple motion artwork resolver]
    Apple --> Convert[HLS selection and FFmpeg conversion]
    Convert --> Storage[S3-compatible publisher and manifest]
    Convert --> Tunnel[Loopback server and optional tunnel]
    Storage --> Cache
    Tunnel --> Cache
    Cache --> Coordinator
    Log[TIDAL local player log] --> Probe[Optional log probe and correlator]
    Probe --> Coordinator
    Coordinator --> State[AppRuntimeStateStore and latency trace]
    State --> UI
```

Arrows show calls or data flow. Artwork resolution runs in background tasks; its completed metadata returns through a cache rather than calling the presence publisher directly. A static cover can reach the next poll while animation is still converting.

## Source layout

| Location under `src/TidalDiscordRpcHelper` | Responsibility |
| --- | --- |
| `Program.cs`, `RuntimeSessionFactory.cs` | Process entry point and composition: choose adapters and establish resource ownership. |
| `Domain/` | Snapshots, payloads, matching, stabilization, stream correlation, timeline projection, display options and URL policy. These types have no WinForms, HTTP or Discord dependency. |
| `Application/` | Polling orchestration, start/stop/reload, runtime state and session lifetime. |
| `Application/Contracts/` | Boundaries for artwork resolution/publication, presence publication, sessions and status updates. |
| `Configuration/` | Existing JSON settings contract, normalization, validation and file persistence. |
| `Infrastructure/Artwork/` | Catalogue HTTP clients, HLS conversion, storage/tunnel publication and manifest persistence. |
| `Infrastructure/Media/` | Windows GSMTC access and local player-log reading/parsing. |
| `Infrastructure/Discord/` | Discord SDK translation and live/dry-run publishers. |
| `Infrastructure/Runtime/` | Application paths, logging, latency measurements, concurrency and Windows process helpers. |
| `Presentation/` | WinForms window, tray menus and diagnostic dialog. |

The folders express logical boundaries within one assembly. Application orchestration still calls concrete GSMTC and log adapters; the layout does not claim compile-time dependency isolation. Existing public type names and JSON settings stay compatible. A separate core project would make sense if another frontend needs the same state machine; it is not required to run or test this desktop app.

## Playback decisions

`GsmtcSessionObserver` reads sessions independently so a failing session does not discard the rest of the poll. `GsmtcSessionReadGuard` propagates cancellation and reports adapter failures. `TidalSessionMatcher` accepts configured native app IDs and rejects explicit exclusions first. An empty allowlist enables discovery without publishing.

`SnapshotStabilizer` waits for consistent title/artist/album/source metadata before publishing a new track. Missing or incomplete observations start a grace period before clearing presence. It suppresses duplicate polls while allowing playback-state changes, meaningful seeks, duration changes, catalogue URL changes and exact-stream updates. `PresencePayload` only produces timestamps for playing tracks with a sane position and duration.

Complete metadata takes priority when multiple accepted sessions exist; playing state breaks ties between equally complete observations. This avoids replacing a paused valid track with a playing session whose title or artist is missing.

## Concurrency and lifetime

`HelperRuntimeController` serializes start and stop transitions with a semaphore. It starts each runtime on the thread pool so synchronous completion or failure cannot leave the lifecycle lock held by cleanup. The coordinator polls serially, keeping its state machine on one execution path. WinForms marshals state notifications onto its UI thread.

Artwork uses concurrent dictionaries and lazy tasks to avoid duplicate work for the same track. `SingleFlightAsyncCache` shares an in-progress operation by key and removes it on success, failure or cancellation; completed-value caches are separate. Cancellation belongs to the runtime session, so stopping cancels conversion and pending resolution. Track changes do not cancel earlier artwork work; the result can fill its own cache entry without replacing the current track.

The runtime session owns its publisher and HTTP/storage/tunnel resources. It disposes resources in reverse construction order and attempts all cleanup even if one resource fails. The controller clears lifecycle state after cleanup errors, allowing restart. Process shutdown stops the controller before disposing log writers.

## Artwork pipeline and failure behavior

1. The TIDAL resolver searches a bounded set of candidates and matches normalized metadata, with duration and release evidence where available. Catalogue failures fall back to text/logo behavior. Caller cancellation propagates.
2. The composite resolver exposes primary metadata immediately, then optionally attempts Apple animation. Apple matching checks album, artist, track and duration where available; ambiguous or missing matches fall back to the primary result.
3. HLS selection prefers H.264 and square artwork. FFmpeg writes to a partial file and only promotes a successful, non-empty conversion. Cancellation kills its process tree and removes partial output.
4. Complete S3-compatible configuration takes precedence over the opt-in tunnel fallback. Storage publication persists a manifest after upload. Without a publisher, animation remains unavailable.
5. Conversion filenames include a cache version, format and clip length. The manifest checks its variant key before reuse. Failed/static animation attempts can retry after one minute.

The public URL policy excludes local files and several local/private address forms before sending artwork to Discord. It is a publication guard, not a DNS-based network isolation boundary. The loopback server accepts only flat GIF/WebP filenames beneath `/artwork/`. Enabling a tunnel deliberately makes those artwork files public.

## Settings, diagnostics and tradeoffs

The executable reads its adjacent `appsettings.json`. A build without a source settings file copies the sanitized example as the runtime default. Settings updates write a temporary sibling and replace the target only after serialization succeeds. Reload stops the current session and constructs a fresh one so caches and network clients use consistent options.

`AppRuntimeStateStore` publishes immutable state snapshots outside its lock. Logging writes complete strings/lines under a lock to prevent interleaving. Logs and artwork caches have no automatic retention policy; owners must clear them when needed. In-memory metadata caches last for the runtime session and have no size bound.

`ArtworkLatencyTrace` uses a monotonic clock for stage offsets and durations, with UTC for the trace start. An async-local context connects nested work to its track trace. Stages overlap, so their durations must not be summed. Measurements end at the local publisher and cannot establish when Discord displayed an image.

## Verification boundary

The xUnit suite exercises state transitions, catalogue fixtures, parser failures, publication caches, cleanup failures and concurrent work. HTTP tests inject handlers; they send no requests. Port-allocation checks bind local sockets without connecting. One STA-thread check opens the diagnostics dialog with a fake controller. Tests run on Windows without credentials, Discord, TIDAL, FFmpeg or cloudflared.

Live GSMTC behavior, external API changes, FFmpeg media compatibility, public storage permissions, tunnels and Discord rendering require manual validation. CI covers build, formatting and offline regression tests; it does not claim end-to-end service coverage.
