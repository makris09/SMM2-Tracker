using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using Smm2ChallengeTracker.App.Models;
using Smm2ChallengeTracker.App.Services;

namespace Smm2ChallengeTracker.App;
public partial class MainWindow
{
    private CourseTrackingService _courseTracking = null!;
    private readonly ObsWebSocketClient _courseObs = new();
    private readonly DispatcherTimer _courseUiTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private bool _courseCloseReady;

    private CourseLayoutWindow? _courseLayoutWindow;
    private PlayHistoryWindow? _history;
    private EndlessGraph? _graph;
    private void Navigate(FrameworkElement page, System.Windows.Controls.Button button)
    {
        foreach (var item in new FrameworkElement[] { GamePanel, HistoryHost, GraphHost, SettingsHost, EditorHost })
            item.Visibility = item == page ? Visibility.Visible : Visibility.Collapsed;
        foreach (var item in new[] { GameButton, HistoryButton, GraphButton, SettingsButton })
            if (item == button) item.Background = StartBrush; else item.ClearValue(System.Windows.Controls.Control.BackgroundProperty);
    }
    private void Game_Click(object sender, RoutedEventArgs e)
    {
        Navigate(GamePanel, GameButton);
        RefreshQuickPresets();
    }
    private void RefreshQuickPresets()
    {
        try
        {
            var presets = CourseLayoutWindow.ReadPresets();
            var state = JsonSerializer.SerializeToElement(_courseTracking.Snapshot());
            var layout = state.GetProperty("OverlayLayout").GetRawText();
            var current = presets.FirstOrDefault(pair => pair.Value.Width == state.GetProperty("OverlayWidth").GetInt32()
                && pair.Value.Height == state.GetProperty("OverlayHeight").GetInt32() && JsonSerializer.Serialize(pair.Value.Elements) == layout).Key;
            QuickPresets.ItemsSource = presets.Keys.ToList();
            QuickPresets.SelectedItem = current;
            QuickPresets.IsEnabled = presets.Count > 0;
            PresetInfo.Text = presets.Count == 0 ? "오버레이 설정에서 배치 프리셋을 저장하세요." :
                current == null ? "현재 배치 · 사용자 지정" : "현재 배치 · " + current;
        }
        catch (Exception ex)
        {
            QuickPresets.ItemsSource = null; QuickPresets.IsEnabled = false;
            PresetInfo.Text = "프리셋 읽기 실패 · " + ex.Message;
        }
    }
    private void PresetSelected(object sender, RoutedEventArgs e)
    {
        if (ApplyQuickPreset != null) ApplyQuickPreset.IsEnabled = QuickPresets.SelectedItem is string;
    }
    private void ApplyQuickPreset_Click(object sender, RoutedEventArgs e)
    {
        if (QuickPresets.SelectedItem is not string name) return;
        try
        {
            if (!CourseLayoutWindow.ReadPresets().TryGetValue(name, out var preset))
            { RefreshQuickPresets(); return; }
            if (_courseLayoutWindow?.MayClose() == false) return;
            _courseTracking.SetOverlayLayout(preset.Elements, preset.Width, preset.Height);
            EditorHost.Content = null; _courseLayoutWindow = null;
            PresetInfo.Text = "현재 배치 · " + name;
        }
        catch (Exception ex) { PresetInfo.Text = "적용 실패 · " + ex.Message; }
    }
    private void History_Click(object sender, RoutedEventArgs e)
    {
        if (_history == null) HistoryHost.Content = _history = new PlayHistoryWindow(_courseTracking);
        else _history.Reload();
        Navigate(HistoryHost, HistoryButton);
    }
    private void Graph_Click(object sender, RoutedEventArgs e)
    {
        if (_graph == null) GraphHost.Content = _graph = new EndlessGraph(_courseTracking);
        _graph.Refresh(); Navigate(GraphHost, GraphButton);
    }
    private string CourseOptionsPath => Path.Combine(App.DataDirectory, "course-connection.json");
    private string _courseLinksBaseUrl = "";
    private void CourseLayout_Click(object sender, RoutedEventArgs e)
    {
        if (_courseLayoutWindow == null)
        {
            var url = $"http://127.0.0.1:{_overlayServer.Port}/course-combined.html";
            _courseLayoutWindow = new CourseLayoutWindow(_courseTracking, url);
            _courseLayoutWindow.Applied += () => { EditorHost.Content = null; _courseLayoutWindow = null; ShowCourseWindow(true); };
            EditorHost.Content = _courseLayoutWindow;
        }
        Navigate(EditorHost, SettingsButton);
    }
    private void InitializeCourseTracking()
    {
        _courseTracking = new CourseTrackingService(Path.Combine(App.DataDirectory, "course-tracker.json"));
        var settings = new CourseConnectionSettings();
        if (File.Exists(CourseOptionsPath))
        {
            try { settings = JsonSerializer.Deserialize<CourseConnectionSettings>(File.ReadAllText(CourseOptionsPath)) ?? settings; }
            catch (JsonException) { CourseActionStatus.Text = "OBS 설정 파일을 읽지 못했습니다. 입력값을 확인하세요."; }
        }
        CourseObsAddress.Text = settings.Address; CourseSourceInput.Text = settings.SourceName;
        CourseTesseractInput.Text = settings.TesseractPath; CourseLanguagesInput.Text = settings.Languages;
        CourseImageInput.Text = settings.ImagePath;
        CourseCaptureIntervalInput.Text = (settings.CaptureIntervalMs / 1000.0).ToString();
        InitializeCourseAnimationSettings();
        RefreshQuickPresets();
        _courseUiTimer.Tick += (_, _) => RenderCourseState(); _courseUiTimer.Start();
        Closing += async (_, args) =>
        {
            if (_courseCloseReady) return;
            args.Cancel = true;
            if (_courseLayoutWindow?.MayClose() == false) return;
            _courseUiTimer.Stop();
            try { await _courseTracking.StopAsync(); }
            catch (Exception ex) { CourseActionStatus.Text = "기록 저장 실패: " + ex.Message; _courseUiTimer.Start(); return; }
            _courseObs.Dispose(); _courseCloseReady = true;
            // StopAsync can complete synchronously; return from Closing before closing again.
            await Dispatcher.InvokeAsync(Close);
        };
    }
    private void ShowCourseWindow(bool urls)
    {
        CourseSettingsPanel.Visibility = urls ? Visibility.Collapsed : Visibility.Visible;
        CourseUrlsPanel.Visibility = urls ? Visibility.Visible : Visibility.Collapsed;
        Navigate(SettingsHost, SettingsButton);
        SettingsHost.ScrollToTop();
    }
    private void CourseSettings_Click(object sender, RoutedEventArgs e) => ShowCourseWindow(false);
    private void CourseUrls_Click(object sender, RoutedEventArgs e) => ShowCourseWindow(true);
    private void CourseSaveSettings_Click(object sender, RoutedEventArgs e)
    {
        try { SaveCourseOptions(CourseOptions()); CourseActionStatus.Text = "캡쳐 설정을 저장했습니다. 다음 캡쳐 시작부터 적용됩니다."; }
        catch (Exception ex) { CourseActionStatus.Text = "설정 저장 실패: " + ex.Message; }
    }
    internal static string CopyText(string text, string success)
    {
        try
        {
            Clipboard.SetText(text);
            return success;
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            return "클립보드를 사용할 수 없습니다. 잠시 후 다시 복사해 주세요.";
        }
    }

    private void InitializeCourseAnimationSettings()
    {
        var state = JsonSerializer.SerializeToElement(_courseTracking.Snapshot());
        var directions = state.GetProperty("OverlayDirections");
        foreach (var (key, label) in new[] { ("course-time", "플레이 시간"), ("course-code", "맵 코드"),
            ("course-deaths", "사망 횟수"), ("course-title", "맵 제목"), ("course-creator", "만든 사람") })
        {
            var row = new System.Windows.Controls.StackPanel
            { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            row.Children.Add(new System.Windows.Controls.TextBlock
            { Text = label, Width = 150, VerticalAlignment = VerticalAlignment.Center });
            var input = new System.Windows.Controls.ComboBox { Width = 320 };
            var saved = directions.TryGetProperty(key, out var value) ? value.GetString() : "left";
            foreach (var (direction, caption) in new[] { ("left", "왼쪽에서 등장 / 왼쪽으로 퇴장"),
                ("right", "오른쪽에서 등장 / 오른쪽으로 퇴장"), ("up", "위에서 등장 / 위로 퇴장"), ("down", "아래에서 등장 / 아래로 퇴장"),
                ("fade", "페이드 인 / 페이드 아웃"), ("none", "효과 없이 표시 / 숨김") })
            {
                var item = new System.Windows.Controls.ComboBoxItem { Tag = direction, Content = caption };
                input.Items.Add(item); if (direction == saved) input.SelectedItem = item;
            }
            if (input.SelectedIndex < 0) input.SelectedIndex = 0;
            input.SelectionChanged += (_, _) =>
            {
                var direction = ((System.Windows.Controls.ComboBoxItem)input.SelectedItem).Tag.ToString()!;
                try { _courseTracking.SetOverlayDirection(key, direction); CourseActionStatus.Text = label + " 이동 방향을 저장했습니다."; }
                catch (Exception ex) { CourseActionStatus.Text = "방향 저장 실패: " + ex.Message; }
            };
            row.Children.Add(input); CourseAnimationRows.Children.Add(row);
        }
    }
    private CourseConnectionSettings CourseOptions() => new()
    {
        Address = CourseObsAddress.Text.Trim(), SourceName = CourseSourceInput.Text.Trim(),
        TesseractPath = CourseTesseractInput.Text.Trim(), Languages = CourseLanguagesInput.Text.Trim(),
        ImagePath = CourseImageInput.Text.Trim(), CaptureIntervalMs = ReadCaptureInterval()
    };
    private void SaveCourseOptions(CourseConnectionSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(CourseOptionsPath)!);
        File.WriteAllText(CourseOptionsPath + ".tmp", JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(CourseOptionsPath + ".tmp", CourseOptionsPath, true);
    }
    private async void CourseConnect_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await _courseTracking.StopAsync();
            await _courseObs.ConnectAsync(CourseObsAddress.Text.Trim(), CourseObsPassword.Password);
            var result = await _courseObs.RequestAsync("GetInputList");
            var selected = CourseSourceInput.Text;
            CourseSourceInput.ItemsSource = result.GetProperty("inputs").EnumerateArray()
                .Where(x => x.GetProperty("inputKind").GetString() != "browser_source")
                .Select(x => x.GetProperty("inputName").GetString()).ToList();
            CourseSourceInput.Text = selected;
            CourseActionStatus.Text = "OBS 연결 완료. 캡처보드 영상 소스를 선택하세요.";
        }
        catch (Exception ex) { CourseActionStatus.Text = "OBS 연결 실패: " + ex.Message; }
    }
    private int ReadCaptureInterval()
    {
        if (!double.TryParse(CourseCaptureIntervalInput.Text, out var seconds) || !double.IsFinite(seconds) || seconds < .1 || seconds > 10)
            throw new ArgumentException("캡쳐 간격은 0.1~10초로 입력하세요.");
        return (int)Math.Round(seconds * 1000);
    }
    private bool _captureChanging;
    private bool _stoppingCapture;
    private readonly System.Collections.ObjectModel.ObservableCollection<RecentPlay> _recentPlays = [];
    private sealed record RecentPlay(string Id, string Title, string Code, int Attempt, string DurationText, int Deaths, string Status);
    private static string FormatPlayTime(double seconds)
    {
        var time = TimeSpan.FromSeconds(seconds);
        return $"{(long)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}";
    }

    private void RenderCapture(bool tracking)
    {
        var label = _captureChanging ? (_stoppingCapture ? "중지하는 중" : "시작하는 중") : tracking ? "캡처 중지" : "캡처 시작";
        CaptureLabel.Text = label;
        System.Windows.Automation.AutomationProperties.SetName(CourseCaptureButton, label);
        CaptureIcon.Text = _captureChanging ? "\uE823" : tracking ? "\uE71A" : "\uE768";
        CaptureStatus.Text = _captureChanging ? label + "…" : tracking ? "●  캡처 중" : "○  캡처 대기";
        CaptureStatus.Foreground = tracking ? System.Windows.Media.Brushes.Aquamarine : System.Windows.Media.Brushes.LightSteelBlue;
        CourseCaptureButton.Background = tracking ? StopBrush : StartBrush;
    }
    private static readonly System.Windows.Media.Brush StartBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(81, 86, 184));
    private static readonly System.Windows.Media.Brush StopBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(139, 65, 77));
    private async void CourseCapture_Click(object sender, RoutedEventArgs e)
    {
        if (_captureChanging) return;
        _stoppingCapture = JsonSerializer.SerializeToElement(_courseTracking.Snapshot()).GetProperty("Tracking").GetBoolean();
        _captureChanging = true; CourseCaptureButton.IsEnabled = false; RenderCapture(_stoppingCapture);
        try
        {
            if (_stoppingCapture)
            { await _courseTracking.StopAsync(); CourseActionStatus.Text = "캡쳐를 중지하고 기록을 저장했습니다."; }
            else
            {
                var options = CourseOptions();
                if ((!PaddleReader.Installed && string.IsNullOrWhiteSpace(options.TesseractPath)) || string.IsNullOrWhiteSpace(options.Languages))
                    throw new InvalidOperationException("Tesseract 경로와 언어를 입력하세요.");
                if (string.IsNullOrWhiteSpace(options.ImagePath))
                {
                    if (string.IsNullOrWhiteSpace(options.SourceName))
                        throw new InvalidOperationException("캡쳐 설정에서 캡처보드 영상 소스를 지정하세요.");
                    CourseActionStatus.Text = "OBS에 연결하는 중입니다…";
                    await _courseObs.ConnectAsync(options.Address, CourseObsPassword.Password);
                }
                SaveCourseOptions(options); await _courseTracking.StartAsync(_courseObs, options);
                CourseActionStatus.Text = $"{options.CaptureIntervalMs / 1000.0:0.###}초 간격으로 캡쳐를 시작했습니다.";
            }
        }
        catch (Exception ex) { CourseActionStatus.Text = ex.Message; }
        finally { _captureChanging = false; CourseCaptureButton.IsEnabled = true; RenderCourseState(); }
    }
    private void CourseSetClears_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!int.TryParse(CourseClearsInput.Text.Trim(), out var value)) throw new InvalidOperationException("클리어 수를 정수로 입력하세요.");
            _courseTracking.SetEndlessClears(value);
            CourseActionStatus.Text = "수동 클리어 수를 저장했습니다. 이후 OCR 값이 인식되면 우선 적용합니다.";
            RenderCourseState();
        }
        catch (Exception ex) { CourseActionStatus.Text = ex.Message; }
    }
    private void CourseSelectImage_Click(object sender, RoutedEventArgs e)
    { var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "이미지|*.png;*.jpg;*.jpeg;*.bmp" }; if (dialog.ShowDialog() == true) CourseImageInput.Text = dialog.FileName; }
    private void CourseClearImage_Click(object sender, RoutedEventArgs e) { CourseImageInput.Text = ""; CourseActionStatus.Text = "OBS 영상 소스를 사용합니다."; }
    private void CourseCorrect_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var json = JsonSerializer.SerializeToElement(_courseTracking.Snapshot());
            var course = json.GetProperty("Course");
            if (course.ValueKind == JsonValueKind.Null) throw new InvalidOperationException("보정할 맵 기록이 없습니다.");
            _courseTracking.CorrectCurrent(new CourseInfo(course.GetProperty("Code").GetString()!, CourseCorrectTitle.Text.Trim(), CourseCorrectCreator.Text.Trim(), "", null));
            CourseActionStatus.Text = "맵 정보를 보정했습니다.";
        }
        catch (Exception ex) { CourseActionStatus.Text = ex.Message; }
    }
    private void RenderCourseState()
    {
        var baseUrl = $"http://127.0.0.1:{_overlayServer.Port}";
        // Keep the same TextBox instances while polling so drag selections survive.
        if (_courseLinksBaseUrl != baseUrl)
        {
            _courseLinksBaseUrl = baseUrl;
            CourseOverlayLinks.ItemsSource = new[] { new { Label = "통합 오버레이", Url = $"{baseUrl}/course-combined.html" } };
        }
        RenderDashboard(JsonSerializer.SerializeToElement(_courseTracking.Snapshot()));
        if (GraphHost.IsVisible) _graph?.UpdateIfChanged();
    }
    private void RenderDashboard(JsonElement data)
    {
        var tracking = data.GetProperty("Tracking").GetBoolean();
        RenderCapture(tracking);
        var endless = data.GetProperty("IsEndless").GetBoolean();
        var lives = data.GetProperty("EndlessLives");
        var livesText = lives.ValueKind == JsonValueKind.Null ? "미확인" : lives.GetInt32().ToString();
        var clearsText = data.GetProperty("EndlessClearsKnown").GetBoolean() ? data.GetProperty("EndlessClears").GetInt32().ToString() : "미확인";
        CourseClearsStatus.Text = $"{(endless ? "어마챌 진행 중" : "어마챌 종료 / 대기")} · 목숨 {livesText} · 클리어 {clearsText}\n" +
            $"목숨: {data.GetProperty("EndlessLivesSource").GetString()} · 클리어: {data.GetProperty("EndlessClearsSource").GetString()}" +
            (data.GetProperty("ClearOcrPending").GetBoolean() ? " · 다음 어마챌 화면에서 클리어 수 확인 대기" : "") +
            "\n" + data.GetProperty("ClearOcrError").GetString();
        var course = data.GetProperty("Course");
        var active = course.ValueKind == JsonValueKind.Object && data.GetProperty("IsCourseActive").GetBoolean();
        CourseLiveTitle.Text = active ? course.GetProperty("Title").GetString() : "코스 시작 대기";
        if (string.IsNullOrWhiteSpace(CourseLiveTitle.Text)) CourseLiveTitle.Text = "제목 미확인";
        CourseLiveTitle.ToolTip = CourseLiveTitle.Text;
        CourseMode.Text = endless ? $"어마챌  ·  목숨 {livesText}  ·  {clearsText}클" : active ? course.GetProperty("Mode").GetString() : "";
        CourseCode.Text = active ? course.GetProperty("Code").GetString() : "맵 코드  —";
        CourseCreator.Text = "만든 사람   " + (active ? course.GetProperty("Creator").GetString() : "—");
        CourseTime.Text = active ? FormatPlayTime(course.GetProperty("ElapsedSeconds").GetDouble()) : "—";
        CourseAttempt.Text = active ? $"{course.GetProperty("Attempt").GetInt32()}회차" : "—";
        CourseDeaths.Text = active ? $"{course.GetProperty("Deaths").GetInt32()}회" : "—";
        CourseLiveHealth.Text = tracking ? $"{data.GetProperty("Source").GetString()}\n{data.GetProperty("IntervalMs").GetInt32() / 1000.0:0.###}초 간격 · {data.GetProperty("Detected").GetString()}\n{data.GetProperty("Error").GetString()}".TrimEnd()
            : "캡처를 시작하면 선택한 소스의 게임 화면을 읽습니다.";
        var captureError = data.GetProperty("Error").GetString();
        if (!tracking && !_captureChanging && !string.IsNullOrWhiteSpace(captureError))
        {
            CaptureStatus.Text = "⚠  캡처 오류";
            CaptureStatus.Foreground = System.Windows.Media.Brushes.LightSalmon;
            CourseLiveHealth.Text = captureError;
            if (CourseActionStatus.Text.EndsWith("캡쳐를 시작했습니다.")) CourseActionStatus.Text = "";
        }
        var recent = data.GetProperty("RecentRuns").EnumerateArray().Take(Math.Max(0, (int)((CourseHistoryList.ActualHeight - CourseHistoryList.ColumnHeaderHeight) / CourseHistoryList.RowHeight))).Select(x =>
            new RecentPlay(x.GetProperty("Id").GetString()!, x.GetProperty("Title").GetString()!, x.GetProperty("Code").GetString()!,
                x.GetProperty("Attempt").GetInt32(), FormatPlayTime(x.GetProperty("ElapsedSeconds").GetDouble()), x.GetProperty("Deaths").GetInt32(),
                x.GetProperty("ClearedAt").ValueKind != JsonValueKind.Null ? "클리어" :
                active && x.GetProperty("Id").GetString() == course.GetProperty("Id").GetString() ? (tracking ? "플레이 중" : "일시 중지") :
                string.IsNullOrEmpty(x.GetProperty("EndReason").GetString()) ? "기록됨" : x.GetProperty("EndReason").GetString()!)).ToList();
        CourseHistoryList.ItemsSource ??= _recentPlays;
        for (var i = 0; i < recent.Count; i++)
        {
            if (i == _recentPlays.Count) _recentPlays.Add(recent[i]);
            else if (_recentPlays[i] != recent[i]) _recentPlays[i] = recent[i];
        }
        while (_recentPlays.Count > recent.Count) _recentPlays.RemoveAt(_recentPlays.Count - 1);
        RecentEmpty.Visibility = recent.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        CourseEndlessHistoryList.ItemsSource = data.GetProperty("EndlessHistory").EnumerateArray().Select(x =>
            $"{x.GetProperty("At").GetDateTimeOffset().ToLocalTime():HH:mm:ss}  " +
            $"({(x.GetProperty("Lives").ValueKind == JsonValueKind.Null ? "?" : x.GetProperty("Lives").GetInt32().ToString())}, " +
            $"{(x.GetProperty("Clears").ValueKind == JsonValueKind.Null ? "?" : x.GetProperty("Clears").GetInt32().ToString())})  · {x.GetProperty("Source").GetString()}").ToList();
    }
}
