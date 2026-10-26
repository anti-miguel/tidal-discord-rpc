using System.Diagnostics;
using System.Text.RegularExpressions;

public sealed class AnimatedArtworkHost : IAnimatedArtworkPublisher, IDisposable
{
    private readonly SingleFlightAsyncCache<string, string?> _publicationCache = new();
    private readonly SingleFlightAsyncCache<string, string?> _publicBaseUrlCache = new();
    private readonly string _artworkDirectory;
    private readonly int _port;
    private readonly string _cloudflaredPath;
    private readonly string? _configuredPublicBaseUrl;
    private readonly AnimatedArtworkOutputFormat _outputFormat;
    private readonly int _clipSeconds;
    private readonly object _sync = new();
    private readonly CancellationTokenSource _lifetime = new();
    private bool _disposed;

    private AnimatedArtworkHttpServer? _server;
    private Process? _cloudflaredProcess;
    private string? _publicBaseUrl;
    private int? _resolvedPort;

    public AnimatedArtworkHost(AppOptions options)
    {
        _artworkDirectory = AppPaths.GetAnimatedArtworkDirectory();
        _port = options.AnimatedArtworkServerPort;
        _cloudflaredPath = options.CloudflaredPath;
        _outputFormat = options.AnimatedArtworkOutputFormat;
        _clipSeconds = options.AnimatedArtworkClipSeconds;
        _configuredPublicBaseUrl = string.IsNullOrWhiteSpace(options.AnimatedArtworkPublicBaseUrl)
            ? null
            : options.AnimatedArtworkPublicBaseUrl;
    }

    public async Task<string?> PublishSquareArtworkAsync(string playlistUrl, string stableKey, CancellationToken cancellationToken)
        => await _publicationCache.RunAsync(
            stableKey,
            () => PublishSquareArtworkCoreAsync(playlistUrl, stableKey, cancellationToken));

    public Task WarmupAsync(CancellationToken cancellationToken)
        => EnsurePublicBaseUrlAsync(cancellationToken);

    private async Task<string?> PublishSquareArtworkCoreAsync(string playlistUrl, string stableKey, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_artworkDirectory);
        string? publicBaseUrl;
        using (ArtworkLatencyTrace.Current.Value?.Measure("tunnel"))
            publicBaseUrl = await EnsurePublicBaseUrlAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(publicBaseUrl))
        {
            return null;
        }

        var safeFileName = AnimatedArtworkConverter.BuildCacheFileName(stableKey, _outputFormat, _clipSeconds);
        var outputPath = Path.Combine(_artworkDirectory, safeFileName);
        if (!File.Exists(outputPath))
        {
            await AnimatedArtworkConverter.ConvertPlaylistAsync(playlistUrl, outputPath, _outputFormat, _clipSeconds, cancellationToken);
        }
        else
        {
            ArtworkLatencyTrace.Current.Value?.CacheHit("convertedFile");
        }

        return $"{publicBaseUrl}/artwork/{Uri.EscapeDataString(safeFileName)}";
    }

    public void Dispose()
    {
        _lifetime.Cancel();
        lock (_sync)
        {
            _disposed = true;
            _server?.Dispose();
            _server = null;

            try
            {
                if (_cloudflaredProcess is { HasExited: false })
                {
                    _cloudflaredProcess.Kill(entireProcessTree: true);
                    _cloudflaredProcess.WaitForExit(5000);
                }
            }
            catch
            {
            }
            finally
            {
                _cloudflaredProcess?.Dispose();
                _cloudflaredProcess = null;
            }
        }

    }

    private async Task<string?> EnsurePublicBaseUrlAsync(CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
        return await _publicBaseUrlCache.RunAsync("public-base-url", () => EnsurePublicBaseUrlCoreAsync(linked.Token));
    }

    private async Task<string?> EnsurePublicBaseUrlCoreAsync(CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(_configuredPublicBaseUrl))
        {
            EnsureServerStarted();
            return _configuredPublicBaseUrl;
        }

        EnsureServerStarted();
        if (!string.IsNullOrWhiteSpace(_publicBaseUrl))
        {
            return _publicBaseUrl;
        }

        return await StartCloudflaredTunnelAsync(cancellationToken);
    }

    private void EnsureServerStarted()
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_server is not null)
            {
                return;
            }

            var portToUse = ResolveServerPort();
            _server = new AnimatedArtworkHttpServer(_artworkDirectory, portToUse);
        }
    }

    private async Task<string?> StartCloudflaredTunnelAsync(CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            if (_cloudflaredProcess is { HasExited: false } && !string.IsNullOrWhiteSpace(_publicBaseUrl))
            {
                return _publicBaseUrl;
            }
        }

        var psi = new ProcessStartInfo
        {
            FileName = _cloudflaredPath,
            Arguments = $"tunnel --url http://127.0.0.1:{GetActivePort()} --no-autoupdate",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var tcs = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var regex = new Regex(@"https://[-a-zA-Z0-9]+\.trycloudflare\.com", RegexOptions.Compiled);

        void AttachReader(System.IO.TextReader reader)
        {
            _ = Task.Run(async () =>
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    var line = await reader.ReadLineAsync();
                    if (line is null)
                    {
                        break;
                    }

                    var match = regex.Match(line);
                    if (!match.Success)
                    {
                        continue;
                    }

                    tcs.TrySetResult(match.Value);
                    break;
                }
            }, cancellationToken);
        }

        process.Start();
        AttachReader(process.StandardOutput);
        AttachReader(process.StandardError);

        using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);
        using var registration = linkedCts.Token.Register(() => tcs.TrySetCanceled(linkedCts.Token));

        try
        {
            var publicUrl = await tcs.Task;
            lock (_sync)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                cancellationToken.ThrowIfCancellationRequested();
                _cloudflaredProcess = process;
                _publicBaseUrl = publicUrl;
            }

            return publicUrl;
        }
        catch
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
            }

            process.Dispose();
            return null;
        }
    }

    private int ResolveServerPort()
    {
        if (_configuredPublicBaseUrl is not null)
        {
            _resolvedPort ??= _port;
            return _resolvedPort.Value;
        }

        _resolvedPort ??= LoopbackPortAllocator.GetPreferredOrEphemeralPort(_port);
        return _resolvedPort.Value;
    }

    private int GetActivePort()
    {
        lock (_sync)
        {
            return _server?.Port ?? _resolvedPort ?? _port;
        }
    }
}
