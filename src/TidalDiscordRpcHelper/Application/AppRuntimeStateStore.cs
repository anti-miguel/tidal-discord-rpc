public sealed class AppRuntimeStateStore : IAppRuntimeStatusSink
{
    private readonly object _gate = new();
    private AppRuntimeState _current;

    public AppRuntimeStateStore(string configPath)
    {
        _current = AppRuntimeState.CreateDefault(configPath);
    }

    public event EventHandler<AppRuntimeState>? StateChanged;

    public AppRuntimeState Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    public void SetConfig(AppOptions options)
    {
        Update(state => state with
        {
            ModeIndicator = options.DryRun ? "Dry Run" : "Live",
            ArtworkStatus = BuildConfiguredArtworkStatus(options),
            ExactStream = "<none>",
            ExactStreamSource = options.EnableExactStreamProbe ? "<none>" : "Disabled"
        });
    }

    public void SetRunning()
    {
        Update(state => state with
        {
            IsRunning = true,
            RunningStatus = "Running"
        });
    }

    public void SetStopped(string status = "Stopped")
    {
        Update(state => state with
        {
            IsRunning = false,
            RunningStatus = status
        });
    }

    public void AppendLog(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }

        Update(state => ApplyDerivedStatuses(state, line));
    }

    public void OnAcceptedSnapshot(NowPlayingSnapshot? snapshot)
    {
        if (snapshot is null)
        {
            Update(state => state with
            {
                DetectionStatus = "No accepted TIDAL session.",
                DetectedSourceAppId = "<none>",
                ExactStream = "<none>",
                ExactStreamSource = "<none>"
            });
            return;
        }

        Update(state => state with
        {
            DetectionStatus = "Accepted native TIDAL session.",
            DetectedSourceAppId = FormatValue(snapshot.SourceAppId),
            TrackTitle = FormatValue(snapshot.TrackTitle),
            ArtistName = FormatValue(snapshot.ArtistName),
            AlbumTitle = FormatValue(snapshot.AlbumTitle),
            PlaybackState = snapshot.PlaybackState.ToString(),
            ArtworkStatus = BuildArtworkStatus(snapshot)
        });
    }

    public void OnNoSessions()
    {
        Update(state => state with
        {
            DetectionStatus = "No media sessions detected.",
            DetectedSourceAppId = "<none>"
        });
    }

    public void OnSessionObserved(SessionObservation session, SessionMatchDecision decision)
    {
        var detectionStatus = decision.Kind switch
        {
            SessionMatchKind.Accepted => "Accepted native TIDAL session.",
            SessionMatchKind.Candidate => $"Candidate session: {decision.Reason}",
            _ => decision.Reason
        };

        Update(state => state with
        {
            DetectionStatus = detectionStatus,
            DetectedSourceAppId = FormatValue(session.SourceAppId)
        });
    }

    public void OnStabilizerResult(StabilizerResult result)
    {
        if (result.Kind == StabilizerActionKind.Publish && result.Payload is not null)
        {
            Update(state => state with
            {
                DiscordStatus = state.ModeIndicator == "Dry Run"
                    ? "Dry-run payload emitted"
                    : "Presence published",
                TrackTitle = FormatValue(result.Payload.TrackTitle),
                ArtistName = FormatValue(result.Payload.ArtistName),
                AlbumTitle = FormatValue(result.Payload.AlbumTitle),
                PlaybackState = result.Payload.PlaybackState.ToString(),
                ArtworkStatus = BuildArtworkStatus(new NowPlayingSnapshot(
                    result.Payload.TrackTitle,
                    result.Payload.ArtistName,
                    result.Payload.AlbumTitle,
                    result.Payload.PlaybackState,
                    result.Payload.Position,
                    result.Payload.Duration,
                    result.Payload.SourceAppId,
                    result.Payload.ObservedAtUtc,
                    result.Payload.ArtworkLocalPath,
                    result.Payload.ArtworkUrl))
            });
            return;
        }

        if (result.Kind == StabilizerActionKind.Clear)
        {
            Update(state => state with
            {
                DiscordStatus = "Presence cleared",
                DetectionStatus = "No active TIDAL session after grace period.",
                TrackTitle = "<none>",
                ArtistName = "<none>",
                AlbumTitle = "<none>",
                PlaybackState = "<none>",
                ExactStream = "<none>",
                ExactStreamSource = "<none>"
            });
        }
    }

    public void OnExactStreamInfo(ExactStreamInfo? info, string? displayText)
    {
        SetExactStreamStatus(displayText, info?.Source);
    }

    public void OnArtworkLatency(string breakdown)
        => Update(state => state with { ArtworkLatency = breakdown });

    public void SetExactStreamStatus(string? displayText, string? source)
    {
        Update(state => state with
        {
            ExactStream = FormatValue(displayText),
            ExactStreamSource = FormatValue(source)
        });
    }

    private void Update(Func<AppRuntimeState, AppRuntimeState> updater)
    {
        AppRuntimeState snapshot;

        lock (_gate)
        {
            _current = updater(_current);
            snapshot = _current;
        }

        StateChanged?.Invoke(this, snapshot);
    }

    private static AppRuntimeState ApplyDerivedStatuses(AppRuntimeState state, string line)
    {
        if (line.StartsWith("[Discord RPC] Ready.", StringComparison.Ordinal))
        {
            return state with { DiscordStatus = "Ready" };
        }

        if (line.StartsWith("[Discord RPC] IPC connection established.", StringComparison.Ordinal))
        {
            return state with { DiscordStatus = "Connected" };
        }

        if (line.StartsWith("[Discord RPC] IPC connection failed.", StringComparison.Ordinal))
        {
            return state with { DiscordStatus = "Connection failed" };
        }

        if (line.StartsWith("[Discord RPC] IPC connection closed.", StringComparison.Ordinal))
        {
            return state with { DiscordStatus = "Closed" };
        }

        if (line.StartsWith("[Discord RPC] Presence cleared.", StringComparison.Ordinal))
        {
            return state with { DiscordStatus = "Presence cleared" };
        }

        if (line.StartsWith("[DryRun Payload]", StringComparison.Ordinal))
        {
            return state with { DiscordStatus = "Dry-run payload emitted" };
        }

        if (line.StartsWith("[Config Error]", StringComparison.Ordinal))
        {
            return state with
            {
                IsRunning = false,
                RunningStatus = "Config error"
            };
        }

        if (line.StartsWith("[Runtime Error]", StringComparison.Ordinal))
        {
            return state with
            {
                IsRunning = false,
                RunningStatus = "Runtime error"
            };
        }

        return state;
    }

    private static string BuildArtworkStatus(NowPlayingSnapshot snapshot)
    {
        if (!string.IsNullOrWhiteSpace(snapshot.ArtworkUrl))
        {
            return "External artwork URL resolved.";
        }

        if (!string.IsNullOrWhiteSpace(snapshot.ArtworkLocalPath))
        {
            return "GSMTC artwork cached locally; not published to Discord.";
        }

        return "No external artwork URL resolved.";
    }

    private static string BuildConfiguredArtworkStatus(AppOptions options)
    {
        if (!options.EnableExternalArtworkUrls)
        {
            return "External artwork URLs disabled.";
        }

        return options.ArtworkMode switch
        {
            ArtworkMode.StaticLogo => "Static logo mode.",
            ArtworkMode.TidalAnimatedExperimental => "TIDAL animated experimental mode selected.",
            ArtworkMode.AppleAnimatedExperimental when options.EnableAppleAnimatedArtwork
                => "Apple animated experimental mode enabled.",
            ArtworkMode.AppleAnimatedExperimental => "Apple animated experimental mode selected; Apple fallback disabled.",
            _ => "TIDAL static cover mode."
        };
    }

    private static string FormatValue(string? value)
        => string.IsNullOrWhiteSpace(value) ? "<none>" : value;
}
