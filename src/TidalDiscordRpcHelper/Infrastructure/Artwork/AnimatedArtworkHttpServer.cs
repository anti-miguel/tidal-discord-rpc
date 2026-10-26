using System.Net;

public sealed class AnimatedArtworkHttpServer : IDisposable
{
    private readonly HttpListener _listener;
    private readonly string _rootDirectory;
    private readonly CancellationTokenSource _cancellationTokenSource = new();
    private readonly Task _listenTask;
    public int Port { get; }

    public AnimatedArtworkHttpServer(string rootDirectory, int port)
    {
        _rootDirectory = rootDirectory;
        Port = port;
        Directory.CreateDirectory(_rootDirectory);

        _listener = new HttpListener();
        _listener.Prefixes.Add($"http://127.0.0.1:{Port}/");
        _listener.Start();

        _listenTask = Task.Run(() => ListenLoopAsync(_cancellationTokenSource.Token));
    }

    public void Dispose()
    {
        _cancellationTokenSource.Cancel();
        _listener.Close();
        try
        {
            _listenTask.Wait(TimeSpan.FromSeconds(5));
        }
        catch
        {
        }
        _cancellationTokenSource.Dispose();
    }

    private async Task ListenLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync();
            }
            catch
            {
                break;
            }

            _ = Task.Run(() => HandleRequestAsync(context, cancellationToken), cancellationToken);
        }
    }

    private async Task HandleRequestAsync(HttpListenerContext context, CancellationToken cancellationToken)
    {
        try
        {
            var requestPath = context.Request.Url?.AbsolutePath ?? string.Empty;
            if (!requestPath.StartsWith("/artwork/", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.StatusCode = 404;
                context.Response.Close();
                return;
            }

            var fileName = GetArtworkFileName(requestPath);
            if (fileName is null)
            {
                context.Response.StatusCode = 400;
                return;
            }
            var filePath = Path.Combine(_rootDirectory, fileName);
            if (!File.Exists(filePath))
            {
                context.Response.StatusCode = 404;
                context.Response.Close();
                return;
            }

            context.Response.ContentType = GetContentType(filePath);
            var fileInfo = new FileInfo(filePath);
            context.Response.ContentLength64 = fileInfo.Length;

            if (string.Equals(context.Request.HttpMethod, "HEAD", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.StatusCode = 200;
                return;
            }

            await using var fileStream = File.OpenRead(filePath);
            await fileStream.CopyToAsync(context.Response.OutputStream, cancellationToken);
        }
        catch
        {
            context.Response.StatusCode = 500;
        }
        finally
        {
            context.Response.Close();
        }
    }

    internal static string? GetArtworkFileName(string requestPath)
    {
        if (!requestPath.StartsWith("/artwork/", StringComparison.OrdinalIgnoreCase)) return null;
        var fileName = Uri.UnescapeDataString(requestPath["/artwork/".Length..]);
        return !string.IsNullOrWhiteSpace(fileName)
            && fileName.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
            && string.Equals(fileName, Path.GetFileName(fileName), StringComparison.Ordinal)
            && Path.GetExtension(fileName).ToLowerInvariant() is ".gif" or ".webp"
                ? fileName : null;
    }

    public static string GetContentType(string filePath)
    {
        return Path.GetExtension(filePath).ToLowerInvariant() switch
        {
            ".gif" => "image/gif",
            ".webp" => "image/webp",
            _ => "application/octet-stream"
        };
    }
}
