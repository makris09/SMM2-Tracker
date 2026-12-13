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
    internal bool UsedPassword { get; private set; }

    internal static Uri ParseAddress(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme is not ("ws" or "wss"))
            throw new InvalidOperationException("OBS 주소는 ws://127.0.0.1:4455 형식으로 입력하세요.");
        if (uri.UserInfo.Length != 0 || uri.Fragment.Length != 0 || uri.Query.Length != 0)
            throw new InvalidOperationException("서버 주소에서 로그인 정보와 추가 옵션을 빼고 암호는 암호 칸에 입력하세요.");
        return uri;
    }

    public async Task ConnectAsync(string address, string password, CancellationToken token = default)
    {
        var uri = ParseAddress(address);
        await _gate.WaitAsync(token);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token); timeout.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            UsedPassword = false;
            _socket?.Dispose();
            _socket = new ClientWebSocket();
            await _socket.ConnectAsync(uri, timeout.Token);
            var hello = await ReceiveAsync(timeout.Token);
            if (!hello.TryGetProperty("op", out var op) || op.GetInt32() != 0)
                throw new IOException("OBS 서버 응답을 확인할 수 없습니다. 서버 주소와 WebSocket 설정을 확인하세요.");
            var identify = new Dictionary<string, object> { ["rpcVersion"] = 1, ["eventSubscriptions"] = 0 };
            if (hello.GetProperty("d").TryGetProperty("authentication", out var auth))
                identify["authentication"] = Authentication(password, auth.GetProperty("salt").GetString()!, auth.GetProperty("challenge").GetString()!);
            await SendAsync(new { op = 1, d = identify }, timeout.Token);
            var identified = await ReceiveAsync(timeout.Token);
            if (identified.GetProperty("op").GetInt32() != 2)
                throw new IOException("OBS에 로그인하지 못했습니다. WebSocket 서버 설정에서 암호를 확인하세요.");
            UsedPassword = identify.ContainsKey("authentication");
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
            if (result.MessageType == WebSocketMessageType.Close) throw new IOException("OBS 연결이 끊겼습니다. WebSocket 서버 설정과 암호를 확인하세요.");
            memory.Write(buffer, 0, result.Count);
            if (memory.Length > 24 * 1024 * 1024) throw new IOException("OBS 이미지 응답이 너무 큽니다.");
        } while (!result.EndOfMessage);
        using var json = JsonDocument.Parse(memory.ToArray());
        return json.RootElement.Clone();
    }
    public void Dispose() { _socket?.Abort(); _socket?.Dispose(); }
}

