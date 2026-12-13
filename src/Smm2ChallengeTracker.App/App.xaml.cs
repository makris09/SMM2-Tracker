using System.IO;
using System.Windows;
using Smm2ChallengeTracker.App.Services;
using TrackerWindow = Smm2ChallengeTracker.App.MainWindow;

namespace Smm2ChallengeTracker.App;

public partial class App : Application
{
    public static string DataDirectory { get; private set; } = Path.Combine(AppContext.BaseDirectory, "data");
    public App()
    {
        DispatcherUnhandledException += (_, args) =>
        {
            WriteStartupLog(args.Exception);
            MessageBox.Show(args.Exception.Message, "SMM2 Tracker 시작 오류", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
            Shutdown(1);
        };
    }
    protected override void OnExit(ExitEventArgs e)
    {
        PaddleReader.Stop();
        base.OnExit(e);
    }


    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (GetArgumentValue(e.Args, "--data-dir") is { } dataDirectory) DataDirectory = Path.GetFullPath(dataDirectory);
        if (GetArgumentValue(e.Args, "--video-replay") is { } replayFolder)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var report = GetArgumentValue(e.Args, "--report") ?? Path.Combine(replayFolder, "replay-report.json");
            try { Shutdown(await VideoReplayVerification.RunAsync(replayFolder, report) ? 0 : 1); }
            catch (Exception ex) { await WriteFailureReportAsync(report, ex); Shutdown(1); }
            return;
        }

        if (e.Args.Contains("--smoke-test", StringComparer.OrdinalIgnoreCase) || e.Args.Contains("--course-test", StringComparer.OrdinalIgnoreCase))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var outputPath = GetArgumentValue(e.Args, "--report") ?? Path.Combine(AppContext.BaseDirectory, "verification-report.json");
            try
            {
                var result = await CourseVerification.RunReportAsync(outputPath);
                Shutdown(result ? 0 : 1);
            }
            catch (Exception ex)
            {
                await WriteFailureReportAsync(outputPath, ex);
                Shutdown(1);
            }
            return;
        }

        try
        {
            var isolatedWindowCheck = GetArgumentValue(e.Args, "--data-dir") is not null &&
                (e.Args.Contains("--course-ui-test", StringComparer.OrdinalIgnoreCase) ||
                 e.Args.Contains("--verify-window-close", StringComparer.OrdinalIgnoreCase));
            var window = isolatedWindowCheck ? TrackerWindow.CreateVerificationWindow() : new TrackerWindow();
            window.Show();
            if (e.Args.Contains("--course-ui-test", StringComparer.OrdinalIgnoreCase) &&
                GetArgumentValue(e.Args, "--data-dir") is not null)
            {
                await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                var reportPath = GetArgumentValue(e.Args, "--report") ?? Path.Combine(DataDirectory, "course-ui.json");
                try { await window.VerifyCourseWindowsAsync(reportPath); }
                catch (Exception ex) { await WriteFailureReportAsync(reportPath, ex); Shutdown(1); return; }
                window.Close();
                return;
            }
            // Isolated lifecycle verification: exercise the real WPF Close path.
            // Hidden processes can expose a helper HWND to Process.CloseMainWindow.
            if (e.Args.Contains("--verify-window-close", StringComparer.OrdinalIgnoreCase) &&
                GetArgumentValue(e.Args, "--data-dir") is not null)
            {
                var closeTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
                closeTimer.Tick += (_, _) => { closeTimer.Stop(); window.Close(); };
                closeTimer.Start();
            }
        }
        catch (Exception ex)
        {
            WriteStartupLog(ex);
            MessageBox.Show(ex.Message, "SMM2 Tracker 시작 오류", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private static Task WriteFailureReportAsync(string path, Exception error) => File.WriteAllTextAsync(path, System.Text.Json.JsonSerializer.Serialize(new { errors = new[] {error.ToString()} }));

    private static string? GetArgumentValue(IReadOnlyList<string> args, string name)
    {
        for (var index = 0; index < args.Count - 1; index++)
        {
            if (string.Equals(args[index], name, StringComparison.OrdinalIgnoreCase))
            {
                return args[index + 1];
            }
        }

        return null;
    }

    private static void WriteStartupLog(Exception exception)
    {
        try
        {
            File.WriteAllText(
                Path.Combine(AppContext.BaseDirectory, "startup-error.log"),
                exception.ToString());
        }
        catch
        {
            // Last-resort logging should never create a second startup failure.
        }
    }
}
