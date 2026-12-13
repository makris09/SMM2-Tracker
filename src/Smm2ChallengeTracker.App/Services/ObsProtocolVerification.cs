using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
namespace Smm2ChallengeTracker.App.Services;

public static class ObsProtocolVerification
{
    internal static async Task<bool> CheckQueuedShutdownAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        // Accept TCP but withhold the WebSocket handshake so the request must wait.
        using var client = new ObsWebSocketClient();
        var connection = client.ConnectAsync($"ws://127.0.0.1:{port}", "", timeout.Token);
        using var peer = await listener.AcceptTcpClientAsync(timeout.Token);
        var requests = Enumerable.Range(0, 8)
            .Select(_ => client.RequestAsync("GetInputList", token: timeout.Token))
            .ToArray();
        var queued = requests.All(request => !request.IsCompleted);
        client.Dispose();
        peer.Dispose();

        try { await connection; }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or
            IOException or ObjectDisposedException) { }

        try { await Task.WhenAll(requests).WaitAsync(timeout.Token); }
        catch (ObjectDisposedException)
        {
            return queued && requests.All(request => request.Exception?.InnerException is ObjectDisposedException)
                && !client.Connected;
        }
        return false;
    }

    public static async Task<bool> RunAsync(Func<string, Task<bool>>? captureStart = null)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var token = timeout.Token;
        var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var server = Task.Run(async () =>
        {
            using var tcp = await listener.AcceptTcpClientAsync(token); var stream = tcp.GetStream();
            var header = new StringBuilder(); var one = new byte[1];
            while (!header.ToString().EndsWith("\r\n\r\n"))
            { if (await stream.ReadAsync(one, token) == 0 || header.Length > 8192) throw new IOException("Invalid handshake"); header.Append((char)one[0]); }
            var key = header.ToString().Split("\r\n").Single(x => x.StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase)).Split(':', 2)[1].Trim();
            var accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
            await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n"), token);
            using var socket = WebSocket.CreateFromStream(stream, true, null, TimeSpan.FromSeconds(20));
            async Task Send(object value)
            {
                var bytes = JsonSerializer.SerializeToUtf8Bytes(value); var half = bytes.Length / 2;
                await socket.SendAsync(new ArraySegment<byte>(bytes, 0, half), WebSocketMessageType.Text, false, token);
                await socket.SendAsync(new ArraySegment<byte>(bytes, half, bytes.Length - half), WebSocketMessageType.Text, true, token);
            }
            async Task<JsonElement> Receive()
            {
                using var bytes = new MemoryStream(); var buffer = new byte[4096]; WebSocketReceiveResult response;
                do { response = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token); bytes.Write(buffer, 0, response.Count); } while (!response.EndOfMessage);
                using var json = JsonDocument.Parse(bytes.ToArray()); return json.RootElement.Clone();
            }
            await Send(new { op = 0, d = new { rpcVersion = 1, authentication = new { salt = "test-salt", challenge = "test-challenge" } } });
            var identify = await Receive();
            var secret = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes("test-passwordtest-salt")));
            var expected = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(secret + "test-challenge")));
            if (identify.GetProperty("op").GetInt32() != 1 || identify.GetProperty("d").GetProperty("authentication").GetString() != expected) return false;
            await Send(new { op = 2, d = new { negotiatedRpcVersion = 1 } });
            var request = (await Receive()).GetProperty("d");
            var data = request.GetProperty("requestData");
            var valid = request.GetProperty("requestType").GetString() == "GetSourceScreenshot" &&
                data.GetProperty("imageWidth").GetInt32() == 1920 && data.GetProperty("imageHeight").GetInt32() == 1080;
            await Send(new { op = 5, d = new { eventType = "TestEvent" } });
            using var source = typeof(CourseVision).Assembly.GetManifestResourceStream("Smm2ChallengeTracker.App.Assets.course-start.png")!;
            using var image = new MemoryStream(); await source.CopyToAsync(image, token);
            await Send(new { op = 7, d = new { requestId = request.GetProperty("requestId").GetString(), requestStatus = new { result = true, code = 100 },
                responseData = new { imageData = "data:image/png;base64," + Convert.ToBase64String(image.ToArray()) } } });
            if (captureStart is not null) { await Task.Delay(500, token); return valid; }
            var failed = (await Receive()).GetProperty("d");
            await Send(new { op = 7, d = new { requestId = failed.GetProperty("requestId").GetString(), requestStatus = new { result = false, code = 600, comment = "missing source" } } });
            return valid;
        }, token);
        try
        {
            if (captureStart is not null)
                return await captureStart($"ws://127.0.0.1:{port}") && await server;
            using var client = new ObsWebSocketClient();
            await client.ConnectAsync($"ws://127.0.0.1:{port}", "test-password", token);
            var response = await client.RequestAsync("GetSourceScreenshot", new { sourceName = "Capture", imageFormat = "jpg", imageWidth = 1920, imageHeight = 1080 }, token);
            var image = response.GetProperty("imageData").GetString()!;
            var frame = GameFrame.Decode(Convert.FromBase64String(image[(image.IndexOf(',') + 1)..]));
            var detected = new CourseVision().Detect(frame).Signal == Models.CourseSignal.Start;
            var failureHandled = false;
            try { await client.RequestAsync("GetMissingSource", token: token); } catch (InvalidOperationException ex) { failureHandled = ex.Message == "missing source"; }
            return detected && failureHandled && await server;
        }
        finally { listener.Stop(); }
    }
}
