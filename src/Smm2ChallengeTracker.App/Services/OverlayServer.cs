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

        _cts = new CancellationTokenSource();
        _listener = new TcpListener(IPAddress.Loopback, Port);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = Task.Run(() => ListenLoopAsync(_cts.Token));
    }

    public void Stop()
    {
        _cts?.Cancel();
        _listener?.Stop();
        _listener = null;
    }

    private async Task ListenLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var client = await _listener!.AcceptTcpClientAsync(cancellationToken);
                _ = Task.Run(() => HandleClientAsync(client, cancellationToken), cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (SocketException)
            {
                break;
            }
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken cancellationToken)
    {
        using (client)
        {
            var stream = client.GetStream();
            try
            {
                var request = await ReadRequestAsync(stream, cancellationToken);
                var response = request == null
                    ? ResponseData.Json(400, "{\"error\":\"bad request\"}")
                    : HandleRequest(request);
                await WriteResponseAsync(stream, response, cancellationToken);
            }
            catch (Exception ex)
            {
                var body = JsonSerializer.Serialize(new { error = ex.Message }, _jsonOptions);
                await WriteResponseAsync(stream, ResponseData.Json(500, body), cancellationToken);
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

    private static Stream OpenMarioSprite() =>
        typeof(OverlayServer).Assembly.GetManifestResourceStream("Smm2ChallengeTracker.App.Assets.mario-death-cutout.png")
            ?? throw new InvalidOperationException("사망 아이콘이 없습니다.");

    internal static System.Windows.Media.Imaging.BitmapSource LoadMarioSprite()
    {
        using var stream = OpenMarioSprite();
        var frame = System.Windows.Media.Imaging.BitmapFrame.Create(stream,
            System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,
            System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
        // Exclude the one-dot canvas margin so the ink aligns with the counter.
        var ink = new System.Windows.Media.Imaging.CroppedBitmap(frame, new System.Windows.Int32Rect(1, 1, 14, 14));
        ink.Freeze();
        return ink;
    }

    private static string LoadCoursePage()
    {
        using var stream = OpenMarioSprite();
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
        var contentLength = 0;

        while (bytes.Count < MaxRequestBytes)
        {
            var read = await stream.ReadAsync(buffer, cancellationToken);
            if (read == 0)
            {
                break;
            }

            bytes.AddRange(buffer.AsSpan(0, read).ToArray());
            if (headerEnd < 0)
            {
                headerEnd = FindHeaderEnd(bytes);
                if (headerEnd >= 0)
                {
                    var headerText = Encoding.UTF8.GetString(bytes.Take(headerEnd).ToArray());
                    contentLength = ParseContentLength(headerText);
                }
            }

            if (headerEnd >= 0 && bytes.Count >= headerEnd + 4 + contentLength)
            {
                break;
            }
        }

        if (headerEnd < 0)
        {
            return null;
        }

        var header = Encoding.UTF8.GetString(bytes.Take(headerEnd).ToArray());
        var lines = header.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        var parts = lines[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            return null;
        }

        var rawPath = parts[1];
        var queryIndex = rawPath.IndexOf('?');
        var path = queryIndex >= 0 ? rawPath[..queryIndex] : rawPath;
        var bodyBytes = bytes.Skip(headerEnd + 4).Take(contentLength).ToArray();
        return new RequestData(parts[0].ToUpperInvariant(), path, Encoding.UTF8.GetString(bodyBytes));
    }

    private static int FindHeaderEnd(IReadOnlyList<byte> bytes)
    {
        for (var index = 0; index <= bytes.Count - 4; index++)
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

    private static int ParseContentLength(string headerText)
    {
        foreach (var line in headerText.Split("\r\n"))
        {
            var separator = line.IndexOf(':');
            if (separator <= 0)
            {
                continue;
            }

            var key = line[..separator].Trim();
            var value = line[(separator + 1)..].Trim();
            if (key.Equals("Content-Length", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(value, out var length))
            {
                return Math.Max(0, length);
            }
        }

        return 0;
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
            429 => "Too Many Requests",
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

    public void Dispose()
    {
        Stop();
        _cts?.Dispose();
    }

    private sealed record RequestData(string Method, string Path, string Body);
    private sealed record ResponseData(int StatusCode, byte[] Body, string ContentType, string CacheControl = "no-store")
    {
        public static ResponseData Html(string body) =>
            new(200, Encoding.UTF8.GetBytes(body), "text/html; charset=utf-8");

        public static ResponseData Json(int statusCode, string body) =>
            new(statusCode, Encoding.UTF8.GetBytes(body), "application/json; charset=utf-8");
    }
}
