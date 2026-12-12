using System.IO;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Smm2ChallengeTracker.App.Services;

public sealed class ObsWebSocketClient : IDisposable
{
    private ClientWebSocket? _socket;
    private readonly SemaphoreSlim _gate = new(1, 1);
    public bool Connected => _socket?.State == WebSocketState.Open;
    public static string Authentication(string password, string salt, string challenge)
    {
        var secret = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(password + salt)));
        return Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(secret + challenge)));
    }
    public async Task ConnectAsync(string address, string password, CancellationToken token = default)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || (uri.Scheme != "ws" && uri.Scheme != "wss"))
            throw new InvalidOperationException("OBS 주소는 ws://127.0.0.1:4455 형식이어야 합니다.");
        await _gate.WaitAsync(token);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token); timeout.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            _socket?.Dispose(); _socket = new ClientWebSocket();
            await _socket.ConnectAsync(uri, timeout.Token);
            var hello = await ReceiveAsync(timeout.Token);
            if (hello.GetProperty("op").GetInt32() != 0) throw new IOException("OBS WebSocket 5 연결 응답이 아닙니다.");
            var identify = new Dictionary<string, object> { ["rpcVersion"] = 1, ["eventSubscriptions"] = 0 };
            if (hello.GetProperty("d").TryGetProperty("authentication", out var auth))
                identify["authentication"] = Authentication(password, auth.GetProperty("salt").GetString()!, auth.GetProperty("challenge").GetString()!);
            await SendAsync(new { op = 1, d = identify }, timeout.Token);
            var identified = await ReceiveAsync(timeout.Token);
            if (identified.GetProperty("op").GetInt32() != 2) throw new IOException("OBS 인증에 실패했습니다.");
        }
        catch { _socket?.Dispose(); _socket = null; throw; }
        finally { _gate.Release(); }
    }
    public async Task<JsonElement> RequestAsync(string type, object? data = null, CancellationToken token = default)
    {
        await _gate.WaitAsync(token);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token); timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            if (!Connected) throw new IOException("OBS가 연결되지 않았습니다.");
            var id = Guid.NewGuid().ToString("N");
            await SendAsync(new { op = 6, d = new { requestType = type, requestId = id, requestData = data ?? new { } } }, timeout.Token);
            while (true)
            {
                var response = await ReceiveAsync(timeout.Token);
                if (response.GetProperty("op").GetInt32() != 7) continue;
                var d = response.GetProperty("d");
                if (d.GetProperty("requestId").GetString() != id) continue;
                var status = d.GetProperty("requestStatus");
                if (!status.GetProperty("result").GetBoolean())
                    throw new InvalidOperationException(status.TryGetProperty("comment", out var comment) ? comment.GetString() : "OBS 요청 실패");
                return d.TryGetProperty("responseData", out var result) ? result.Clone() : JsonSerializer.SerializeToElement(new { });
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or WebSocketException or IOException)
        { _socket?.Dispose(); _socket = null; throw; }
        finally { _gate.Release(); }
    }
    private Task SendAsync(object message, CancellationToken token) =>
        _socket!.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(message)), WebSocketMessageType.Text, true, token);
    private async Task<JsonElement> ReceiveAsync(CancellationToken token)
    {
        using var memory = new MemoryStream(); var buffer = new byte[65536];
        WebSocketReceiveResult result;
        do
        {
            result = await _socket!.ReceiveAsync(new ArraySegment<byte>(buffer), token);
            if (result.MessageType == WebSocketMessageType.Close) throw new IOException("OBS 연결이 종료되었습니다. 암호와 서버 설정을 확인하세요.");
            memory.Write(buffer, 0, result.Count);
            if (memory.Length > 24 * 1024 * 1024) throw new IOException("OBS 이미지 응답이 너무 큽니다.");
        } while (!result.EndOfMessage);
        using var json = JsonDocument.Parse(memory.ToArray());
        return json.RootElement.Clone();
    }
    public void Dispose() { _socket?.Abort(); _socket?.Dispose(); }
}

