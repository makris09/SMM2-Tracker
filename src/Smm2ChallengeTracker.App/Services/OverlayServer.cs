using System.Net;
using System.Net.Sockets;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Smm2ChallengeTracker.App.Models;

namespace Smm2ChallengeTracker.App.Services;

public sealed class OverlayServer : IDisposable
{
    private const int MaxRequestBytes = 1024 * 1024;
    private static readonly Lazy<ResponseData> Noto = new(() => Font("NotoSansKR-Bold.ttf", "font/ttf"));
    private static readonly Lazy<ResponseData> Pretendard = new(() => Font("Pretendard-Bold.woff2", "font/woff2"));
    private static readonly ResponseData CombinedPage = ResponseData.Html(
        LoadEmbeddedWebPage("course-combined.html").Replace("__METRIC_DOCUMENT__", JsonSerializer.Serialize(LoadCoursePage())));
    private readonly Func<object> _courseStateProvider;
    private readonly JsonSerializerOptions _jsonOptions = new() { Converters = { new JsonStringEnumConverter() } };
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    public int Port { get; private set; }
    public OverlayServer(Func<object> courseStateProvider, int port)
    { _courseStateProvider = courseStateProvider; Port = port; }

    public void Start()
    {
        if (_listener is not null)
        {
            return;
        }

        var listener = new TcpListener(IPAddress.Loopback, Port);
        listener.Start();
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        _listener = listener;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _ = Task.Run(() => ListenLoopAsync(listener, token));
    }

    public void Stop()
    {
        _cts?.Cancel();
        _listener?.Stop();
        _listener = null;
        _cts?.Dispose();
        _cts = null;
    }

    private async Task ListenLoopAsync(TcpListener listener, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                var client = await listener.AcceptTcpClientAsync(token);
                // The handler owns the client even if Stop runs before it starts.
                _ = Task.Run(() => HandleClientAsync(client, token));
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                break;
            }
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken token)
    {
        using (client)
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            try
            {
                var stream = client.GetStream();
                var request = await ReadRequestAsync(stream, timeout.Token);
                ResponseData response;
                try
                {
                    response = request == null
                        ? ResponseData.Json(400, """{"error":"bad request"}""")
                        : HandleRequest(request);
                }
                catch (Exception)
                {
                    response = ResponseData.Json(500, """{"error":"overlay unavailable"}""");
                }
                await WriteResponseAsync(stream, response, timeout.Token);
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or
                SocketException or InvalidOperationException)
            {
                // The browser may close or reload the source before the response finishes.
            }
        }
    }

    // Only explicitly embedded assets can be served. No filesystem paths come from the request.
    private ResponseData HandleRequest(RequestData request) => (request.Method, request.Path) switch
    {
        ("GET", "/course-combined.html") => CombinedPage,
        ("GET", "/fonts/NotoSansKR-Bold.ttf") => Noto.Value,
        ("GET", "/fonts/Pretendard-Bold.woff2") => Pretendard.Value,
        ("GET", "/api/course-state") => ResponseData.Json(200, JsonSerializer.Serialize(_courseStateProvider(), _jsonOptions)),
        _ => ResponseData.Json(404, "{\"error\":\"not found\"}")
    };

    private static ResponseData Font(string asset, string type)
    {
        using var font = typeof(OverlayServer).Assembly.GetManifestResourceStream("Smm2ChallengeTracker.App.Assets." + asset)
            ?? throw new InvalidOperationException("오버레이 글꼴이 없습니다.");
        using var bytes = new MemoryStream();
        font.CopyTo(bytes);
        return new ResponseData(200, bytes.ToArray(), type, "private, max-age=86400");
    }

    private static string LoadCoursePage()
    {
        using var stream = OverlayAssets.OpenMarioSprite();
        using var sprite = new MemoryStream();
        stream.CopyTo(sprite);
        return LoadEmbeddedWebPage("course-overlay.html")
            .Replace("__MARIO_DEATH__", Convert.ToBase64String(sprite.ToArray()));
    }

    private static string LoadEmbeddedWebPage(string fileName)
    {
        var resourceName = $"Smm2ChallengeTracker.App.Web.{fileName}";
        using var stream = typeof(OverlayServer).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"웹 리소스를 찾을 수 없습니다: {resourceName}");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static async Task<RequestData?> ReadRequestAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        var buffer = new byte[8192];
        var bytes = new List<byte>();
        var headerEnd = -1;
        while (bytes.Count < MaxRequestBytes)
        {
            var read = await stream.ReadAsync(buffer, cancellationToken);
            if (read == 0) return null;

            // Only GET routes exist. Finish as soon as the headers are complete.
            var start = Math.Max(0, bytes.Count - 3);
            bytes.AddRange(buffer.AsSpan(0, read).ToArray());
            headerEnd = FindHeaderEnd(bytes, start);
            if (headerEnd >= 0) break;
        }

        if (headerEnd < 0) return null;
        var header = Encoding.UTF8.GetString(bytes.Take(headerEnd).ToArray());
        var lines = header.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0) return null;
        var parts = lines[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            return null;
        }

        var rawPath = parts[1];
        var queryIndex = rawPath.IndexOf('?');
        var path = queryIndex >= 0 ? rawPath[..queryIndex] : rawPath;
        return new RequestData(parts[0].ToUpperInvariant(), path);
    }

    private static int FindHeaderEnd(IReadOnlyList<byte> bytes, int start)
    {
        for (var index = start; index <= bytes.Count - 4; index++)
        {
            if (bytes[index] == '\r'
                && bytes[index + 1] == '\n'
                && bytes[index + 2] == '\r'
                && bytes[index + 3] == '\n')
            {
                return index;
            }
        }

        return -1;
    }

    private static async Task WriteResponseAsync(
        NetworkStream stream,
        ResponseData response,
        CancellationToken cancellationToken)
    {
        var statusCode = response.StatusCode;
        var statusText = statusCode switch
        {
            200 => "OK",
            400 => "Bad Request",
            404 => "Not Found",
            _ => "Internal Server Error"
        };
        var header = string.Join("\r\n",
            $"HTTP/1.1 {statusCode} {statusText}",
            $"Content-Type: {response.ContentType}",
            $"Content-Length: {response.Body.Length}",
            $"Cache-Control: {response.CacheControl}",
            "Connection: close",
            "",
            "");
        var headerBytes = Encoding.ASCII.GetBytes(header);
        await stream.WriteAsync(headerBytes, cancellationToken);
        await stream.WriteAsync(response.Body, cancellationToken);
    }

    public void Dispose() => Stop();

    private sealed record RequestData(string Method, string Path);
    private sealed record ResponseData(int StatusCode, byte[] Body, string ContentType, string CacheControl = "no-store")
    {
        public static ResponseData Html(string body) =>
            new(200, Encoding.UTF8.GetBytes(body), "text/html; charset=utf-8");

        public static ResponseData Json(int statusCode, string body) =>
            new(statusCode, Encoding.UTF8.GetBytes(body), "application/json; charset=utf-8");
    }
}
