using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Smm2ChallengeTracker.App.Services;

internal static class PaddleReader
{
    private static readonly string DirectoryPath = Path.Combine(AppContext.BaseDirectory, "ocr");
    public static bool Installed => File.Exists(Path.Combine(DirectoryPath, "python-path.txt"));
    private static readonly SemaphoreSlim Gate = new(1);
    private static Process? _worker;

    public static async Task<string> ReadAsync(string image, IEnumerable<string> languages, CancellationToken token)
    {
        await Gate.WaitAsync(token);
        try
        {
            if (_worker is null || _worker.HasExited)
            {
                Stop();
                var python = File.ReadAllText(Path.Combine(DirectoryPath, "python-path.txt")).Trim();
                var info = new ProcessStartInfo(python)
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8
                };
                info.ArgumentList.Add("-u");
                info.ArgumentList.Add(Path.Combine(DirectoryPath, "worker.py"));
                _worker = Process.Start(info) ?? throw new IOException("PaddleOCR를 시작할 수 없습니다.");
                _worker.ErrorDataReceived += (_, e) => Debug.WriteLine(e.Data);
                _worker.BeginErrorReadLine();
            }
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            await _worker.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new object[] { image, languages }).AsMemory(), timeout.Token);
            var line = await _worker.StandardOutput.ReadLineAsync(timeout.Token) ?? throw new IOException("PaddleOCR가 종료됐습니다.");
            using var result = JsonDocument.Parse(line);
            if (result.RootElement.TryGetProperty("error", out var error))
                throw new IOException("PaddleOCR: " + error.GetString());
            return result.RootElement.GetProperty("text").GetString() ?? "";
        }
        catch { Stop(); throw; }
        finally { Gate.Release(); }
    }

    public static void Stop()
    {
        if (_worker is null) return;
        if (!_worker.HasExited) _worker.Kill(entireProcessTree: true);
        _worker.Dispose();
        _worker = null;
    }
}
