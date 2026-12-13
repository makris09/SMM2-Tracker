using System.IO;
using System.Text.Json;
using System.Windows;
using Smm2ChallengeTracker.App.Services;

namespace Smm2ChallengeTracker.App;

public partial class MainWindow : Window
{
    private readonly OverlayServer _overlayServer;

    public MainWindow(bool useTestPort = false)
    {
        InitializeComponent();
        InitializeCourseTracking();
        int port = 3892;
        var oldSettings = Path.Combine(App.DataDirectory, "state.json");
        if (File.Exists(oldSettings))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(oldSettings));
                if (doc.RootElement.TryGetProperty("Server", out var server) && server.TryGetProperty("Port", out var value) && value.TryGetInt32(out var saved) && saved is >= 1024 and <= 65535) port = saved;
            }
            catch (JsonException) { }
        }
        _overlayServer = new OverlayServer(_courseTracking.OverlaySnapshot, useTestPort ? 0 : port);
        _overlayServer.Start();
        Closed += (_, _) => _overlayServer.Dispose();
        RenderCourseState();
    }
}
