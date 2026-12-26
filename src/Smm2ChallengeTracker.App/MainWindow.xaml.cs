using System.IO;
using System.Text.Json;
using System.Windows;
using Smm2ChallengeTracker.App.Services;

namespace Smm2ChallengeTracker.App;

public partial class MainWindow : Window
{
    private readonly OverlayServer _overlayServer;

    private void ResizeNavigation(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged) UpdateNavigation();
    }

    private void UpdateNavigation()
    {
        var compact = EditorHost.Visibility == Visibility.Visible || ActualWidth < 1040;
        Navigation.Width = compact ? 64 : 178;
        Navigation.Padding = new Thickness(compact ? 10 : 14, 24, compact ? 10 : 14, 24);
        AppName.Text = compact ? "SMM2" : "SMM2 Tracker";
        AppName.FontSize = compact ? 12 : 16;
        Brand.Width = compact ? 44 : double.NaN;
        Brand.Margin = new Thickness(compact ? 0 : 12, 0, 0, 20);
        // The game page has its own capture controls and status.
        var elsewhere = GamePanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        SidebarCaptureButton.Visibility = elsewhere;
        UpdateSidebarAction();
        SidebarDetails.Visibility = compact ? Visibility.Collapsed : elsewhere;
        CompactCapture.Visibility = compact ? elsewhere : Visibility.Collapsed;
    }

    public MainWindow() : this(false, new WindowsObsPasswords()) { }

    internal MainWindow(bool useTestPort, IObsPasswordStore passwords)
    {
        var settings = LoadOptions(out bool invalid);
        Ui.Initialize(settings.DisplayLanguage);
        InitializeComponent();
        if (invalid) CourseActionStatus.Text = Ui.InvalidSettings;
        SizeChanged += ResizeNavigation;
        _passwords = passwords;
        InitializeCourseTracking(settings, isolated: useTestPort);
        BindObsPasswords();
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
        DeathIcon.Source = OverlayAssets.DeathIcon;
        Closed += (_, _) => _overlayServer.Dispose();
        RenderCourseState();
    }
}
