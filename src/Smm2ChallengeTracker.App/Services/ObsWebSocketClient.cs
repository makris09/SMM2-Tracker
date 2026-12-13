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
    private bool _disposed;
    private int _operations;
    public bool Connected
    {
        get { lock (_gate) return !_disposed && _socket?.State == WebSocketState.Open; }
    }

    public static string Authentication(string password, string salt, string challenge)
    {
        var secret = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(password + salt)));
        return Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(secret + challenge)));
    }
    internal bool UsedPassword { get; private set; }

    internal static Uri? ValidateAddress(string address, out string error)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme is not ("ws" or "wss"))
        {
            error = "OBS 주소는 ws://127.0.0.1:4455 형식으로 입력하세요.";
            return null;
        }
        if (uri.UserInfo.Length != 0 || uri.Fragment.Length != 0 || uri.Query.Length != 0)
        {
            error = "서버 주소에서 로그인 정보와 추가 옵션을 빼고 암호는 암호 칸에 입력하세요.";
            return null;
        }
        error = "";
        return uri;
    }

    internal static Uri ParseAddress(string address) =>
        ValidateAddress(address, out var error) ?? throw new InvalidOperationException(error);

    public async Task ConnectAsync(string address, string password, CancellationToken token = default)
    {
        var uri = ParseAddress(address);
        await EnterAsync(token);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            UsedPassword = false;
            var socket = GetSocket(reconnect: true);
            await socket.ConnectAsync(uri, timeout.Token);
            var hello = await ReceiveAsync(socket, timeout.Token);
            if (!hello.TryGetProperty("op", out var op) || op.GetInt32() != 0)
                throw new IOException("OBS 서버 응답을 확인할 수 없습니다. 서버 주소와 WebSocket 설정을 확인하세요.");
            var identify = new Dictionary<string, object> { ["rpcVersion"] = 1, ["eventSubscriptions"] = 0 };
            if (hello.GetProperty("d").TryGetProperty("authentication", out var auth))
                identify["authentication"] = Authentication(password, auth.GetProperty("salt").GetString()!, auth.GetProperty("challenge").GetString()!);
            await SendAsync(socket, new { op = 1, d = identify }, timeout.Token);
            var identified = await ReceiveAsync(socket, timeout.Token);
            if (identified.GetProperty("op").GetInt32() != 2)
                throw new IOException("OBS에 로그인하지 못했습니다. WebSocket 서버 설정에서 암호를 확인하세요.");
            UsedPassword = identify.ContainsKey("authentication");
        }
        catch
        {
            lock (_gate) CloseSocketLocked();
            throw;
        }
        finally { Leave(); }
    }
    public async Task<JsonElement> RequestAsync(string type, object? data = null, CancellationToken token = default)
    {
        await EnterAsync(token);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            var socket = GetSocket(reconnect: false);
            var id = Guid.NewGuid().ToString("N");
            await SendAsync(socket, new { op = 6, d = new { requestType = type, requestId = id, requestData = data ?? new { } } }, timeout.Token);
            while (true)
            {
                var response = await ReceiveAsync(socket, timeout.Token);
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
        {
            lock (_gate) CloseSocketLocked();
            throw;
        }
        finally { Leave(); }
    }

    // Recheck after the asynchronous wait. Dispose may abort the current operation,
    // but the semaphore owner is the only operation allowed to replace the socket.
    private ClientWebSocket GetSocket(bool reconnect)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (reconnect)
            {
                CloseSocketLocked();
                _socket = new ClientWebSocket();
            }
            else if (_socket?.State != WebSocketState.Open)
            {
                throw new IOException("OBS가 연결되지 않았습니다.");
            }
            return _socket;
        }
    }

    private static Task SendAsync(ClientWebSocket socket, object message, CancellationToken token) =>
        socket.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(message)), WebSocketMessageType.Text, true, token);
    private static async Task<JsonElement> ReceiveAsync(ClientWebSocket socket, CancellationToken token)
    {
        using var memory = new MemoryStream(); var buffer = new byte[65536];
        WebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token);
            if (result.MessageType == WebSocketMessageType.Close) throw new IOException("OBS 연결이 끊겼습니다. WebSocket 서버 설정과 암호를 확인하세요.");
            memory.Write(buffer, 0, result.Count);
            if (memory.Length > 24 * 1024 * 1024) throw new IOException("OBS 이미지 응답이 너무 큽니다.");
        } while (!result.EndOfMessage);
        using var json = JsonDocument.Parse(memory.ToArray());
        return json.RootElement.Clone();
    }
    // Closing the window can race a pending source list or screenshot.
    // Count waiters as well as the owner before disposing their semaphore.
    private async Task EnterAsync(CancellationToken token)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _operations++;
        }
        try { await _gate.WaitAsync(token); }
        catch
        {
            FinishOperation();
            throw;
        }
    }

    private void Leave()
    {
        _gate.Release();
        FinishOperation();
    }

    private void FinishOperation()
    {
        lock (_gate)
        {
            _operations--;
            if (_disposed && _operations == 0) ReleaseResourcesLocked();
        }
    }

    private void CloseSocketLocked()
    {
        _socket?.Dispose();
        _socket = null;
    }

    private void ReleaseResourcesLocked()
    {
        CloseSocketLocked();
        _gate.Dispose();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            if (_operations == 0) ReleaseResourcesLocked();
            else _socket?.Abort();
        }
    }
}

