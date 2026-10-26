using System.Diagnostics;

public sealed class HelperRuntimeController : IDisposable
{
    private readonly Func<AppOptionsLoadResult> _optionsLoader;
    private readonly Action<string, AppOptions> _optionsSaver;
    private readonly Func<AppOptions, AppRuntimeStateStore, IHelperRuntimeSession> _sessionFactory;
    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);

    private IHelperRuntimeSession? _currentSession;
    private CancellationTokenSource? _currentCancellationTokenSource;
    private Task? _currentRunTask;
    private bool _disposed;

    public HelperRuntimeController()
        : this(
            () => AppOptionsFileStore.Load(Path.Combine(AppContext.BaseDirectory, "appsettings.json")),
            AppOptionsFileStore.Save,
            RuntimeSessionFactory.Create,
            Path.Combine(AppContext.BaseDirectory, "appsettings.json"))
    {
    }

    public HelperRuntimeController(
        Func<AppOptionsLoadResult> optionsLoader,
        Action<string, AppOptions> optionsSaver,
        Func<AppOptions, AppRuntimeStateStore, IHelperRuntimeSession> sessionFactory,
        string configPath)
    {
        _optionsLoader = optionsLoader;
        _optionsSaver = optionsSaver;
        _sessionFactory = sessionFactory;
        StateStore = new AppRuntimeStateStore(configPath);
    }

    public event EventHandler<AppRuntimeState>? StateChanged
    {
        add => StateStore.StateChanged += value;
        remove => StateStore.StateChanged -= value;
    }

    public AppRuntimeState CurrentState => StateStore.Current;

    public AppRuntimeStateStore StateStore { get; }

    public string ConfigPath => CurrentState.ConfigPath;

    public async Task StartAsync()
    {
        ThrowIfDisposed();

        var loadResult = _optionsLoader();
        if (loadResult.Options is null || loadResult.Errors.Count > 0)
        {
            foreach (var error in loadResult.Errors)
            {
                StateStore.AppendLog($"[Config Error] {error}");
            }

            StateStore.SetStopped("Config error");
            return;
        }

        await _lifecycleLock.WaitAsync();
        try
        {
            if (_currentRunTask is not null)
            {
                return;
            }

            StateStore.SetConfig(loadResult.Options);
            _currentSession = _sessionFactory(loadResult.Options, StateStore);
            _currentCancellationTokenSource = new CancellationTokenSource();
            StateStore.SetRunning();
            var session = _currentSession;
            var lifetime = _currentCancellationTokenSource;
            _currentRunTask = Task.Run(() => RunSessionAsync(session, lifetime));
        }
        catch (Exception ex)
        {
            StateStore.AppendLog($"[Runtime Error] {ex.Message}");
            StateStore.SetStopped();
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    public async Task StopAsync()
    {
        ThrowIfDisposed();

        Task? runTask;

        await _lifecycleLock.WaitAsync();
        try
        {
            if (_currentRunTask is null || _currentCancellationTokenSource is null)
            {
                StateStore.SetStopped();
                return;
            }

            _currentCancellationTokenSource.Cancel();
            runTask = _currentRunTask;
        }
        finally
        {
            _lifecycleLock.Release();
        }

        await runTask;
    }

    public async Task ReloadConfigAsync()
    {
        ThrowIfDisposed();

        var loadResult = _optionsLoader();
        if (loadResult.Options is null || loadResult.Errors.Count > 0)
        {
            foreach (var error in loadResult.Errors)
            {
                StateStore.AppendLog($"[Config Error] {error}");
            }

            return;
        }

        var wasRunning = CurrentState.IsRunning;
        if (wasRunning)
        {
            await StopAsync();
        }

        StateStore.SetConfig(loadResult.Options);

        if (wasRunning)
        {
            await StartAsync();
        }
    }

    public async Task UpdateRuntimeMenuSettingsAsync(
        bool? dryRun = null,
        bool? enableTimestamps = null,
        bool? enableExternalArtworkUrls = null,
        ArtworkMode? artworkMode = null,
        bool? enableAppleAnimatedArtwork = null,
        AlbumDisplayMode? albumDisplayMode = null,
        bool? enableExactStreamProbe = null,
        ExactStreamDisplayMode? exactStreamDisplayMode = null,
        ExactStreamFormatMode? exactStreamFormatMode = null)
    {
        ThrowIfDisposed();

        var loadResult = _optionsLoader();
        if (loadResult.Options is null || loadResult.Errors.Count > 0)
        {
            foreach (var error in loadResult.Errors)
            {
                StateStore.AppendLog($"[Config Error] {error}");
            }

            return;
        }

        var updatedOptions = loadResult.Options.WithRuntimeMenuSettings(
            dryRun,
            enableTimestamps,
            enableExternalArtworkUrls,
            artworkMode,
            enableAppleAnimatedArtwork,
            albumDisplayMode,
            enableExactStreamProbe,
            exactStreamDisplayMode,
            exactStreamFormatMode);

        var validationErrors = updatedOptions.Validate().ToArray();
        if (validationErrors.Length > 0)
        {
            foreach (var error in validationErrors)
            {
                StateStore.AppendLog($"[Config Error] {error}");
            }

            return;
        }

        _optionsSaver(ConfigPath, updatedOptions);
        await ReloadConfigAsync();
    }

    public void OpenConfig()
    {
        ThrowIfDisposed();

        Process.Start(new ProcessStartInfo
        {
            FileName = ConfigPath,
            UseShellExecute = true
        });
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        StopAsync().GetAwaiter().GetResult();
        _lifecycleLock.Dispose();
        _disposed = true;
    }

    private async Task RunSessionAsync(
        IHelperRuntimeSession session,
        CancellationTokenSource cancellationTokenSource)
    {
        try
        {
            await session.RunAsync(cancellationTokenSource.Token);
        }
        catch (OperationCanceledException) when (cancellationTokenSource.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            StateStore.AppendLog($"[Runtime Error] {ex.Message}");
        }
        finally
        {
            try
            {
                await session.DisposeAsync();
            }
            catch (Exception ex)
            {
                StateStore.AppendLog($"[Cleanup Error] {ex.Message}");
            }

            await _lifecycleLock.WaitAsync();
            try
            {
                cancellationTokenSource.Dispose();
                if (ReferenceEquals(_currentSession, session))
                {
                    _currentSession = null;
                    _currentCancellationTokenSource = null;
                    _currentRunTask = null;
                    StateStore.SetStopped();
                }
            }
            finally
            {
                _lifecycleLock.Release();
            }
        }
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(HelperRuntimeController));
        }
    }

}
