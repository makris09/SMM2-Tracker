using System.IO;
using System.Windows.Controls;
using System.Windows.Input;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Smm2ChallengeTracker.App.Models;
using Smm2ChallengeTracker.App.Services;

namespace Smm2ChallengeTracker.App;
public partial class MainWindow
{
    private CourseTrackingService _courseTracking = null!;
    private readonly ObsWebSocketClient _courseObs = new();
    private readonly DispatcherTimer _courseUiTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private bool _courseCloseReady;
    private bool _imageCapture;

    private CourseLayoutWindow? _courseLayoutWindow;
    private PlayHistoryWindow? _history;
    private EndlessGraph? _graph;
    private void Navigate(FrameworkElement page, Button button)
    {
        CourseActionStatus.Text = "";
        if (SettingsHost.IsVisible) TrySaveOptions();
        if (HistoryHost.IsVisible) _history?.KeepMemo();
        foreach (var item in new FrameworkElement[] { GamePanel, HistoryHost, GraphHost, SettingsHost, EditorHost })
            item.Visibility = item == page ? Visibility.Visible : Visibility.Collapsed;
        if (_invalidOption != null) UpdateSaveAlert();
        UpdateNavigation();
        foreach (var item in new[] { GameButton, HistoryButton, GraphButton, UrlsButton, SettingsButton })
        {
            if (item == button)
            {
                item.SetResourceReference(BackgroundProperty, "SelectedBrush");
                item.SetResourceReference(ForegroundProperty, "AccentBrush");
            }
            else
            {
                item.ClearValue(BackgroundProperty);
                item.ClearValue(ForegroundProperty);
            }
        }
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
            var layout = CourseLayoutWindow.LayoutPreset.FromSnapshot(state);
            var current = CourseLayoutWindow.LayoutPreset.FindName(presets, layout.Signature());
            _appliedPreset = current;
            QuickPresets.ItemsSource = presets.Keys.ToList();
            QuickPresets.SelectedItem = current;
            PresetInfo.Text = presets.Count == 0 ? "배치 편집에서 자주 쓰는 배치를 프리셋으로 저장할 수 있습니다." :
                current == null ? "지금 방송에는 프리셋으로 저장하지 않은 배치가 나갑니다." : "";
        }
        catch (Exception ex)
        {
            QuickPresets.ItemsSource = null;
            PresetInfo.Text = CourseLayoutWindow.EditorError(ex);
        }

        var visibility = QuickPresets.HasItems ? Visibility.Visible : Visibility.Collapsed;
        QuickPresets.Visibility = visibility;
        ApplyQuickPreset.Visibility = visibility;
    }

    private void PresetSelected(object sender, RoutedEventArgs e)
    {
        if (ApplyQuickPreset != null)
            ApplyQuickPreset.IsEnabled = QuickPresets.SelectedItem is string name && name != _appliedPreset;
    }
    private string? _appliedPreset;
    private void ApplyQuickPreset_Click(object sender, RoutedEventArgs e)
    {
        if (QuickPresets.SelectedItem is not string name) return;
        try
        {
            if (!CourseLayoutWindow.ReadPresets().TryGetValue(name, out var preset))
            { RefreshQuickPresets(); return; }
            if (_courseLayoutWindow?.MayClose() == false) return;
            preset.ApplyTo(_courseTracking);
            EditorHost.Content = null;
            _courseLayoutWindow = null;
            RenderCourseState();
            RefreshQuickPresets();
            PresetInfo.Text = $"‘{name}’ 배치를 방송에 적용했습니다.";
        }
        catch (Exception ex) { PresetInfo.Text = CourseLayoutWindow.EditorError(ex); }
    }
    private void History_Click(object sender, RoutedEventArgs e)
    {
        if (_history == null)
        {
            _history = new PlayHistoryWindow(_courseTracking);
            _history.MemoErrorChanged += UpdateSaveAlert;
            HistoryHost.Content = _history;
        }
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
            _courseLayoutWindow = new CourseLayoutWindow(_courseTracking);
            _courseLayoutWindow.BackRequested += () => ShowCourseWindow(true);
            _courseLayoutWindow.Applied += () =>
            {
                EditorHost.Content = null;
                _courseLayoutWindow = null;
                ShowCourseWindow(true);
                CourseActionStatus.Text = "배치를 방송에 적용했습니다.";
            };
            EditorHost.Content = _courseLayoutWindow;
        }
        Navigate(EditorHost, UrlsButton);
    }
    private static CourseConnectionSettings ReadSavedOptions(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var settings = root.Deserialize<CourseConnectionSettings>() ?? throw new JsonException();
        if (!root.TryGetProperty(nameof(CourseConnectionSettings.UseWizul), out _))
            settings.UseWizul = true;
        return settings;
    }

    private void InitializeCourseTracking(bool isolated)
    {
        _courseTracking = new CourseTrackingService(Path.Combine(App.DataDirectory, "course-tracker.json"));
        var settings = new CourseConnectionSettings();
        if (File.Exists(CourseOptionsPath))
        {
            try { settings = ReadSavedOptions(File.ReadAllText(CourseOptionsPath)); }
            catch (JsonException) { CourseActionStatus.Text = "OBS 설정 파일을 읽지 못했습니다. 입력값을 확인하세요."; }
        }
        else
        {
            settings.UseWizul = true;
        }
        CourseObsAddress.Text = settings.Address;
        CourseSourceInput.Text = settings.SourceName;
        CourseTesseractInput.Text = settings.TesseractPath;
        CourseLanguagesInput.Text = settings.Languages;
        CourseImageInput.Text = settings.ImagePath;
        DetectShortFadesInput.IsChecked = settings.DetectShortFades;
        UseWizulInput.IsChecked = settings.UseWizul;
        CourseCaptureIntervalInput.Text = (settings.CaptureIntervalMs / 1000.0).ToString();
        InitializeCourseAnimationSettings();
        RefreshQuickPresets();
        WatchOptions();
        _courseUiTimer.Tick += (_, _) => RenderCourseState();
        _courseUiTimer.Start();
        Closing += async (_, args) =>
        {
            if (_courseCloseReady) return;
            args.Cancel = true;
            if (!IsEnabled) return;
            if (!TrySaveEdits() && (isolated || !ConfirmDiscardEdits())) return;
            if (!isolated && _courseLayoutWindow?.MayClose() == false) return;
            IsEnabled = false;
            _courseUiTimer.Stop();
            try
            {
                await _courseTracking.StopAsync();
            }
            catch (Exception ex)
            {
                IsEnabled = true;
                Game_Click(this, new RoutedEventArgs());
                CourseActionStatus.Text = "기록을 저장하지 못했습니다. " + SaveFailureHint(ex, "기록 파일");
                _courseUiTimer.Start();
                return;
            }
            _courseObs.Dispose();
            _courseCloseReady = true;
            // StopAsync can complete synchronously; return from Closing before closing again.
            await Dispatcher.InvokeAsync(Close);
        };
    }

    private bool ConfirmDiscardEdits()
    {
        var message = SaveAlertText.Text + "\n\n저장하지 못한 변경 사항을 버리고 닫을까요?";
        return MessageBox.Show(this, message, "저장 실패", MessageBoxButton.YesNo,
            MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
    }

    private void ShowCourseWindow(bool urls)
    {
        CourseSettingsPanel.Visibility = urls ? Visibility.Collapsed : Visibility.Visible;
        CourseUrlsPanel.Visibility = urls ? Visibility.Visible : Visibility.Collapsed;
        SettingsTitle.Text = urls ? "오버레이" : "설정";
        OpenEditorButton.Visibility = CourseUrlsPanel.Visibility;
        OpenEditorButton.Content = _courseLayoutWindow == null ? "배치 편집" : "배치 편집 계속";
        if (urls) RenderCourseState();
        Navigate(SettingsHost, urls ? UrlsButton : SettingsButton);
        SettingsScroll.ScrollToTop();
    }
    private void CourseSettings_Click(object sender, RoutedEventArgs e) => ShowCourseWindow(false);
    private void CourseUrls_Click(object sender, RoutedEventArgs e) => ShowCourseWindow(true);
    private CourseConnectionSettings? _storedOptions;
    private string? _optionsError;
    private Control? _invalidOption;

    private sealed class InvalidOptionException(Control input, string message) : ArgumentException(message)
    {
        public Control Input { get; } = input;
    }

    // Enter and focus loss save the same fields. Manual corrections have their own apply buttons.
    private void WatchOptions()
    {
        try { _storedOptions = CourseOptions(); }
        catch (ArgumentException) { }
        CourseSettingsPanel.AddHandler(LostKeyboardFocusEvent,
            new KeyboardFocusChangedEventHandler((_, _) => ReportOptions()));
        foreach (var input in new Control[] { CourseObsAddress, CourseSourceInput, CourseCaptureIntervalInput,
                     CourseTesseractInput, CourseLanguagesInput, CourseImageInput })
            input.PreviewKeyDown += OptionKeyDown;
        DetectShortFadesInput.Click += (_, _) => ReportOptions();
        UseWizulInput.Click += (_, _) => ReportOptions();
        CourseSourceInput.DropDownClosed += (_, _) => ReportOptions();
        CourseCaptureIntervalInput.DropDownClosed += (_, _) => ReportOptions();
    }

    private void OptionKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || sender is ComboBox { IsDropDownOpen: true }) return;
        e.Handled = true;
        ReportOptions();
    }

    private void ReportOptions()
    {
        var before = _storedOptions;
        if (TrySaveOptions() && before != _storedOptions)
            CourseActionStatus.Text = CaptureLabel.Text == "캡처 중지"
                ? "설정을 저장했습니다. 다음 캡처부터 적용됩니다." : "설정을 저장했습니다.";
    }

    private bool TrySaveOptions()
    {
        try
        {
            var options = CourseOptions();
            if (options != _storedOptions) SaveCourseOptions(options);
            else SetOptionsError(null);
            return true;
        }
        catch (Exception ex)
        {
            CourseActionStatus.Text = "";
            var invalid = ex as InvalidOptionException;
            var hint = invalid?.Message ?? SaveFailureHint(ex, "설정 파일");
            SetOptionsError("설정을 저장하지 못했습니다. " + hint, invalid?.Input);
            return false;
        }
    }

    internal static string SaveFailureHint(Exception error, string file)
    {
        // Use the Windows error code, not the system language or a path in the exception message.
        return error switch
        {
            IOException when (error.HResult & 0xffff) is 32 or 33 =>
                $"{file}을 사용 중입니다. 잠시 후 다시 저장해 주세요.",
            // Replacing an open destination with File.Move can also return access denied.
            UnauthorizedAccessException => $"{file}을 사용 중이거나 수정 권한이 없습니다.",
            IOException when (error.HResult & 0xffff) is 39 or 112 =>
                "저장 공간이 부족합니다. 공간을 확보한 뒤 다시 저장해 주세요.",
            DirectoryNotFoundException => "저장 폴더가 있는지 확인해 주세요.",
            _ => $"잠시 후 다시 저장해 주세요. (오류 코드 0x{error.HResult:X8})"
        };
    }

    private void SetOptionsError(string? error, Control? invalidOption = null)
    {
        if (_optionsError == error && _invalidOption == invalidOption) return;
        _optionsError = error;
        _invalidOption = invalidOption;
        UpdateSaveAlert();
    }

    private void UpdateSaveAlert()
    {
        // Keep failed saves visible across tabs, independent of transient action messages.
        var errors = new[] { _optionsError, _history?.MemoError };
        SaveAlertText.Text = string.Join(Environment.NewLine, errors.Where(error => error != null));
        FixSetting.Visibility = _invalidOption == null ? Visibility.Collapsed : Visibility.Visible;
        FixSetting.Content = CourseSettingsPanel.IsVisible ? "입력칸으로 이동" : "설정 열기";
        RetrySave.Visibility = _invalidOption == null || _history?.MemoError != null
            ? Visibility.Visible : Visibility.Collapsed;
        RetrySave.Content = _invalidOption == null ? "다시 저장" : "메모 다시 저장";
        SaveAlert.Visibility = SaveAlertText.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void FixSetting_Click(object sender, RoutedEventArgs e)
    {
        if (!CourseSettingsPanel.IsVisible) ShowCourseWindow(false);
        if (_invalidOption is not { } input) return;
        SettingsScroll.UpdateLayout();
        input.BringIntoView();
        var editor = input is ComboBox combo
            ? combo.Template.FindName("PART_EditableTextBox", combo) as TextBox
            : input as TextBox;
        if (editor == null) input.Focus();
        else
        {
            editor.Focus();
            editor.SelectAll();
        }
    }

    private bool TrySaveEdits()
    {
        var optionsSaved = TrySaveOptions();
        var memoSaved = _history?.KeepMemo() ?? true;
        return optionsSaved && memoSaved;
    }

    private void RetrySave_Click(object sender, RoutedEventArgs e)
    {
        if (_invalidOption != null) _history?.KeepMemo();
        else TrySaveEdits();
    }

    private void CopyText_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string text } || string.IsNullOrWhiteSpace(text)) return;
        CourseActionStatus.Text = CopyText(text, sender == CopyCodeButton ? "맵 코드를 복사했습니다." : "오버레이 주소를 복사했습니다.");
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

    private void ReviewMap_Click(object sender, RoutedEventArgs e)
    {
        ShowCourseWindow(false);
        SettingsScroll.UpdateLayout();
        CorrectionPanel.BringIntoView();
        CourseClearsInput.Focus();
        CourseClearsInput.SelectAll();
    }

    private void ClearsInput_Changed(object sender, TextChangedEventArgs e)
    {
        if (SetClearsButton != null)
            SetClearsButton.IsEnabled = int.TryParse(CourseClearsInput.Text, out int value) && value is >= 0 and <= 999999;
    }

    private void InitializeCourseAnimationSettings()
    {
        var state = JsonSerializer.SerializeToElement(_courseTracking.Snapshot());
        var directions = state.GetProperty("OverlayDirections");
        foreach (var metric in OverlayMetrics.Kinds.Where(item => item.Animated))
        {
            var key = metric.Key;
            var label = metric.Name;
            var row = new StackPanel
            { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            row.Children.Add(new TextBlock
            { Text = label, Width = 116, VerticalAlignment = VerticalAlignment.Center });
            var input = new ComboBox { Width = 200 };
            System.Windows.Automation.AutomationProperties.SetName(input, label + " 효과");
            var saved = directions.TryGetProperty(key, out var value) ? value.GetString() : "left";
            foreach (var (direction, caption) in new[] { ("left", "왼쪽"),
                ("right", "오른쪽"),
                ("up", "위쪽"),
                ("down", "아래쪽"),
                ("fade", "서서히 나타나고 사라지기"), ("none", "효과 없음") })
            {
                var item = new ComboBoxItem { Tag = direction, Content = caption };
                input.Items.Add(item); if (direction == saved) input.SelectedItem = item;
            }
            if (input.SelectedIndex < 0) input.SelectedIndex = 0;
            input.SelectionChanged += (_, _) =>
            {
                var direction = ((ComboBoxItem)input.SelectedItem).Tag.ToString()!;
                try
                {
                    _courseTracking.SetOverlayDirection(key, direction);
                    CourseActionStatus.Text = label + " 효과를 저장했습니다.";
                }
                catch (Exception ex)
                {
                    CourseActionStatus.Text = "효과를 저장하지 못했습니다. " + ex.Message;
                }
            };
            row.Children.Add(input);
            var play = new Button { Content = "미리보기", Margin = new Thickness(8, 0, 8, 0), MinHeight = 34 };
            System.Windows.Automation.AutomationProperties.SetName(play, label + " 효과 미리보기");
            var sample = new TextBlock
            {
                Text = key switch
                {
                    "course-time" => "00:12:34",
                    "course-code" => "ABC-123-XYZ",
                    "course-deaths" => "3회",
                    "course-title" => "구름 위의 산책",
                    _ => "하늘별"
                },
                FontWeight = FontWeights.SemiBold, Opacity = .6,
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
            };
            play.Click += (_, _) => PreviewEffect(sample, (string)((ComboBoxItem)input.SelectedItem).Tag);
            row.Children.Add(play);
            var preview = new Border
            {
                Width = 132, CornerRadius = new CornerRadius(4), ClipToBounds = true, Child = sample
            };
            preview.SetResourceReference(BackgroundProperty, "RailBrush");
            row.Children.Add(preview);
            CourseAnimationRows.Children.Add(row);
        }
    }

    // Local illustration only. No overlay or tracking state changes when previewing.
    private static Storyboard PreviewEffect(TextBlock sample, string direction)
    {
        var effect = new Storyboard { FillBehavior = FillBehavior.Stop };
        var slide = new TranslateTransform();
        sample.RenderTransform = slide;
        var offset = direction is "left" or "up" ? -72 : 72;
        if (direction is "left" or "right")
            Add(new PropertyPath("(0).(1)", RenderTransformProperty, TranslateTransform.XProperty), Transition(offset, 0));
        if (direction is "up" or "down")
            Add(new PropertyPath("(0).(1)", RenderTransformProperty, TranslateTransform.YProperty), Transition(offset, 0));
        Add(new PropertyPath(OpacityProperty), direction == "none"
            ? new DoubleAnimation(1, 1, TimeSpan.FromSeconds(1.6))
            : Transition(0, 1));
        effect.Begin(sample, isControllable: true);
        return effect;

        void Add(PropertyPath path, DoubleAnimationBase animation)
        {
            Storyboard.SetTargetProperty(animation, path);
            effect.Children.Add(animation);
        }

        static DoubleAnimationUsingKeyFrames Transition(double hidden, double shown)
        {
            var move = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            move.KeyFrames.Add(new DiscreteDoubleKeyFrame(hidden, TimeSpan.Zero));
            move.KeyFrames.Add(new SplineDoubleKeyFrame(shown, TimeSpan.FromSeconds(.45), new KeySpline(.22, .68, .25, 1)));
            move.KeyFrames.Add(new DiscreteDoubleKeyFrame(shown, TimeSpan.FromSeconds(1.15)));
            move.KeyFrames.Add(new SplineDoubleKeyFrame(hidden, TimeSpan.FromSeconds(1.6), new KeySpline(.22, .68, .25, 1)));
            return move;
        }
    }

    private CourseConnectionSettings CourseOptions() => new()
    {
        Address = CourseObsAddress.Text.Trim(),
        SourceName = CourseSourceInput.Text.Trim(),
        TesseractPath = CourseTesseractInput.Text.Trim(),
        Languages = CourseLanguagesInput.Text.Trim(),
        ImagePath = CourseImageInput.Text.Trim(),
        CaptureIntervalMs = ReadCaptureInterval(),
        DetectShortFades = DetectShortFadesInput.IsChecked == true,
        UseWizul = UseWizulInput.IsChecked == true
    };
    private void SaveCourseOptions(CourseConnectionSettings settings)
    {
        if (settings.Address.Length > 0 && ObsWebSocketClient.ValidateAddress(settings.Address, out var error) == null)
            throw new InvalidOptionException(CourseObsAddress, error);
        Directory.CreateDirectory(Path.GetDirectoryName(CourseOptionsPath)!);
        File.WriteAllText(CourseOptionsPath + ".tmp", JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(CourseOptionsPath + ".tmp", CourseOptionsPath, true);
        _storedOptions = settings;
        SetOptionsError(null);
    }
    private async void CourseConnect_Click(object sender, RoutedEventArgs e)
    {
        var connected = false;
        try
        {
            _loadingSources = true;
            LoadSourcesButton.IsEnabled = false;
            CourseCaptureButton.IsEnabled = false;
            CourseActionStatus.Text = "OBS에서 소스 목록을 불러오는 중입니다…";
            await ConnectObsAsync(CourseObsAddress.Text.Trim());
            connected = true;
            var result = await _courseObs.RequestAsync("GetInputList");
            var selected = CourseSourceInput.Text;
            CourseSourceInput.ItemsSource = result.GetProperty("inputs").EnumerateArray()
                .Where(x => x.GetProperty("inputKind").GetString() != "browser_source")
                .OrderByDescending(x => x.GetProperty("inputKind").GetString() == "dshow_input")
                .Select(x => x.GetProperty("inputName").GetString()).ToList();
            CourseSourceInput.Text = selected;
            CourseActionStatus.Text = CourseSourceInput.HasItems
                ? "소스를 불러왔습니다. 캡처보드 소스를 선택하세요."
                : "불러올 소스가 없습니다. OBS에 비디오 캡처 장치를 추가하세요.";
        }
        catch (Exception ex)
        {
            CourseActionStatus.Text = connected
                ? "OBS에서 소스 목록을 불러오지 못했습니다. 연결 상태를 확인하고 다시 시도해 주세요."
                : ex.Message;
        }
        finally
        {
            _loadingSources = false;
            RenderCourseState();
        }
    }
    private int ReadCaptureInterval()
    {
        if (!double.TryParse(CourseCaptureIntervalInput.Text, out var seconds) || !double.IsFinite(seconds) || seconds < .1 || seconds > 10)
            throw new InvalidOptionException(CourseCaptureIntervalInput, "캡처 간격은 0.1~10초로 입력하세요.");
        return (int)Math.Round(seconds * 1000);
    }
    private bool _loadingSources;
    private bool _captureChanging;
    private bool _stoppingCapture;
    private readonly System.Collections.ObjectModel.ObservableCollection<RecentPlay> _recentPlays = [];
    private sealed record EndlessChange(string At, string Lives, string Clears, string Source);
    private sealed record RecentPlay(string Id, string Title, string Code, int Attempt, string DurationText, int Deaths, string Result);

    private void UpdateSidebarAction()
    {
        var label = CaptureLabel.Text;
        bool expanded = Navigation.Width > 64;
        SidebarStopIcon.Visibility = expanded ? CaptureStopIcon.Visibility : Visibility.Collapsed;
        SidebarAction.Text = expanded ? label : label switch
        {
            "캡처 시작" => "시작",
            "캡처 중지" => "중지",
            _ => "잠시만"
        };
    }

    private void RenderCapture(bool tracking, bool obsConnected)
    {
        var label = _captureChanging ? (_stoppingCapture ? "중지하는 중" : "시작하는 중") : tracking ? "캡처 중지" : "캡처 시작";
        CaptureLabel.Text = label;
        bool canStop = tracking && !_captureChanging;
        CaptureStopIcon.Visibility = canStop ? Visibility.Visible : Visibility.Collapsed;
        CaptureIcon.Visibility = canStop ? Visibility.Collapsed : Visibility.Visible;
        CaptureIcon.Text = _captureChanging ? "\uE823" : "\uE768";
        UpdateSidebarAction();
        System.Windows.Automation.AutomationProperties.SetName(CourseCaptureButton, label);
        CaptureStatus.Text = _captureChanging ? label + "…" : tracking ? "● 캡처 중" : "○ 캡처 대기";
        CaptureStatus.SetResourceReference(TextBlock.ForegroundProperty, tracking ? "SuccessBrush" : "LabelBrush");
        SidebarSource.Text = tracking && _imageCapture ? "이미지 테스트" :
            obsConnected ? "OBS 연결됨" : "OBS 연결 대기";
        CompactCapture.Text = _captureChanging ? "처리 중" : tracking ? "●\n캡처 중" : "○\n대기";
        SidebarCaptureButton.SetResourceReference(ForegroundProperty, tracking ? "DangerBrush" : "AccentBrush");
        SidebarCaptureButton.ToolTip = $"{label}, {SidebarSource.Text}";
        CourseCaptureButton.IsEnabled = !_captureChanging && !_loadingSources;
        LoadSourcesButton.IsEnabled = !tracking && CourseCaptureButton.IsEnabled;
        LoadSourcesButton.ToolTip = tracking ? "캡처를 중지한 뒤 소스 목록을 불러오세요." : null;
        // Starting is the one thing to do before a broadcast. Stopping stays quiet while playing.
        CourseCaptureButton.SetResourceReference(BackgroundProperty, tracking ? "ControlBrush" : "AccentBrush");
        CourseCaptureButton.SetResourceReference(ForegroundProperty, tracking ? "DangerBrush" : "OnAccentBrush");
    }

    private async void CourseCapture_Click(object sender, RoutedEventArgs e)
    {
        if (_captureChanging || _loadingSources) return;
        _stoppingCapture = JsonSerializer.SerializeToElement(_courseTracking.Snapshot()).GetProperty("Tracking").GetBoolean();
        _captureChanging = true;
        RenderCapture(_stoppingCapture, _courseObs.Connected);
        try
        {
            if (_stoppingCapture)
            {
                await _courseTracking.StopAsync();
                CourseActionStatus.Text = "캡처를 중지하고 기록을 저장했습니다.";
                return;
            }

            var options = CourseOptions();
            if (CourseVision.HasTextReader(options) && string.IsNullOrWhiteSpace(options.Languages))
                throw new InvalidOperationException("설정에서 맵 정보를 읽을 언어를 입력하세요.");

            if (string.IsNullOrWhiteSpace(options.ImagePath))
            {
                if (string.IsNullOrWhiteSpace(options.SourceName))
                {
                    ShowCourseWindow(false);
                    CourseActionStatus.Text = CourseSourceInput.HasItems
                        ? "게임 화면 소스를 선택하세요."
                        : "소스 불러오기를 누른 뒤 게임 화면 소스를 선택하세요.";
                    if (CourseSourceInput.HasItems) CourseSourceInput.Focus();
                    else CourseObsAddress.Focus();
                    return;
                }
                CourseActionStatus.Text = "OBS에 연결하는 중입니다…";
                await ConnectObsAsync(options.Address);
            }
            SaveCourseOptions(options);
            _imageCapture = !string.IsNullOrWhiteSpace(options.ImagePath);
            await _courseTracking.StartAsync(_courseObs, options);
            CourseActionStatus.Text = options.UseWizul || CourseVision.HasTextReader(options)
                ? ""
                : "맵 코드와 숫자만 읽습니다. 제목과 제작자도 표시하려면 설정에서 Wizul 조회나 글자 인식을 켜세요.";
        }
        catch (Exception ex)
        {
            if (!GamePanel.IsVisible && !SettingsHost.IsVisible) ShowCourseWindow(false);
            CourseActionStatus.Text = ex.Message;
        }
        finally
        {
            _captureChanging = false;
            RenderCourseState();
        }
    }

    private void CourseSetClears_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!int.TryParse(CourseClearsInput.Text, out var value) || value is < 0 or > 999999)
                throw new InvalidOperationException("클리어 수는 0에서 999999 사이로 입력하세요.");
            _courseTracking.SetEndlessClears(value);
            CourseClearsInput.Clear();
            CourseActionStatus.Text = $"{value}클로 정정했습니다. 다음 지도에서 다시 확인합니다.";
            RenderCourseState();
        }
        catch (Exception ex) { CourseActionStatus.Text = ex.Message; }
    }

    private void ReviewDecision_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            bool accept = sender == ApplyMapButton || sender == QuickApply;
            if (sender is not Button { Tag: int candidate } || !_courseTracking.ResolveMap(candidate, accept))
            {
                CourseActionStatus.Text = "지도 숫자가 바뀌었습니다. 새 값을 확인해 주세요.";
            }
            else if (accept)
            {
                CourseClearsInput.Clear();
                CourseActionStatus.Text = $"{candidate}클로 정정했습니다.";
            }
            else
            {
                CourseActionStatus.Text = "방송에 표시된 클리어 수를 유지합니다.";
            }
            RenderCourseState();
        }
        catch (Exception ex)
        {
            CourseActionStatus.Text = ex.Message;
        }
    }

    private void CourseSelectImage_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "이미지|*.png;*.jpg;*.jpeg;*.bmp"
        };
        if (dialog.ShowDialog() != true) return;
        CourseImageInput.Text = dialog.FileName;
        ReportOptions();
    }

    private void CourseClearImage_Click(object sender, RoutedEventArgs e)
    {
        CourseImageInput.Clear();
        ReportOptions();
    }

    private void CourseCorrect_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var json = JsonSerializer.SerializeToElement(_courseTracking.Snapshot());
            var course = json.GetProperty("Course");
            if (course.ValueKind == JsonValueKind.Null)
                throw new InvalidOperationException("수정할 맵 기록이 없습니다.");

            var code = course.GetProperty("Code").GetString()!;
            var title = CourseCorrectTitle.Text.Trim();
            var creator = CourseCorrectCreator.Text.Trim();
            _courseTracking.CorrectCurrent(new CourseInfo(code, title, creator, "", null));
            CourseCorrectTitle.Clear();
            CourseCorrectCreator.Clear();
            CourseActionStatus.Text = "맵 정보를 저장했습니다.";
            RenderCourseState();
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
        RenderDashboard(JsonSerializer.SerializeToElement(_courseTracking.Snapshot()), _courseObs.Connected);
        if (GraphHost.IsVisible) _graph?.UpdateIfChanged();
    }
    // Long play times shrink the big numbers to fit. Their captions stay readable.
    private void KeepCaptionSize(object sender, SizeChangedEventArgs e)
    {
        if (MainStats.ActualWidth == 0 || MainStatsBox.ActualWidth == 0) return;
        var scale = Math.Min(1, MainStatsBox.ActualWidth / MainStats.ActualWidth);
        TimeCaption.FontSize = DeathsCaption.FontSize = FontSize / scale;
    }

    private void RenderDashboard(JsonElement data, bool obsConnected)
    {
        var tracking = data.GetProperty("Tracking").GetBoolean();
        RenderCapture(tracking, obsConnected);
        var endless = data.GetProperty("IsEndless").GetBoolean();
        var lives = data.GetProperty("EndlessLives");
        var livesText = lives.ValueKind == JsonValueKind.Null ? "미확인" : lives.GetInt32().ToString();
        var clearsText = data.GetProperty("EndlessClearsKnown").GetBoolean() ? data.GetProperty("EndlessClears").GetInt32().ToString() : "미확인";
        var pending = data.GetProperty("ClearOcrPending").GetBoolean();
        var phase = endless ? "어마챌 진행 중" : "어마챌 대기 중";
        var source = data.GetProperty("EndlessClearsSource").GetString();
        var confirmed = clearsText == "미확인" ? "클리어 미확인" : $"{clearsText}클 ({source})";
        CourseClearsStatus.Text = $"{phase}, 목숨 {livesText}, {confirmed}";
        if (endless && pending)
            CourseClearsStatus.Text += ". 다음 지도를 기다리는 중입니다.";
        OverlayFontLabel.Text = data.GetProperty("OverlayFont").GetString();
        OverlayResolution.Text = $"{data.GetProperty("OverlayWidth")} × {data.GetProperty("OverlayHeight")} px";
        var course = data.GetProperty("Course");
        var active = course.ValueKind == JsonValueKind.Object && data.GetProperty("IsCourseActive").GetBoolean();
        var readingNames = active && course.TryGetProperty("NamesPending", out var reading) && reading.GetBoolean();
        CourseLiveTitle.Text = active ? course.GetProperty("Title").GetString() : "맵 시작 대기";
        if (string.IsNullOrWhiteSpace(CourseLiveTitle.Text))
            CourseLiveTitle.Text = readingNames ? "제목 확인 중…" : "제목 미확인";
        CourseLiveTitle.ToolTip = CourseLiveTitle.Text;
        CourseMode.Text = endless ? "어마챌" : active ? course.GetProperty("Mode").GetString() : "";
        CourseMode.Visibility = string.IsNullOrEmpty(CourseMode.Text) ? Visibility.Collapsed : Visibility.Visible;
        CourseLives.Text = livesText;
        CourseClears.Text = clearsText == "미확인" ? clearsText : clearsText + "클";
        LivesStat.Visibility = ClearsStat.Visibility = endless ? Visibility.Visible : Visibility.Collapsed;
        RenderMapReview(_courseTracking.MapReview());

        var code = active ? course.GetProperty("Code").GetString() : null;
        CourseCode.Text = !active ? "" : string.IsNullOrWhiteSpace(code) ? "맵 코드 미확인" : code;
        CopyCodeButton.Visibility = string.IsNullOrWhiteSpace(code) ? Visibility.Collapsed : Visibility.Visible;
        var creator = active ? course.GetProperty("Creator").GetString() : null;
        if (string.IsNullOrWhiteSpace(creator)) creator = readingNames ? "확인 중…" : "미확인";
        CourseCreator.Text = active ? "제작자 " + creator : "맵 시작 화면이 나오면 코드와 기록이 표시됩니다.";
        CourseCreator.Margin = new Thickness(active || endless ? 16 : 0, 0, 0, 0);
        CourseCreator.ToolTip = active ? creator : null;
        CourseTime.Text = active ? CourseRun.FormatPlayTime(course.GetProperty("ElapsedSeconds").GetDouble()) : "00:00:00";
        CourseAttempt.Text = active ? course.GetProperty("Attempt").GetInt32().ToString() : "";
        CourseDeaths.Text = active ? course.GetProperty("Deaths").GetInt32().ToString() : "0";
        // The last numbers stay after capture stops mid-map. A pause in the game keeps capturing.
        var stopped = active && !tracking;
        StoppedText.Text = stopped ? "캡처 중지됨" : "";
        StoppedNotice.Visibility = stopped ? Visibility.Visible : Visibility.Hidden;
        CourseTime.Opacity = DeathsValue.Opacity = !active ? .4 : stopped ? .6 : 1;
        if (stopped && !_captureChanging)
        {
            CaptureStatus.Text = "■ 캡처 중지됨";
            CaptureStatus.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
            CompactCapture.Text = "■\n중지됨";
        }
        AttemptStat.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        var detected = DescribeSignal(data.GetProperty("Detected").GetString());
        var interval = data.GetProperty("IntervalMs").GetInt32() / 1000.0;
        var signal = detected is "" or "플레이 중" ? "" : "\n" + detected;
        CourseLiveHealth.Text = tracking
            ? $"{data.GetProperty("Source").GetString()}, {interval:0.###}초 간격{signal}\n{data.GetProperty("Error").GetString()}".TrimEnd()
            : CourseImageInput.Text.Trim().Length > 0 ? "이미지 테스트 모드입니다. 방송 전에 설정에서 OBS 소스로 전환하세요."
            : CourseSourceInput.Text.Trim().Length > 0 ? $"소스: {CourseSourceInput.Text}"
            : "설정에서 OBS 게임 화면 소스를 선택하세요.";
        var livesNotice = data.GetProperty("ClearOcrError").GetString();
        if (tracking && endless && !string.IsNullOrEmpty(livesNotice))
            CourseLiveHealth.Text += "\n" + livesNotice;
        if (tracking && !string.IsNullOrEmpty(_courseTracking.TextNotice))
            CourseLiveHealth.Text += "\n" + _courseTracking.TextNotice;

        var captureError = data.GetProperty("Error").GetString();
        if (!tracking && !_captureChanging && !string.IsNullOrWhiteSpace(captureError))
        {
            CaptureStatus.Text = "⚠ 캡처 오류";
            CaptureStatus.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
            CompactCapture.Text = "오류";
            SidebarCaptureButton.ToolTip = captureError + "\n캡처 다시 시작";
            CourseLiveHealth.Text = captureError;
        }
        var tableHeight = CourseHistoryList.ActualHeight - CourseHistoryList.ColumnHeaderHeight;
        int visibleRows = Math.Max(0, (int)(tableHeight / CourseHistoryList.RowHeight));
        string? currentId = active ? course.GetProperty("Id").GetString() : null;
        var recent = data.GetProperty("RecentRuns").EnumerateArray()
            // The scoreboard already shows the current map.
            .Where(row => row.GetProperty("Id").GetString() != currentId).Take(visibleRows).Select(row =>
        {
            var id = row.GetProperty("Id").GetString()!;
            var title = row.GetProperty("Title").GetString();
            var status = row.GetProperty("EndReason").GetString();
            if (row.GetProperty("ClearedAt").ValueKind != JsonValueKind.Null)
                status = "클리어";
            else
                status = CourseRun.ResultLabel(status);

            if (string.IsNullOrWhiteSpace(title))
                title = row.TryGetProperty("NamesPending", out var busy) && busy.GetBoolean() ? "제목 확인 중…" : "제목 미확인";
            return new RecentPlay(id, title,
                row.GetProperty("Code").GetString()!, row.GetProperty("Attempt").GetInt32(),
                CourseRun.FormatPlayTime(row.GetProperty("ElapsedSeconds").GetDouble()),
                row.GetProperty("Deaths").GetInt32(), status);
        }).ToList();
        CourseHistoryList.ItemsSource ??= _recentPlays;
        for (var i = 0; i < recent.Count; i++)
        {
            if (i == _recentPlays.Count) _recentPlays.Add(recent[i]);
            else if (_recentPlays[i] != recent[i]) _recentPlays[i] = recent[i];
        }
        while (_recentPlays.Count > recent.Count) _recentPlays.RemoveAt(_recentPlays.Count - 1);
        RecentEmpty.Visibility = recent.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var changes = data.GetProperty("EndlessHistory").EnumerateArray().Select(x =>
        {
            var at = x.GetProperty("At").GetDateTimeOffset().ToLocalTime();
            var lives = x.GetProperty("Lives").ToString();
            var clears = x.GetProperty("Clears").ToString();
            var source = x.GetProperty("Source").GetString();
            return new EndlessChange($"{at:MM/dd HH:mm:ss}", lives == "" ? "—" : lives, clears == "" ? "—" : clears, source ?? "");
        }).ToList();
        if (CourseEndlessHistoryList.ItemsSource is not List<EndlessChange> previous || !previous.SequenceEqual(changes))
            CourseEndlessHistoryList.ItemsSource = changes;
    }

    private void RenderMapReview((string Warning, int? Suggestion) review)
    {
        MapNotice.Visibility = MapWarning.Visibility = string.IsNullOrWhiteSpace(review.Warning)
            ? Visibility.Collapsed : Visibility.Visible;
        MapNoticeText.Text = MapWarning.Text = review.Warning;
        ApplyMapButton.Tag = review.Suggestion;
        ApplyMapButton.Visibility = review.Suggestion.HasValue ? Visibility.Visible : Visibility.Collapsed;
        KeepMapButton.Content = CourseClears.Text.EndsWith('클') ? CourseClears.Text + " 유지" : "현재 값 유지";
        ApplyMapButton.Content = $"{review.Suggestion}클로 정정";
    }

    private static string DescribeSignal(string? detected) => detected switch
    {
        "Unknown" => "화면 확인 중",
        "Playing" => "플레이 중",
        "Start" => "맵 시작",
        "HudRestart" or "Restart" => "다시 시작",
        "PlayAgain" => "같은 맵 다시 플레이",
        "Exit" => "맵 나가기",
        "Clear" => "클리어",
        "EndlessMap" => "어마챌 지도",
        "Death" => "사망 표시",
        "MainMenu" => "메인 메뉴",
        "EndlessLobby" => "어마챌 대기 화면",
        "Suspend" => "어마챌 중단",
        "PauseMenu" => "일시 정지",
        "Fade" => "화면 전환 중",
        _ => detected ?? ""
    };
}
