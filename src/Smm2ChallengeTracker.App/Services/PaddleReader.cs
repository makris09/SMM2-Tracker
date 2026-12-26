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
    private static readonly CancellationTokenSource Shutdown = new();
    private static Process? _worker;

    public static async Task<string> ReadAsync(string image, IEnumerable<string> languages, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token, Shutdown.Token);
        await Gate.WaitAsync(timeout.Token).ConfigureAwait(false);
        try
        {
            if (_worker is null || _worker.HasExited)
            {
                StopWorker();
                var python = File.ReadAllText(Path.Combine(DirectoryPath, "python-path.txt")).Trim();
                var info = new ProcessStartInfo(python)
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8
                };
                info.ArgumentList.Add("-u");
                info.ArgumentList.Add(Path.Combine(DirectoryPath, "worker.py"));
                _worker = Process.Start(info) ?? throw new IOException(Ui.PaddleFailed);
                _worker.ErrorDataReceived += (_, e) => Debug.WriteLine(e.Data);
                _worker.BeginErrorReadLine();
            }
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            await _worker.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new object[] { image, languages }).AsMemory(), timeout.Token).ConfigureAwait(false);
            var line = await _worker.StandardOutput.ReadLineAsync(timeout.Token).ConfigureAwait(false) ?? throw new IOException(Ui.PaddleStopped);
            using var result = JsonDocument.Parse(line);
            if (result.RootElement.TryGetProperty("error", out var error))
                throw new IOException("PaddleOCR: " + (error.GetString() == "image_decode_failed"
                    ? Ui.ImageDecodeFailed : error.GetString()));
            return result.RootElement.GetProperty("text").GetString() ?? "";
        }
        catch { StopWorker(); throw; }
        finally { Gate.Release(); }
    }

    // Called once at application exit. Cancel I/O before waiting for the owner.
    public static void Stop()
    {
        Shutdown.Cancel();
        Gate.Wait();
        try { StopWorker(); }
        finally { Gate.Release(); }
    }

    // All callers already hold Gate, including the read failure path.
    private static void StopWorker()
    {
        using var worker = _worker;
        _worker = null;
        if (worker == null) return;
        try
        {
            if (!worker.HasExited) worker.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException) { } // Exited between the check and Kill.
    }
}
