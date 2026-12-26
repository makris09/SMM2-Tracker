using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Input;

namespace Smm2ChallengeTracker.App;

public partial class MainWindow
{
    internal static MainWindow CreateVerificationWindow() => new(true, new TestObsPasswords());

    private sealed class TestObsPasswords : Services.IObsPasswordStore
    {
        private readonly Dictionary<string, string> _values = new();
        public string? Read(string target) => _values.GetValueOrDefault(target);
        public void Save(string target, string password) => _values[target] = password;
        public void Delete(string target) => _values.Remove(target);
    }

    // Runs only with --course-ui-test and an explicit isolated --data-dir.
    internal async Task VerifyCourseWindowsAsync(string reportPath)
    {
        var checks = new Dictionary<string, bool>();
        void Check(string name, bool result)
        { checks[name] = result; if (!result) throw new InvalidOperationException(name); }
        string Expected(string korean, string english) => Ui.English ? english : korean;
        var ko = System.Globalization.CultureInfo.GetCultureInfo("ko-KR");
        var en = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        var comma = System.Globalization.CultureInfo.GetCultureInfo("de-DE");
        Check("captureIntervalUsesRegionalDecimal", TryInterval("0,5", comma, out var local) && local == 0.5);
        Check("captureIntervalAcceptsPreset", TryInterval("0.5", comma, out var presetSeconds) && presetSeconds == 0.5);
        Check("languageFollowsWindows", !Ui.UseEnglish("system", ko) && Ui.UseEnglish("system", en) &&
            Ui.UseEnglish(null, System.Globalization.CultureInfo.GetCultureInfo("ja-JP")));
        Check("languageOverridesWindows", Ui.UseEnglish("en", ko) && !Ui.UseEnglish("ko", en));
        Check("unknownLanguageUsesWindows", !Ui.UseEnglish("invalid", ko));
        Check("displayLanguageLoaded", Ui.English == Ui.UseEnglish(CourseOptions().DisplayLanguage,
            System.Globalization.CultureInfo.CurrentUICulture));
        Check("localizedOverlay", JsonSerializer.SerializeToElement(_courseTracking.OverlaySnapshot())
            .GetProperty("DisplayLanguage").GetString() == (Ui.English ? "en" : "ko"));
        var presetPath = Path.Combine(App.DataDirectory, "overlay-presets.json");
        if (!File.Exists(presetPath))
        {
            var firstEditor = new CourseLayoutWindow(_courseTracking);
            firstEditor.SaveNamedPreset("initial");
            Check("presetBeforeFirstSettingsSave", CourseLayoutWindow.ReadPresets().ContainsKey("initial"));
        }
        _courseTracking.SetOverlayLayout([]);
        static void Click(Button button)
        {
            if (!button.IsEnabled || !button.IsVisible)
                throw new InvalidOperationException($"Button {button.Name} visible={button.IsVisible} enabled={button.IsEnabled}");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        var directory = Path.GetDirectoryName(Path.GetFullPath(reportPath))!;
        Directory.CreateDirectory(directory);
        bool UsesTrackerFont(DependencyObject element)
        {
            // Ignore icon glyphs and system chrome. Include editable text fields.
            if (element is UIElement { IsVisible: false }) return true;
            if (element is TextBlock label && label.Text.Any(char.IsLetterOrDigit) && !label.FontFamily.Equals(FontFamily))
                return false;
            if (element is TextBox box && !box.FontFamily.Equals(FontFamily))
                return false;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
            {
                if (!UsesTrackerFont(VisualTreeHelper.GetChild(element, i))) return false;
            }
            return true;
        }

        // Labels that end in an ellipsis are fine. Anything cut off by its own cell or button is not.
        string ClippedText(DependencyObject element)
        {
            if (element is UIElement { IsVisible: false }) return "";
            if (element is TextBlock label && label.Text.Length > 0)
            {
                // A squeezed label reports the squeezed size, so compare the full text with the visible part.
                var full = new TextBlock { Text = label.Text, FontFamily = label.FontFamily, FontSize = label.FontSize,
                    FontWeight = label.FontWeight, Padding = label.Padding };
                System.Windows.Documents.Typography.SetNumeralAlignment(full, FontNumeralAlignment.Tabular);
                full.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                var visible = Math.Min(label.ActualWidth,
                    System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(label)?.Bounds.Width ?? double.PositiveInfinity);
                if (label.TextTrimming == TextTrimming.None && label.TextWrapping == TextWrapping.NoWrap &&
                    full.DesiredSize.Width > visible + 1) return $" [{label.Text}]";
                for (var parent = VisualTreeHelper.GetParent(label); parent is FrameworkElement box and not ScrollContentPresenter;
                    parent = VisualTreeHelper.GetParent(box))
                {
                    if (System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(box) is not { } clip) continue;
                    var area = label.TransformToAncestor(box).TransformBounds(new Rect(label.RenderSize));
                    if (area.Right > clip.Bounds.Right + 1 || area.Left < clip.Bounds.Left - 1) return $" [{label.Text}]";
                }
            }
            return string.Concat(Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(element))
                .Select(i => ClippedText(VisualTreeHelper.GetChild(element, i))));
        }

        static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject =>
            Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(parent)).Select(i => VisualTreeHelper.GetChild(parent, i))
                .SelectMany(child => (child is T match ? new[] { match } : []).Concat(Descendants<T>(child)));

        void Capture(Window window, string name)
        {
            window.UpdateLayout();
            var content = (FrameworkElement)window.Content;
            var clipped = ClippedText(content);
            Check($"textNotClipped:{name}{clipped}", clipped.Length == 0);
            Check($"pretendard:{name}", UsesTrackerFont(content));
            var bitmap = new RenderTargetBitmap((int)content.ActualWidth, (int)content.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(content);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(directory, name + ".png")); encoder.Save(file);
        }
        RenderCourseState(); UpdateLayout();
        Check("dashboardRegions", Grid.GetColumnSpan(CourseCard) == 3 && Grid.GetRow(RecentPanel) == 2 && CourseHistoryList.Columns.Count == 5);
        Check("settingsAndUrlsHiddenFromTab", !CourseSettingsPanel.IsVisible && !CourseUrlsPanel.IsVisible);
        Check("captureAndHistoryNavigation", HistoryButton.IsVisible && CourseCaptureButton.IsVisible);
        Check("onlyOneCaptureActionOnDashboard", !SidebarCaptureButton.IsVisible && !SidebarDetails.IsVisible);
        History_Click(this, new RoutedEventArgs());
        Check("historyInMainWindow", Window.GetWindow(_history) == this && _history!.Records.Columns.Count == 10);
        var fixturePath = Path.Combine(App.DataDirectory, "history-ui-fixture.json");
        var sample = new Models.CourseTrackingData();
        for (int i = 1; i <= 15; i++)
            sample.Runs.Add(new Models.CourseRun { Code = i == 1 || i == 15 ? "123-456-789" : "987-654-321",
                Title = "맵 " + i, Creator = "제작자", Mode = i == 1 ? "어마챌" : "일반", StartedAt = DateTimeOffset.UtcNow.AddDays(i),
                Attempt = i, ElapsedSeconds = i * 10000, Deaths = i,
                ClearedAt = i % 3 == 0 ? DateTimeOffset.UtcNow.AddDays(i).AddHours(1) : null,
                EndReason = i % 3 == 1 ? "코스 나감" : "" });
        var at = DateTimeOffset.Now;
        sample.EndlessHistory.Add(new(at.AddHours(-1), 15, 0, "OCR", null));
        sample.EndlessHistory.Add(new(at.AddMinutes(-5), 15, 1, "OCR", null));
        sample.EndlessHistory.Add(new(at, 14, 2, "OCR", null));
        File.WriteAllText(fixturePath, JsonSerializer.Serialize(sample));
        var service = new Services.CourseTrackingService(fixturePath);
        var history = new PlayHistoryWindow(service);
        HistoryHost.Content = history; UpdateLayout();
        Check("latestFirstTen", history.Records.Items.Count == 10 && ((PlayHistoryWindow.Row)history.Records.Items[0]).Attempt == 15);
        Check("historySearchAndMemoHint", history.SearchHint.IsVisible &&
            history.MemoTarget.Text.Contains(Expected("기록을 선택", "Select a run")) && !history.Memo.IsEnabled);
        Check("noRowNoCopy", !history.CopyHistoryCode.IsEnabled);
        Check("legacyExitNameInBothTables", Models.CourseRun.ResultLabel("코스 나감") == Expected("나감", "Left") &&
            Models.CourseRun.ResultLabel("맵 나감") == Expected("나감", "Left"));
        history.ClearedOnly.IsChecked = true;
        Check("clearChipFilters", history.Records.Items.Count == 5);
        history.EndlessOnly.IsChecked = true;
        Check("chipsCombine", history.Records.Items.Count == 0 && history.Empty.IsVisible);
        history.ClearedOnly.IsChecked = false;
        history.Query.Text = "123456789";
        Check("chipsCombineWithSearch", history.Records.Items.Count == 1 &&
            ((PlayHistoryWindow.Row)history.Records.Items[0]).Attempt == 1);
        history.Query.Clear();
        history.EndlessOnly.IsChecked = false;
        Check("resultsRemainSortable", history.Records.Columns[2].SortMemberPath == "Result" &&
            history.Records.Columns[2].CanUserSort);
        history.Next_Click(this, new RoutedEventArgs());
        Check("lastPageFive", history.Records.Items.Count == 5 && ((PlayHistoryWindow.Row)history.Records.Items[0]).Attempt == 5);
        history.Records.SelectedIndex = 0;
        Check("memoIdentifiesRun", history.MemoTarget.Text.Contains("맵 5") &&
            history.MemoTarget.Text.Contains(Expected("5회차", "Run 5")) && history.Memo.IsEnabled);
        history.Memo.Text = "저장 테스트";
        history.Records.SelectedIndex = 1;
        bool NoteSaved(string note, int attempt) => new Services.CourseTrackingService(fixturePath)
            .ReadPlayHistory().Single(run => run.Note == note).Attempt == attempt;
        Check("notePersistsOnOneRun", NoteSaved("저장 테스트", 5) && history.Memo.Text == "" &&
            ((PlayHistoryWindow.Row)history.Records.Items[0]).Note == "저장 테스트");
        history.Memo.Text = "검색 전에 쓴 메모";
        history.Query.Text = "저장 테스트";
        Check("searchKeepsUnsavedMemo", NoteSaved("검색 전에 쓴 메모", 4));
        Check("searchFindsNoteAndHidesHint", history.Records.Items.Count == 1 && !history.SearchHint.IsVisible);
        history.Query.Text = Expected("클리어", "Cleared");
        Check("clearResultsAreSearchable", history.Records.Items.Count == 5 &&
            history.Records.Items.OfType<PlayHistoryWindow.Row>().All(row => row.Result == Expected("클리어", "Cleared")));
        history.Query.Text = Expected("어마챌", "Endless");
        Check("legacyModeSearch", history.Records.Items.Count == 1);
        history.Query.Text = "123456789";
        Check("compactCodeSearch", history.Records.Items.Count == 2);
        history.Query.Text = "없는 제작자";
        Check("emptyHistoryResult", history.Empty.IsVisible);
        history.Query.Clear();
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
        Capture(this, "play-history");
        history.Records.SelectedIndex = 0;
        Capture(this, "play-history-selected");
        Check("copyUsesSelectedHistoryCode", history.CopyHistoryCode.IsEnabled &&
            (string)history.CopyHistoryCode.ToolTip == "123-456-789");
        Check("historyRowUsesFullWidth",
            Math.Abs(history.Records.Columns.Sum(c => c.ActualWidth) - history.Records.ActualWidth) <= 1);
        Check("memoShowsSelectedCode", history.MemoCode.Text == "123-456-789" && history.MemoCode.IsVisible);
        var historyWidth = Width;
        var historyHeight = Height;
        Width = MinWidth;
        Height = MinHeight;
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
        Capture(this, "play-history-compact");
        Check("compactHistoryFits", !history.CreatorColumn.Visibility.Equals(Visibility.Visible) &&
            Descendants<ScrollViewer>(history.Records).First().ComputedHorizontalScrollBarVisibility != Visibility.Visible);
        Width = historyWidth;
        Height = historyHeight;
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
        Check("wideHistoryRestoresColumns", history.CreatorColumn.Visibility == Visibility.Visible &&
            history.NoteColumn.Visibility == Visibility.Visible);
        HistoryHost.Content = _history;
        Graph_Click(this, new RoutedEventArgs());
        var graph = new EndlessGraph(service); GraphHost.Content = graph;
        Check("graphMigratesOnlyLifeChanges", service.ReadLifePoints().Count == 2);
        graph.RangeMode.SelectedIndex = 1; graph.Low.Text = "1"; graph.High.Text = "2"; graph.Refresh();
        Check("graphClearRange", graph.SummaryText.Contains(Expected("1건", "Samples 1")));
        graph.High.Text = "1"; graph.Refresh();
        Check("graphCarriesLifeAcrossClearBoundary", graph.SummaryText.Contains(Expected("0건", "Samples 0")) && graph.Empty.Visibility == Visibility.Collapsed);
        graph.RangeMode.SelectedIndex = 0; graph.From.SelectedDate = DateTime.Today.AddDays(1); graph.Until.SelectedDate = DateTime.Today.AddDays(2); graph.Refresh();
        Check("graphPeriodFilter", graph.SummaryText.Contains(Expected("0건", "Samples 0")));
        graph.From.SelectedDate = DateTime.Today.AddDays(-1);
        graph.Refresh();
        Check("graphShowsRangeAndFinalLives", graph.SummaryText.Contains(Expected("최저 14", "Low 14")) &&
            graph.SummaryText.Contains(Expected("최고 15", "High 15")) && graph.SummaryText.Contains(Expected("마지막 14", "Last 14")));
        Capture(this, "endless-graph");
        Check("lifeTrendShowsNetChange", graph.SummaryText.Contains(Expected("변화 -1", "Change -1")));
        var dateField = (TextBox)graph.From.Template.FindName("PART_TextBox", graph.From);
        var calendar = (Button)graph.From.Template.FindName("PART_Button", graph.From);
        Check("dateAndCalendarAreAligned", Math.Abs(dateField.ActualHeight - calendar.ActualHeight) <= 2 &&
            dateField.VerticalContentAlignment == VerticalAlignment.Center);
        Click(calendar);
        Check("datePickerOpens", graph.From.IsDropDownOpen);
        graph.From.IsDropDownOpen = false;
        graph.Until.SelectedDate = DateTime.Today.AddDays(-2);
        graph.Refresh();
        Check("invalidDateRangeExplained", graph.Empty.IsVisible && graph.Empty.Text.Contains(Expected("종료일", "end date")));
        GraphHost.Content = _graph;
        Game_Click(this,new RoutedEventArgs()); UpdateLayout();
        Check("captureToggleStartsInStartState", CaptureLabel.Text == Expected("캡처 시작", "Start capture") && CaptureIcon.Text == "\uE768" && CaptureStatus.Text.Contains(Expected("대기", "Idle")));
        Check("waitingIsNotStopped", !StoppedNotice.IsVisible);
        Capture(this, "tracking-tab");
        Check("noCopyForUnknownCourse", !CopyCodeButton.IsVisible);
        var waitingColumns = CourseHistoryList.Columns.Select(c => c.ActualWidth).ToArray();
        var preview = System.Text.Json.Nodes.JsonNode.Parse(JsonSerializer.Serialize(_courseTracking.Snapshot()))!;
        var previewRun = new Models.CourseRun { Code = "ABC-123-XYZ", Title = "구름 위의 산책", Creator = "하늘별", Mode = "일반", Attempt = 2, Deaths = 3, ElapsedSeconds = 754 };
        preview["Course"] = JsonSerializer.SerializeToNode(previewRun);
        preview["RecentRuns"] = JsonSerializer.SerializeToNode(new[] { previewRun, new Models.CourseRun { Code = "123-456-789", Title = "시계탑의 비밀", Attempt = 1, Deaths = 2, ElapsedSeconds = 472, ClearedAt = DateTimeOffset.Now } });
        preview["Tracking"] = true; preview["IsCourseActive"] = true;
        preview["Source"] = "캡처보드"; preview["Detected"] = "Playing";
        var readingRun = previewRun.Copy();
        readingRun.Title = readingRun.Creator = "";
        readingRun.NamesPending = true;
        preview["Course"] = JsonSerializer.SerializeToNode(readingRun);
        RenderDashboard(JsonSerializer.SerializeToElement(preview), obsConnected: true);
        Check("dashboardWaitingForNames", CourseLiveTitle.Text == Expected("제목 확인 중…", "Checking title…") &&
            CourseCreator.Text == Expected("제작자 확인 중…", "Checking maker…") && CourseCode.Text == previewRun.Code);
        readingRun.NamesPending = false;
        preview["Course"] = JsonSerializer.SerializeToNode(readingRun);
        RenderDashboard(JsonSerializer.SerializeToElement(preview), obsConnected: true);
        Check("dashboardNamesUnavailable", CourseLiveTitle.Text == Expected("제목 미확인", "Title unavailable") && CourseCreator.Text == Expected("제작자 미확인", "Maker unavailable"));
        preview["Course"] = JsonSerializer.SerializeToNode(previewRun);
        RenderDashboard(JsonSerializer.SerializeToElement(preview), obsConnected: true);
        Check("activeDashboardFields", CourseLiveTitle.Text == previewRun.Title && CourseCode.Text == previewRun.Code &&
            CourseCreator.Text.Contains(previewRun.Creator) && CourseTime.Text == "00:12:34" && CourseAttempt.Text == "2" && CourseDeaths.Text == "3" &&
            CourseHistoryList.Items.Count == 1 && CaptureLabel.Text == Expected("캡처 중지", "Stop capture"));
        Capture(this, "tracking-dashboard-active");
        Check("capturingIsNotStopped", !StoppedNotice.IsVisible);
        preview["IsRunning"] = false; preview["Detected"] = "PauseMenu";
        RenderDashboard(JsonSerializer.SerializeToElement(preview), obsConnected: true);
        UpdateLayout();
        Check("gamePauseIsNotStopped", !StoppedNotice.IsVisible && CourseLiveHealth.Text.Contains(Expected("일시 정지", "Paused")));
        preview["Tracking"] = false;
        RenderDashboard(JsonSerializer.SerializeToElement(preview), obsConnected: true);
        UpdateLayout();
        Check("stoppedScoreboardSaysSo", StoppedNotice.IsVisible && StoppedText.Text == Expected("캡처 중지됨", "Capture stopped") && CaptureStatus.Text.Contains(Expected("중지됨", "stopped")) &&
            CourseTime.Text == "00:12:34" && CourseDeaths.Text == "3");
        Capture(this, "dashboard-stopped");
        preview["Tracking"] = true; preview["IsRunning"] = true; preview["Detected"] = "Playing";
        RenderDashboard(JsonSerializer.SerializeToElement(preview), obsConnected: true);
        UpdateLayout();
        Check("resumeClearsStopped", !StoppedNotice.IsVisible && StoppedText.Text == "");
        Check("dashboardStopIconFilled", CaptureStopIcon.IsVisible && !CaptureIcon.IsVisible &&
            CaptureStopIcon.Fill == CourseCaptureButton.Foreground);
        Check("cannotReloadSourcesDuringCapture", !LoadSourcesButton.IsEnabled);
        Check("recentColumnsStable", waitingColumns.SequenceEqual(CourseHistoryList.Columns.Select(c => c.ActualWidth)));
        Check("copyUsesShownCode", CopyCodeButton.IsVisible && (string)CopyCodeButton.Tag == previewRun.Code);

        preview["IsEndless"] = true;
        preview["EndlessClearsKnown"] = true;
        preview["EndlessClears"] = 508;
        preview["EndlessClearsSource"] = "어마챌 지도 확인";
        preview["EndlessLives"] = 13;
        preview["Detected"] = "Playing";
        RenderDashboard(JsonSerializer.SerializeToElement(preview), obsConnected: true);
        Check("localizedSignalAndMap", DescribeSignal("Playing") == Expected("플레이 중", "Playing") &&
            CourseLiveHealth.Text.Contains(Expected("초 간격", "every ")) && !CourseLiveHealth.Text.Contains("Playing") &&
            CourseMode.Text == Expected("어마챌", "Endless") && CourseLives.Text == "13" && LivesStat.IsVisible && CourseClears.Text == Expected("508클", "508"));
        var simulated = new Services.CourseTracker();
        var seen = DateTimeOffset.UtcNow;
        simulated.ObserveMap(new(seen, 508, Both: true), seen);
        simulated.ObserveMap(new(seen.AddSeconds(4), 512, Both: true), seen.AddSeconds(5));
        var review = (simulated.MapWarning, simulated.SuggestedClears);
        RenderMapReview(review);
        Capture(this, "tracking-map-warning");
        Check("mapNoticeVisible", MapNotice.IsVisible && MapNoticeText.Text.Contains(Expected("508클", "508")));
        Check("inlineReviewUsesBothValues", QuickKeep.IsVisible && QuickApply.IsVisible &&
            QuickKeep.Content.ToString() == Expected("508클 유지", "Keep 508") && QuickApply.Content.ToString() == Expected("512클로 정정", "Use 512") &&
            (int?)QuickKeep.Tag == 512 && (int?)QuickApply.Tag == 512);
        ReviewMap_Click(this, new RoutedEventArgs());
        Check("mapReviewNavigatesToCorrection", CourseClearsInput.IsVisible && ApplyMapButton.IsVisible &&
            KeepMapButton.IsVisible && (int?)ApplyMapButton.Tag == 512);
        Check("longSessionShowsTotalHours", Models.CourseRun.FormatPlayTime(90061) == "25:01:01");
        Check("blankNeverResetsTotal", !SetClearsButton.IsEnabled && CourseClearsInput.Text.Length == 0);
        CourseClearsInput.Text = "잘못된 값";
        Check("invalidCorrectionDisabled", !SetClearsButton.IsEnabled);
        CourseClearsInput.Text = "508";
        Check("validCorrectionAvailable", SetClearsButton.IsEnabled);
        CourseClearsInput.Clear();

        var normalWidth = Width;
        var normalHeight = Height;
        Width = MinWidth;
        Height = MinHeight;
        Capture(this, "settings-compact");
        Check("compactBrandFits", AppName.Text == "SMM2" && AppName.IsVisible &&
            AppName.ActualWidth > 0 && AppName.ActualWidth + 4 <= Brand.ActualWidth);
        Check("compactIconsKeepNamesAndCapture", Navigation.Width == 64 && CompactCapture.IsVisible &&
            !SidebarDetails.IsVisible && GameButton.ToolTip?.ToString() == Expected("게임 정보", "Dashboard") && SidebarCaptureButton.IsVisible);
        Check("languageLabelMatchesUi", System.Windows.Automation.AutomationProperties.GetName(DisplayLanguageInput)
            == Expected("언어", "Language"));
        var languages = CourseLanguagesInput.Text;
        Check("wizulStartsOnForNewSettings", UseWizulInput.IsChecked == true && CourseOptions().UseWizul);
        var oldOptions = ReadSavedOptions("""{"Languages":"eng","CaptureIntervalMs":250}""");
        Check("legacySettingsFollowWindows", oldOptions.DisplayLanguage == "system");
        var initialLanguage = CourseOptions().DisplayLanguage;
        DisplayLanguageInput.SelectedValue = Ui.English ? "ko" : "en";
        Check("displayLanguageSavedWithoutChangingOcr", StoredOptions().Languages == languages &&
            StoredOptions().DisplayLanguage == (Ui.English ? "ko" : "en"));
        Check("languageChangeExplainsRestart", CourseActionStatus.Text.Contains(Expected("다시 열면", "Restart")));
        DisplayLanguageInput.SelectedValue = initialLanguage;
        Check("displayLanguageRestored", StoredOptions().DisplayLanguage == initialLanguage);
        Check("wizulEnabledOnUpgrade", oldOptions.UseWizul && oldOptions.Languages == "eng" &&
            oldOptions.CaptureIntervalMs == 250);
        Check("wizulKeepsExplicitChoices", !ReadSavedOptions("""{"UseWizul":false}""").UseWizul &&
            ReadSavedOptions("""{"UseWizul":true}""").UseWizul);
        UseWizulInput.IsChecked = false;
        UseWizulInput.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
        Check("wizulOptOutSaved", !StoredOptions().UseWizul);
        UseWizulInput.IsChecked = true;
        UseWizulInput.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
        Check("wizulOptInSaved", StoredOptions().UseWizul);
        CourseLanguagesInput.Text = "eng";
        Game_Click(this, new RoutedEventArgs());
        Check("leavingSettingsSavesThem", JsonSerializer.Deserialize<Models.CourseConnectionSettings>(
            File.ReadAllText(CourseOptionsPath))!.Languages == "eng" && CourseActionStatus.Text == "");
        ShowCourseWindow(false);
        CourseImageInput.Text = "test-image.png";
        ReportOptions();
        CourseLanguagesInput.Text = languages;
        CourseCaptureIntervalInput.Text = "0";
        CourseClearImage_Click(this, new RoutedEventArgs());
        Models.CourseConnectionSettings StoredOptions() => JsonSerializer.Deserialize<Models.CourseConnectionSettings>(
            File.ReadAllText(CourseOptionsPath))!;
        Check("failedImageSwitchNeverReportsSuccess", CourseActionStatus.Text == "" &&
            SaveAlert.IsVisible && SaveAlertText.Text.Contains(Expected("캡처 간격", "capture interval")) && StoredOptions().ImagePath == "test-image.png");
        History_Click(this, new RoutedEventArgs());
        Check("settingsErrorVisibleOnHistory", HistoryHost.IsVisible && SaveAlert.IsVisible &&
            SaveAlertText.Text.Contains(Expected("설정을 저장하지 못했습니다", "Could not save settings")));
        Check("invalidSettingOffersCorrection", FixSetting.IsVisible && (string)FixSetting.Content == Expected("설정 열기", "Open settings") &&
            !RetrySave.IsVisible);
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        Capture(this, "history-save-warning");
        Close();
        Check("failedOptionsCancelClose", IsVisible && IsEnabled && !_courseCloseReady &&
            CourseImageInput.Text == "" && CourseCaptureIntervalInput.Text == "0");
        Game_Click(this, new RoutedEventArgs());
        Check("unsavedSettingIsExplained", SaveAlert.IsVisible && SaveAlertText.Text.Contains(Expected("저장하지 못했습니다", "Could not save")));
        Click(FixSetting);
        var intervalInput = (TextBox)CourseCaptureIntervalInput.Template.FindName("PART_EditableTextBox", CourseCaptureIntervalInput);
        Check("opensInvalidInterval", CourseSettingsPanel.IsVisible && CourseCaptureIntervalInput.IsKeyboardFocusWithin &&
            intervalInput.SelectedText == "0" && (string)FixSetting.Content == Expected("입력칸으로 이동", "Go to field"));
        Capture(this, "settings-interval-warning");
        Press(intervalInput, Key.Enter);
        Check("invalidEnterKeepsWarning", SaveAlert.IsVisible && FixSetting.IsVisible &&
            StoredOptions().ImagePath == "test-image.png");
        intervalInput.Text = "0.25";
        Check("imeKeyDoesNotSaveSettings", !Press(intervalInput, Key.ImeProcessed) &&
            SaveAlert.IsVisible && StoredOptions().ImagePath == "test-image.png");
        Press(intervalInput, Key.Enter);
        Check("enterSavesIntervalWithoutLeavingField", !SaveAlert.IsVisible && intervalInput.IsKeyboardFocused &&
            StoredOptions().CaptureIntervalMs == 250 && StoredOptions().ImagePath == "");
        CourseCaptureIntervalInput.IsDropDownOpen = true;
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        CourseCaptureIntervalInput.SelectedItem = CourseCaptureIntervalInput.Items.OfType<ComboBoxItem>()
            .Single(item => (string)item.Content == "1");
        Press(intervalInput, Key.Enter);
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        Check("enterConfirmsDropdownSelection", !CourseCaptureIntervalInput.IsDropDownOpen &&
            StoredOptions().CaptureIntervalMs == 1000);
        Check("manualCorrectionKeepsEnter", !Press(CourseClearsInput, Key.Enter));
        CourseCaptureIntervalInput.Text = "0.5";
        using (File.Open(CourseOptionsPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Press(intervalInput, Key.Enter);
            Check("lockedOptionsPreserveLastSave", SaveAlert.IsVisible && RetrySave.IsVisible &&
                !FixSetting.IsVisible && StoredOptions().CaptureIntervalMs == 1000);
            Check("lockedOptionsLocalized", SaveAlertText.Text.Contains(Expected("설정 파일을 사용 중", "settings file is in use")) &&
                !SaveAlertText.Text.Contains(CourseOptionsPath));
        }
        Click(RetrySave);
        Check("optionsRetryPersistsAllInputs", !SaveAlert.IsVisible && StoredOptions() == CourseOptions());
        Check("diskFullHintLocalized", SaveFailureHint(new IOException("Disk full", unchecked((int)0x80070070)),
            Expected("기록 파일", "history file")).Contains(Expected("저장 공간이 부족합니다", "disk space")));
        var hint = SaveFailureHint(new IOException("Private path", unchecked((int)0x80070017)), Expected("기록 파일", "history file"));
        Check("unknownFailureKeepsCodeOnly", hint.Contains("0x80070017") && !hint.Contains("Private path"));
        var originalAddress = CourseObsAddress.Text;
        CourseObsAddress.Text = "invalid";
        History_Click(this, new RoutedEventArgs());
        Click(FixSetting);
        Check("opensInvalidObsAddress", CourseObsAddress.IsKeyboardFocusWithin &&
            CourseObsAddress.SelectedText == "invalid" && !RetrySave.IsVisible && StoredOptions().Address == originalAddress);
        CourseObsAddress.Text = originalAddress;
        Press(CourseObsAddress, Key.Enter);
        Check("enterRestoresOriginalAddress", !SaveAlert.IsVisible && CourseObsAddress.IsKeyboardFocused &&
            StoredOptions().Address == originalAddress);
        CourseCaptureIntervalInput.Text = "0.25";
        Game_Click(this, new RoutedEventArgs());
        Check("correctionClearsAlertAndPersists", !SaveAlert.IsVisible && StoredOptions().CaptureIntervalMs == 250);
        ShowCourseWindow(false);
        CourseCaptureIntervalInput.Text = "0.5";
        Game_Click(this, new RoutedEventArgs());
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
        RenderDashboard(JsonSerializer.SerializeToElement(preview), obsConnected: true);
        RenderMapReview(review);
        Capture(this, "dashboard-compact");
        Check("compactDashboardStopIconFilled", CaptureStopIcon.IsVisible && !CaptureIcon.IsVisible &&
            SidebarStopIcon.Visibility == Visibility.Collapsed);
        Check("compactDashboardOneAction", !SidebarCaptureButton.IsVisible &&
            CourseCaptureButton.IsVisible && !CompactCapture.IsVisible);
        Check("compactTableFits", CourseHistoryList.Columns.Sum(column => column.ActualWidth) <= CourseHistoryList.ActualWidth + 1);
        Check("compactReviewFits", QuickApply.IsVisible &&
            QuickApply.TranslatePoint(new Point(QuickApply.ActualWidth, 0), CourseCard).X < CourseCard.ActualWidth);
        var longSession = preview.DeepClone();
        longSession["Course"] = JsonSerializer.SerializeToNode(new Models.CourseRun { Id = previewRun.Id, Code = previewRun.Code,
            Title = previewRun.Title, Creator = previewRun.Creator, Attempt = 12, Deaths = 123, ElapsedSeconds = 105 * 3600 });
        longSession["EndlessClears"] = 5808;
        var longReview = (review.MapWarning.Replace("508", "5808"), review.SuggestedClears);
        RenderDashboard(JsonSerializer.SerializeToElement(longSession), obsConnected: true);
        RenderMapReview(longReview);
        Capture(this, "dashboard-compact-long");
        longSession["Tracking"] = false;
        RenderDashboard(JsonSerializer.SerializeToElement(longSession), obsConnected: true);
        RenderMapReview(longReview);
        Capture(this, "dashboard-compact-stopped");
        bool InsideScoreboard(FrameworkElement part)
        {
            var bounds = part.TransformToAncestor(Scoreboard).TransformBounds(new Rect(part.RenderSize));
            return bounds.Left >= 0 && bounds.Top >= 0 && bounds.Right <= Scoreboard.ActualWidth && bounds.Bottom <= Scoreboard.ActualHeight;
        }
        Check("longSessionFitsCompactScoreboard", CourseTime.Text == "105:00:00" &&
            new FrameworkElement[] { CourseTime, CourseDeaths, CourseAttempt, CourseLives, CourseClears, StoppedNotice }.All(InsideScoreboard));
        Check("scoreboardCaptionsKeepSize", new[] { TimeCaption, DeathsCaption }.All(caption => Math.Abs(
            caption.TransformToAncestor(this).TransformBounds(new Rect(caption.RenderSize)).Height - AttemptStatCaption.ActualHeight) < 2));
        Check("compactPresetButtonOnScreen", ApplyQuickPreset.IsVisible &&
            ApplyQuickPreset.TranslatePoint(new Point(0, ApplyQuickPreset.ActualHeight), GamePanel).Y <= GamePanel.ActualHeight);
        RenderDashboard(JsonSerializer.SerializeToElement(preview), obsConnected: true);
        RenderMapReview(("클리어 수를 확인하지 못했습니다.", null));
        Check("noDecisionWithoutSuggestion", MapNotice.IsVisible && !QuickKeep.IsVisible && !QuickApply.IsVisible);
        Width = normalWidth;
        Height = normalHeight;
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
        RenderMapReview(("", null));
        Check("staleCorrectionHidden", !MapNotice.IsVisible && ApplyMapButton.Tag == null && !KeepMapButton.IsVisible);

        preview["Tracking"] = false;
        preview["Error"] = "영상 소스 연결 끊김";
        CourseActionStatus.Text = "설정을 저장했습니다.";
        RenderDashboard(JsonSerializer.SerializeToElement(preview), obsConnected: false);
        Check("stoppedCaptureKeepsError", CaptureStatus.Text.Contains(Expected("오류", "error")) && CourseLiveHealth.Text == "영상 소스 연결 끊김");
        RenderCourseState();
        Check("previousCaptureErrorDoesNotEraseNewAction", CourseActionStatus.Text == "설정을 저장했습니다.");
        ShowCourseWindow(false);
        UpdateLayout();
        Check("navigationClearsPreviousAction", CourseActionStatus.Text == "");
        Check("settingsInMainWindow", Window.GetWindow(CourseObsAddress) == this && CourseObsAddress.IsVisible);
        Check("noPasswordByDefault", _passwords is TestObsPasswords &&
            RememberObsPassword.IsChecked == false && !ForgetObsPassword.IsVisible);
        var credentialTarget = Services.WindowsObsPasswords.Target("ws://localhost:4455");
        Check("passwordBoundToExactServer",
            credentialTarget != null && credentialTarget == Services.WindowsObsPasswords.Target("ws://LOCALHOST:4455/") &&
            credentialTarget != Services.WindowsObsPasswords.Target("ws://localhost:4456") &&
            credentialTarget != Services.WindowsObsPasswords.Target("wss://localhost:4455") &&
            Services.WindowsObsPasswords.Target("wss://localhost/Test") != Services.WindowsObsPasswords.Target("wss://localhost/test") &&
            Services.WindowsObsPasswords.Target("ws://user:pass@localhost:4455") == null);
        CourseObsPassword.Password = "isolated-test";
        CourseCaptureIntervalInput.Text = "1.25";
        DetectShortFadesInput.IsChecked = true;
        Check("captureIntervalAcceptsCustomSeconds", CourseOptions().CaptureIntervalMs == 1250);
        SaveCourseOptions(CourseOptions());
        var savedSettings = JsonSerializer.Deserialize<Models.CourseConnectionSettings>(File.ReadAllText(CourseOptionsPath))!;
        Check("settingsNeverContainPassword", !File.ReadAllText(CourseOptionsPath).Contains("isolated-test") &&
            !File.ReadAllText(CourseOptionsPath).Contains("Password"));
        Check("captureIntervalPersists", savedSettings.CaptureIntervalMs == 1250);
        Check("shortFadeChoicePersists", savedSettings.DetectShortFades);
        DetectShortFadesInput.IsChecked = false;
        var blankPath = Path.Combine(directory, "capture-test.png");
        var savedAddress = CourseObsAddress.Text;
        var savedSource = CourseSourceInput.Text;
        CourseImageInput.Text = "";
        CourseSourceInput.Text = "";
        Game_Click(this, new RoutedEventArgs());
        CourseCapture_Click(this, new RoutedEventArgs());
        Check("missingSourceOpensSettings", CourseSourceInput.IsVisible && !_captureChanging &&
            CourseActionStatus.Text.Contains(Expected("게임 화면 소스", "game source")) && CourseCaptureButton.IsEnabled);
        CourseSourceInput.Text = "verification-capture";
        CourseObsAddress.Text = "invalid-obs-address";
        Check("addressChangeClearsPassword", CourseObsPassword.Password.Length == 0);
        CourseObsPassword.Password = "never-store";
        RememberObsPassword.IsChecked = true;
        CourseCapture_Click(this, new RoutedEventArgs());
        for (var i = 0; i < 200 && _captureChanging; i++) await Task.Delay(50);
        Check("failedConnectionCannotSave", _passwordTarget == null &&
            _passwords.Read(Services.WindowsObsPasswords.Target(savedAddress)!) == null);
        RememberObsPassword.IsChecked = false;
        CourseCapture_Click(this, new RoutedEventArgs());
        for (var i = 0; i < 200 && _captureChanging; i++) await Task.Delay(50);
        Check("captureStartAutomaticallyAttemptsObsConnection",
            CourseActionStatus.Text.Contains("ws://127.0.0.1:4455") &&
            !JsonSerializer.SerializeToElement(_courseTracking.Snapshot()).GetProperty("Tracking").GetBoolean() &&
            CourseCaptureButton.IsEnabled && !_captureChanging);
        // Reserve a local port without listening. No connection to the user's OBS is needed.
        using (var offline = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.InterNetwork,
            System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp))
        {
            offline.Bind(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
            CourseObsAddress.Text = $"ws://{offline.LocalEndPoint}";
            Click(LoadSourcesButton);
            for (var i = 0; i < 200 && _loadingSources; i++) await Task.Delay(50);
            var offlineMessage = CourseActionStatus.Text;
            Check("offlineObsShowsConnectionSteps", !_loadingSources && LoadSourcesButton.IsEnabled &&
                offlineMessage.Contains(Expected("WebSocket 서버가 켜져", "WebSocket server")) && offlineMessage.Contains(Expected("주소와 포트", "address and port")) &&
                !offlineMessage.Contains("Unable to connect"));
            Capture(this, "obs-offline");
            CourseCapture_Click(this, new RoutedEventArgs());
            for (var i = 0; i < 200 && _captureChanging; i++) await Task.Delay(50);
            Check("offlineCaptureHasSameGuidance", !_captureChanging && CourseActionStatus.Text == offlineMessage);
        }
        CourseObsAddress.Text = savedAddress;
        CourseSourceInput.Text = savedSource;
        Check("captureStartConnectsAndReceivesObsFrameWithoutSettingsConnect",
            await Services.ObsProtocolVerification.RunAsync(async address =>
            {
                CourseObsAddress.Text = address;
                CourseObsPassword.Password = "test-password";
                RememberObsPassword.IsChecked = true;
                CourseSourceInput.Text = "Capture";
                CourseCapture_Click(this, new RoutedEventArgs());
                for (var i = 0; i < 160; i++)
                {
                    await Task.Delay(50);
                    var current = JsonSerializer.SerializeToElement(_courseTracking.Snapshot());
                    // The first screenshot arrives before its course ID is recognized.
                    // The stop and memo tests below need a real, active run.
                    if (!_captureChanging && current.GetProperty("IsCourseActive").GetBoolean())
                        break;
                }
                var snapshot = JsonSerializer.SerializeToElement(_courseTracking.Snapshot());
                var received = snapshot.GetProperty("Tracking").GetBoolean() &&
                    snapshot.GetProperty("IsCourseActive").GetBoolean() &&
                    snapshot.GetProperty("LastFrameAt").ValueKind != JsonValueKind.Null;
                await _courseTracking.StopAsync();
                var target = Services.WindowsObsPasswords.Target(address)!;
                Check("optInWritesOnlyAfterAuth", _passwords.Read(target) == "test-password" &&
                    _courseObs.UsedPassword && !File.ReadAllText(CourseOptionsPath).Contains("test-password") &&
                    !JsonSerializer.Serialize(_courseTracking.OverlaySnapshot()).Contains("test-password"));
                CourseObsAddress.Text = savedAddress;
                LoadObsPassword();
                Check("neverPrefillAnotherServer", CourseObsPassword.Password == "" && RememberObsPassword.IsChecked == false);
                CourseObsAddress.Text = address;
                LoadObsPassword();
                Check("rememberedOnlyForMatchingServer", CourseObsPassword.Password == "test-password" &&
                    ForgetObsPassword.Visibility == Visibility.Visible);
                ForgetObsPassword_Click(this, new RoutedEventArgs());
                Check("forgetClearsStoredAndEnteredValue", _passwords.Read(target) == null &&
                    CourseObsPassword.Password == "" && RememberObsPassword.IsChecked == false);
                CourseObsAddress.Text = savedAddress;
                CourseSourceInput.Text = savedSource;
                CourseObsPassword.Password = "isolated-test";
                return received;
            }));
        new Services.GameFrame(1920, 1080, new byte[1920 * 1080 * 4]).SaveCrop(blankPath, 0, 0, 1, 1);
        CourseImageInput.Text = blankPath; CourseCaptureIntervalInput.Text = "0.1";
        CourseCapture_Click(this, new RoutedEventArgs());
        for (var i = 0; i < 40 && _captureChanging; i++) await Task.Delay(50);
        RenderCourseState();
        History_Click(this, new RoutedEventArgs());
        UpdateLayout();
        Check("globalCaptureAvailableOffDashboard", !GamePanel.IsVisible && SidebarCaptureButton.IsVisible &&
            SidebarCaptureButton.IsEnabled && SidebarSource.Text == Expected("이미지 테스트", "Image test"));
        Check("captureButtonTogglesToStop", CaptureLabel.Text == Expected("캡처 중지", "Stop capture") && CaptureStatus.Text.Contains(Expected("캡처 중", "Capturing")) &&
            SidebarStopIcon.IsVisible && SidebarStopIcon.Fill == SidebarCaptureButton.Foreground &&
            JsonSerializer.SerializeToElement(_courseTracking.Snapshot()).GetProperty("IntervalMs").GetInt32() == 100);
        Click(SidebarCaptureButton);
        for (var i = 0; i < 40 && _captureChanging; i++) await Task.Delay(50);
        RenderCourseState();
        Check("stopDoesNotChangeTab", HistoryHost.IsVisible && SidebarCaptureButton.IsEnabled);
        Click(SidebarCaptureButton);
        for (var i = 0; i < 40 && _captureChanging; i++) await Task.Delay(50);
        RenderCourseState();
        Check("sidebarStartsOnHistory", HistoryHost.IsVisible && CaptureLabel.Text == Expected("캡처 중지", "Stop capture"));
        Click(SidebarCaptureButton);
        for (var i = 0; i < 40 && _captureChanging; i++) await Task.Delay(50);
        RenderCourseState();
        ShowCourseWindow(false);
        Check("captureButtonStopsAndReturnsToStart", CaptureLabel.Text == Expected("캡처 시작", "Start capture") &&
            CaptureIcon.Text == "\uE768" && CaptureIcon.Visibility == Visibility.Visible &&
            !SidebarStopIcon.IsVisible && CaptureStopIcon.Visibility == Visibility.Collapsed &&
            StoppedText.Text == Expected("캡처 중지됨", "Capture stopped") && CaptureStatus.Text.Contains(Expected("중지됨", "stopped")) && !JsonSerializer.SerializeToElement(_courseTracking.Snapshot()).GetProperty("Tracking").GetBoolean());
        CourseImageInput.Text = "";
        Capture(this, "tracking-settings");
        Game_Click(this, new RoutedEventArgs()); ShowCourseWindow(false);
        Check("settingsReopenPreservesInputs", CourseObsPassword.Password == "isolated-test");
        CourseObsPassword.Clear(); Game_Click(this, new RoutedEventArgs());
        ShowCourseWindow(true); UpdateLayout();
        Check("urlsInMainWindow", Window.GetWindow(CourseOverlayLinks) == this && CourseOverlayLinks.IsVisible);
        Check("onlyCombinedOverlayUrlAvailable", CourseOverlayLinks.Items.Count == 1 && JsonSerializer.Serialize(CourseOverlayLinks.Items[0]).Contains("course-combined.html"));
        Check("onlyFiveEffectRowsAndNoFontControls", CourseAnimationRows.Children.Count == 5);
        var row = (StackPanel)CourseAnimationRows.Children[0];
        var choice = (ComboBox)row.Children[1]; choice.SelectedIndex = 1;
        Check("sixEffectChoicesAvailable", choice.Items.Count == 6);
        Check("directionChoiceSaves", JsonSerializer.SerializeToElement(_courseTracking.Snapshot())
            .GetProperty("OverlayDirections").GetProperty("course-time").GetString() == "right");
        var previewButton = (Button)row.Children[2];
        var sampleText = (TextBlock)((Border)row.Children[3]).Child;
        var previewPanel = (Border)row.Children[3];
        Check("allRowsShowExamplesAtRest", CourseAnimationRows.Children.OfType<StackPanel>()
            .All(r => ((Border)r.Children[3]).Child is TextBlock { Text.Length: > 0, Opacity: > 0 and < 1 }));
        Check("previewHasOwnSurface", previewPanel.Background != null && previewPanel.CornerRadius.TopLeft > 0);
        Click(previewButton);
        Check("previewButtonStartsOpacityAnimation", sampleText.HasAnimatedProperties);
        Check("previewButtonStartsMovement", ((TranslateTransform)sampleText.RenderTransform).HasAnimatedProperties);
        Check("effectPreviewLocal",
            JsonSerializer.SerializeToElement(_courseTracking.OverlaySnapshot())
                .GetProperty("OverlayDirections").GetProperty("course-time").GetString() == "right");
        // A hidden window may not receive a render tick during a wall-clock delay.
        foreach (var (direction, x, y) in new[] {
            ("left", -72, 0), ("up", 0, -72), ("down", 0, 72),
            ("fade", 0, 0), ("none", 0, 0), ("right", 72, 0) })
        {
            var effect = PreviewEffect(sampleText, direction);
            effect.Pause(sampleText);
            var slide = (TranslateTransform)sampleText.RenderTransform;
            void Seek(double seconds) => effect.SeekAlignedToLastTick(sampleText,
                TimeSpan.FromSeconds(seconds), TimeSeekOrigin.BeginTime);
            Seek(0);
            Check($"previewStart:{direction}", slide.X == x && slide.Y == y &&
                sampleText.Opacity == (direction == "none" ? 1 : 0));
            Seek(.6);
            Check($"previewVisible:{direction}", sampleText.Opacity == 1 && slide.X == 0 && slide.Y == 0);
            if (direction == "right") Capture(this, "overlay-urls");
            Seek(1.7);
            Check($"previewStopped:{direction}", sampleText.Opacity == .6);
            effect.Remove(sampleText);
        }
        Game_Click(this, new RoutedEventArgs()); ShowCourseWindow(true);
        Check("urlsReopenPreservesDirection", choice.SelectedIndex == 1);
        Game_Click(this, new RoutedEventArgs());
        CourseLayout_Click(this, new RoutedEventArgs());
        var editor = _courseLayoutWindow!;
        UpdateLayout();
        Check("editorHasMoreSpaceAndKeepsObsStatus", Navigation.Width == 64 && CompactCapture.IsVisible &&
            CompactCapture.ToolTip?.ToString()?.Contains("OBS") == true);
        Check("editorShowsCompactBrand", AppName.Text == "SMM2" && AppName.IsVisible);
        Check("noHistoryOnEditorEntry", !editor.UndoEdit.IsEnabled && !editor.HudGuide.IsVisible);
        editor.ShowHud.IsChecked = true;
        editor.UpdateLayout();
        Check("guideIsEditorOnly", editor.HudGuide.IsVisible && !editor.HudGuide.IsHitTestVisible &&
            !editor.ApplyButton.IsEnabled && editor.Surface.Children.Count == 0 &&
            Math.Abs(editor.HudGuide.ActualWidth - editor.CanvasView.ActualWidth) <= 1);
        editor.ShowHud.IsChecked = false;
        Check("editorInitiallyClean", !editor.ApplyButton.IsEnabled && !editor.Inspector.IsVisible);
        Check("allOverlayTilesVisible", editor.TilePanel.IsVisible && editor.Tiles.Children.Count == 12);
        var legacy = JsonSerializer.Deserialize<CourseLayoutWindow.LayoutPreset>(
            """{"Width":1280,"Height":720,"Elements":[]}""");
        Check("legacyPresetDefaultsToNoto", legacy?.Font == Models.OverlayFonts.NotoSansKR);
        Check("presetUsesEffectiveFont", legacy != null &&
            legacy.Signature() == (legacy with { Font = "unknown" }).Signature() &&
            legacy.Signature() != (legacy with { Font = Models.OverlayFonts.Pretendard }).Signature());
        var noto = new Typeface(editor.PreviewFont, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        Check("editorDefaultsToNotoBold", (string)editor.FontChoice.SelectedItem == Models.OverlayFonts.NotoSansKR &&
            noto.TryGetGlyphTypeface(out var notoFace) && notoFace.Weight == FontWeights.Bold &&
            notoFace.FamilyNames.Values.Any(name => name.StartsWith("Noto Sans KR", StringComparison.Ordinal)) &&
            "ABC-0123456789맵클회차".All(c => notoFace.CharacterToGlyphMap.ContainsKey(c)));
        foreach (var weight in new[] { FontWeights.Normal, FontWeights.SemiBold, FontWeights.Bold })
        {
            var typeface = new Typeface(FontFamily, FontStyles.Normal, weight, FontStretches.Normal);
            Check($"embeddedPretendard{weight}", typeface.TryGetGlyphTypeface(out var face)
                && face.FamilyNames.Values.Any(name => name.StartsWith("Pretendard", StringComparison.Ordinal))
                && face.Weight == weight && "ABC-0123456789맵클회차".All(c => face.CharacterToGlyphMap.ContainsKey(c)));
        }
        Button Tile(string key) => editor.Tiles.Children.OfType<Button>().Single(b => (string)b.Tag == key);
        Click(Tile("course-deaths"));
        Check("singleClickAddsAnAutoSizedLayer", editor.ApplyButton.IsEnabled &&
            editor.AutoSizeMode.IsChecked == true && editor.Elements.Single().Kind == "course-deaths");
        Click(editor.RemoveButton);
        Check("removingOnlyLayerReturnsToClean", !editor.ApplyButton.IsEnabled && editor.UndoButton.IsVisible);
        Click(editor.UndoButton);
        Check("undoRestoresDeletedLayer", editor.Elements.Single().Kind == "course-deaths" &&
            !editor.Toast.IsVisible && editor.ApplyButton.IsEnabled);
        editor.SetFields(120, 220, 600, 180, 72);
        Check("manualBoxAndAlignmentAreShown", editor.ManualSizeMode.IsChecked == true && editor.AlignStart.IsChecked == true);
        bool Press(UIElement target, Key key)
        {
            UpdateLayout();
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target),
                Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            target.RaiseEvent(args);
            return args.Handled;
        }
        Press(editor.PositionX, Key.Delete);
        Check("editingNumbersNeverDeletesLayer", editor.Elements.Count == 1);
        Press(editor.Surface, Key.Right);
        editor.Nudge(Key.Down, true);
        Check("movementUsesBroadcastPixels", editor.Elements[0].X == 121 && editor.Elements[0].Y == 230);
        editor.Nudge(Key.Left, false);
        editor.Nudge(Key.Up, true);
        var deathId = editor.Elements.Last().Id;
        Click(Tile("course-code"));
        static Rect Bounds(Models.CourseOverlayElement e) => new(e.X, e.Y, e.Width, e.Height);
        Check("newLayerUsesAnAvailableArea", !Bounds(editor.Elements[0]).IntersectsWith(Bounds(editor.Elements[1])));
        editor.SetFields(600, 50, 1200, 180, 64);
        var codeId = editor.Elements.Last().Id;
        editor.FontInput.Text = "80";
        editor.SelectElement(deathId);
        Check("unappliedFontInputSurvivesSelectionChange", editor.Elements.Single(x => x.Id == codeId).FontPoints == 80);
        editor.FontInput.Text = "잘못된 입력";
        Check("invalidInputBlocksSameElementDragSelection", !editor.SelectElement(deathId) && editor.FontInput.Text == "잘못된 입력");
        editor.FontChoice.SelectedItem = Models.OverlayFonts.Pretendard;
        Check("changingFontDoesNotLoseInvalidInput", editor.FontInput.Text == "잘못된 입력" &&
            (string)editor.FontChoice.SelectedItem == Models.OverlayFonts.NotoSansKR);
        editor.FontInput.Text = "72";
        editor.SetResolution(1280, 720);
        Check("validCorrectionClearsErrorToast", !editor.Toast.IsVisible);
        Check("editorCanvasUsesConfiguredResolution", editor.Surface.Width == 1280 && editor.Surface.Height == 720);
        editor.AutoSizeSelected(); editor.CenterSelected();
        var sized = editor.Elements.Single(x => x.Id == deathId);
        Check("autoSizeShrinksBoxAndCenterFlagSet", sized.AutoSize && sized.Center && sized.Width < 600 && sized.Height < 180);
        editor.UpdateLayout();
        string TopId() => (string)((ListBoxItem)editor.Layers.Items[0]).Tag;
        Check("topLayerFirst", TopId() == codeId && editor.MoveUp.IsEnabled && !editor.MoveDown.IsEnabled);
        Click(editor.MoveUp);
        Check("raisingLayerMatchesCanvas", TopId() == deathId && editor.Elements[^1].Id == deathId &&
            (string)((Border)editor.Surface.Children[^1]).Tag == deathId && !editor.MoveUp.IsEnabled);
        Click(editor.MoveDown);
        Check("loweringLayerRestoresLegacyOrder", TopId() == codeId && editor.Elements[^1].Id == codeId);
        Click(editor.MoveUp);
        editor.DropLayer(2);
        Check("dragToBottom", TopId() == codeId && editor.Elements[0].Id == deathId);
        editor.DropLayer(0);
        Check("dragToTop", TopId() == deathId && editor.Elements[^1].Id == deathId);
        Check("inspectorReflectsActualModes", editor.AutoSizeMode.IsChecked == true && editor.AlignMiddle.IsChecked == true);
        Capture(this, "combined-layout-editor");
        editor.ShowHud.IsChecked = true;
        Capture(this, "editor-hud");
        editor.ShowHud.IsChecked = false;
        double originalSize = sized.Height;
        editor.FontChoice.SelectedItem = Models.OverlayFonts.Pretendard;
        Check("fontDraftOnlyAffectsPreview", editor.PreviewFont.Equals(FontFamily) &&
            JsonSerializer.SerializeToElement(_courseTracking.OverlaySnapshot()).GetProperty("OverlayFont").GetString()
                == Models.OverlayFonts.NotoSansKR);
        Check("fontChangeKeepsPlacement", sized.X == 120 && sized.Y == 220 && sized.FontPoints == 72 &&
            Math.Abs(sized.Height - originalSize) <= 1);
        Capture(this, "editor-pretendard");
        Width = MinWidth;
        Height = MinHeight;
        Capture(this, "editor-compact");
        Check("compactSourceShowsConnectionHint", CompactCapture.ToolTip?.ToString()?.Contains("OBS") == true);
        Check("editorBackAndOrderInCompact", editor.BackButton.IsVisible && editor.MoveDown.IsVisible &&
            editor.MoveDown.TranslatePoint(new Point(editor.MoveDown.ActualWidth, 0), this).X < ActualWidth);
        Check("compactInspectorFits", editor.Inspector.TranslatePoint(new Point(0, editor.Inspector.ActualHeight), editor).Y <= editor.ActualHeight &&
            editor.Layers.ActualHeight > 80 && !editor.TilePanel.IsVisible && editor.OpenTiles.IsVisible);
        var compactSize = editor.CanvasView.ActualWidth;
        Click(editor.OpenTiles);
        Capture(this, "editor-tiles");
        Check("compactTilesKeepPreviewSize", editor.TilePanel.IsVisible && editor.Tiles.Columns == 4 &&
            editor.CanvasView.ActualWidth == compactSize &&
            editor.CanvasView.TranslatePoint(new Point(0, editor.CanvasView.ActualHeight), editor.Stage).Y <=
            editor.TilePanel.TranslatePoint(new Point(), editor.Stage).Y + 1);
        Click(Tile("course-lives"));
        Check("addingClosesCompactTiles", !editor.TilePanel.IsVisible && editor.Elements.Count == 3);
        Click(editor.RemoveButton);
        Check("deleteOffersUndo", editor.UndoButton.IsVisible);
        editor.Nudge(Key.Right, false);
        Check("noUndoOverNewerWork", !editor.UndoButton.IsVisible);
        editor.Nudge(Key.Left, false);
        Click(editor.BackButton);
        Check("backToUrlsWithoutPublishing", CourseUrlsPanel.IsVisible && OpenEditorButton.IsVisible &&
            JsonSerializer.SerializeToElement(_courseTracking.OverlaySnapshot()).GetProperty("OverlayLayout").GetArrayLength() == 0);
        Capture(this, "overlay-compact");
        Click(OpenEditorButton);
        Check("backRetainsDraft", _courseLayoutWindow == editor && editor.Elements.Count == 2 && TopId() == deathId);
        Height = normalHeight;
        Width = 1066;
        UpdateLayout();
        Check("editorStableAtWidthBreakpoint", editor.OpenTiles.IsVisible && Navigation.Width == 64);
        Width = normalWidth;
        UpdateLayout();
        Check("editorRestoresWideTiles", editor.TilePanel.IsVisible && !editor.OpenTiles.IsVisible && editor.Tiles.Columns == 6);
        editor.SelectElement(codeId);
        editor.SetFields(100, 100, 260, 90, 80);
        editor.FitFontSelected();
        var fitted = editor.Elements.Single(x => x.Id == codeId);
        Check("fitFontKeepsBoxAndShrinksText", fitted.Width == 260 && fitted.Height == 90 && fitted.FontPoints < 80 && fitted.FontPoints > 1);
        editor.AutoSizeSelected();
        editor.SetFields(1280 - fitted.Width, 720 - fitted.Height, fitted.Width, fitted.Height, fitted.FontPoints);
        Check("fittedBoxCanTouchBottomRight", fitted.X + fitted.Width == 1280 && fitted.Y + fitted.Height == 720);
        editor.Nudge(Key.Right, true);
        editor.Nudge(Key.Down, false);
        Check("nudgeConstrainedToCanvas", fitted.X + fitted.Width == 1280 && fitted.Y + fitted.Height == 720);
        Click(editor.ApplyButton);
        Check("wideNavigationRestoredOnPublish", Navigation.Width == 178 && AppName.Text == "SMM2 Tracker");
        Check("applyClosesAndSavesCanvasResolution", !editor.IsVisible && JsonSerializer.SerializeToElement(_courseTracking.Snapshot()).GetProperty("OverlayWidth").GetInt32() == 1280);
        var layout = JsonSerializer.SerializeToElement(_courseTracking.Snapshot()).GetProperty("OverlayLayout");
        Check("fontAppliedToBroadcast", OverlayFontLabel.Text == Models.OverlayFonts.Pretendard &&
            JsonSerializer.SerializeToElement(_courseTracking.OverlaySnapshot()).GetProperty("OverlayFont").GetString()
                == Models.OverlayFonts.Pretendard);
        Check("urlsResolutionAndLayerOrderMatch", OverlayResolution.Text == "1280 × 720 px" &&
            layout[1].GetProperty("Id").GetString() == deathId);
        Check("layoutAddsPlacesSizesAndSaves", layout.EnumerateArray().Any(x => x.GetProperty("Id").GetString() == deathId && x.GetProperty("X").GetDouble() == 120 && x.GetProperty("Y").GetDouble() == 220 && x.GetProperty("FontPoints").GetDouble() == 72));
        CourseLayout_Click(this, new RoutedEventArgs()); editor = _courseLayoutWindow!;
        Check("layoutRestoresOnReopen", editor.Elements.Any(x => x.Id == deathId && x.X == 120 && x.FontPoints == 72));
        Check("savedOrderReopensTopFirst", TopId() == deathId);
        Check("editorReopensWithFont", (string)editor.FontChoice.SelectedItem == Models.OverlayFonts.Pretendard);
        const string presetTitle = "일반 방송";
        var presetName = CourseLayoutWindow.ReadPresets().ContainsKey(presetTitle)
            ? "검증-" + Guid.NewGuid().ToString("N") : presetTitle;
        Check("appliedEditorHasNoPendingChanges", !editor.ApplyButton.IsEnabled);
        UpdateLayout();
        var initialDraft = JsonSerializer.Serialize(editor.Elements);
        editor.Nudge(Key.Left, true);
        editor.DropLayer(2);
        Click(editor.UndoEdit);
        Check("undoLayerReorderKeepsEarlierNudge", TopId() == deathId &&
            editor.Elements[^1].X == 110 && editor.ApplyButton.IsEnabled);
        Click(editor.UndoEdit);
        Check("undoRevertsToPublished", !editor.ApplyButton.IsEnabled &&
            JsonSerializer.Serialize(editor.Elements) == initialDraft && !editor.UndoEdit.IsEnabled);
        editor.AlignEnd.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var aligned = editor.Elements[^1];
        Check("rightAlignmentSwitchesOffCenter", aligned.AlignRight && !aligned.Center &&
            editor.AlignEnd.IsChecked == true);
        var fixedEdge = aligned.X + aligned.Width;
        editor.FontInput.Text = "48";
        editor.SelectElement(aligned.Id);
        Check("autoSizeRetainsRightEdge", aligned.Width + aligned.X == fixedEdge);
        Click(editor.UndoEdit);
        Click(editor.UndoEdit);
        Check("undoRightAndFont", !editor.ApplyButton.IsEnabled && JsonSerializer.Serialize(editor.Elements) == initialDraft);
        editor.FontInput.Text = "오류";
        Click(editor.UndoEdit);
        Check("undoInvalidField", editor.FontInput.Text == "72" && !editor.ApplyButton.IsEnabled);
        editor.Nudge(Key.Right, true);
        editor.Nudge(Key.Left, true);
        Check("movingBackClearsDirtyState", !editor.ApplyButton.IsEnabled);
        Capture(this, "editor-applied");
        Click(editor.PresetButton);
        editor.NewPresetName.Text = " ";
        Click(editor.SavePreset);
        Check("emptyPresetNameKeepsMenuOpen", editor.PresetLayer.IsVisible && editor.PresetError.IsVisible);
        editor.NewPresetName.Text = presetName;
        Check("newPresetSaysSave", (string)editor.SavePreset.Content == Expected("저장", "Save") && !editor.PresetError.IsVisible);
        using (File.Open(presetPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Click(editor.SavePreset);
            Check("lockedPresetKeepsDraftAndExplainsFailure", editor.PresetLayer.IsVisible && editor.PresetError.IsVisible &&
                editor.PresetError.Text.StartsWith(Expected("프리셋을 저장하지 못했습니다.\n프리셋 파일을", "Could not save the preset.\nThe preset file")) &&
                !editor.PresetError.Text.Contains(presetPath) &&
                editor.NewPresetName.Text == presetName && !CourseLayoutWindow.ReadPresets().ContainsKey(presetName));
            Capture(this, "preset-save-failed");
        }
        Click(editor.SavePreset);
        Check("saveDoesNotChangeBroadcast", !editor.PresetLayer.IsVisible && !editor.ApplyButton.IsEnabled);
        editor.SelectElement(deathId); editor.RemoveSelected(); editor.SetResolution(1920, 1080);
        editor.FontChoice.SelectedItem = Models.OverlayFonts.NotoSansKR;
        Click(editor.PresetButton);
        Check("existingPresetSaysReplace", (string)editor.SavePreset.Content == Expected("덮어쓰기", "Overwrite"));
        editor.NewPresetName.Text += " ";
        Check("presetTrimsBeforeReplace", (string)editor.SavePreset.Content == Expected("덮어쓰기", "Overwrite"));
        editor.NewPresetName.Text = presetName;
        Capture(this, "editor-presets");
        var presetRow = editor.PresetRows.Children.OfType<DockPanel>().Single(r =>
            r.Children[1] is Button b && (string)b.ToolTip == Expected(presetName + " 불러오기", "Load " + presetName));
        Click((Button)presetRow.Children[1]);
        Check("presetOffersUndoEvenWhenMatchingPublished", editor.UndoButton.IsVisible && !editor.ApplyButton.IsEnabled);
        Click(editor.UndoButton);
        Check("undoPresetRestoresDraft", editor.Surface.Width == 1920 && editor.Elements.Count == 1 &&
            (string)editor.FontChoice.SelectedItem == Models.OverlayFonts.NotoSansKR && editor.ApplyButton.IsEnabled);
        editor.LoadNamedPreset(presetName);
        Check("presetRetainsFont", (string)editor.FontChoice.SelectedItem == Models.OverlayFonts.Pretendard);
        Check("presetRetainsLayerOrder", TopId() == deathId && editor.Elements[^1].Id == deathId);
        Check("presetRestoresResolutionAndElementSettings", editor.Surface.Width == 1280 && editor.Surface.Height == 720 &&
            editor.Elements.Any(x => x.Id == deathId && x.X == 120 && x.FontPoints == 72 && x.AutoSize && x.Center));
        editor.FontChoice.SelectedItem = Models.OverlayFonts.NotoSansKR;
        var trackerPath = Path.Combine(App.DataDirectory, "course-tracker.json");
        using (File.Open(trackerPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Click(editor.ApplyButton);
            Check("lockedLayoutRemainsEditable", editor.ApplyButton.IsEnabled && editor.Toast.IsVisible &&
                editor.Notice.Text.Contains(Expected("배치를 적용하지 못했습니다", "Could not apply the layout")) && editor.Notice.Text.Contains(Expected("기록 파일", "history file")) &&
                JsonSerializer.SerializeToElement(_courseTracking.OverlaySnapshot()).GetProperty("OverlayFont").GetString() ==
                    Models.OverlayFonts.Pretendard);
            Capture(this, "layout-apply-failed");
        }
        editor.ApplyAndClose();
        Game_Click(this, new RoutedEventArgs());
        Check("sameLayoutDifferentFontIsCustom", QuickPresets.SelectedItem == null);
        CourseLayout_Click(this, new RoutedEventArgs());
        editor = _courseLayoutWindow!;
        editor.SelectElement(deathId);
        UpdateLayout();
        editor.Surface.Focus();
        Press(editor.Surface, Key.Delete);
        Check("deleteShortcutOffersUndo", editor.Elements.Count == 1 && editor.UndoButton.IsVisible);
        Capture(this, "editor-undo");
        editor.ApplyAndClose();
        Check("layoutRemovesElement", !JsonSerializer.SerializeToElement(_courseTracking.Snapshot()).GetProperty("OverlayLayout").EnumerateArray().Any(x => x.GetProperty("Id").GetString() == deathId));

        Game_Click(this, new RoutedEventArgs());
        QuickPresets.SelectedItem = presetName;
        Check("compactCaptureAndPresetSelector", CourseCaptureButton.Height == 52 && ApplyQuickPreset.IsEnabled);
        using (File.Open(trackerPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Click(ApplyQuickPreset);
            Check("quickPresetShowsApplyFailure", PresetInfo.Text.Contains(Expected("배치를 적용하지 못했습니다", "Could not apply the layout")) &&
                PresetInfo.Text.Contains(Expected("기록 파일", "history file")) && ApplyQuickPreset.IsEnabled);
        }
        ApplyQuickPreset_Click(this, new RoutedEventArgs());
        var applied = JsonSerializer.SerializeToElement(_courseTracking.Snapshot());
        Check("quickPresetAppliesFont", applied.GetProperty("OverlayFont").GetString() == Models.OverlayFonts.Pretendard);
        Check("quickPresetApplies", applied.GetProperty("OverlayWidth").GetInt32() == 1280 &&
            applied.GetProperty("OverlayLayout").EnumerateArray().Any(x => x.GetProperty("Id").GetString() == deathId) && PresetInfo.Text.Contains(presetName));
        var first = DateTimeOffset.UtcNow.AddMinutes(-1);
        void ReadMap(int number, int offset)
        {
            var timestamp = first.AddSeconds(offset);
            _courseTracking.ObserveMap(new(timestamp, number, Both: true), timestamp);
        }
        int BroadcastValue() => JsonSerializer.SerializeToElement(_courseTracking.OverlaySnapshot())
            .GetProperty("EndlessClears").GetInt32();
        ReadMap(508, 0);
        ReadMap(512, 5);
        RenderCourseState();
        UpdateLayout();
        Check("pendingHiddenFromBroadcast", BroadcastValue() == 508 && QuickApply.IsVisible);
        ReadMap(513, 10);
        Click(QuickApply);
        Check("staleClickRespectsNewMap", BroadcastValue() == 508 && (int?)QuickApply.Tag == 513 &&
            CourseActionStatus.Text.Contains(Expected("바뀌었습니다", "changed")));
        Click(QuickKeep);
        Check("inlineKeepOnDashboard", BroadcastValue() == 508 && !MapNotice.IsVisible && GamePanel.IsVisible);
        ReadMap(512, 65);
        RenderCourseState();
        UpdateLayout();
        Click(QuickApply);
        Check("inlineCorrectOnDashboard", BroadcastValue() == 512 && !MapNotice.IsVisible && GamePanel.IsVisible);
        var reopen = new Services.CourseTrackingService(Path.Combine(App.DataDirectory, "course-tracker.json"));
        Check("inlineCorrectionPersists", JsonSerializer.SerializeToElement(reopen.OverlaySnapshot())
            .GetProperty("EndlessClears").GetInt32() == 512);
        History_Click(this, new RoutedEventArgs());
        _history!.Records.SelectedIndex = 0;
        var memoId = ((PlayHistoryWindow.Row)_history.Records.SelectedItem).Id;
        const string draft = "다시 저장할 메모";
        _history.Memo.Text = draft;
        using (File.Open(trackerPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Game_Click(this, new RoutedEventArgs());
            Check("memoWarningFollowsTab", GamePanel.IsVisible && SaveAlert.IsVisible && SaveAlertText.Text.Contains(Expected("메모", "note")));
            Check("lockedMemoLocalized", SaveAlertText.Text.Contains(Expected("기록 파일을 사용 중", "history file is in use")) &&
                !SaveAlertText.Text.Contains(trackerPath));
            Capture(this, "memo-save-warning");
            var interval = CourseCaptureIntervalInput.Text;
            CourseCaptureIntervalInput.Text = "0";
            Click(RetrySave);
            Check("bothSaveErrorsVisible", SaveAlertText.Text.Contains(Expected("메모", "note")) && SaveAlertText.Text.Contains(Expected("캡처 간격", "capture interval")) &&
                FixSetting.IsVisible && RetrySave.IsVisible && (string)RetrySave.Content == Expected("메모 다시 저장", "Retry note"));
            CourseCaptureIntervalInput.Text = interval;
            Close();
            Check("failedMemoCancelsClose", IsVisible && IsEnabled && !_courseCloseReady &&
                !SaveAlertText.Text.Contains(Expected("캡처 간격", "capture interval")) && SaveAlertText.Text.Contains(Expected("메모", "note")) &&
                _history.Memo.Text == draft && _courseTracking.ReadPlayHistory().Single(run => run.Id == memoId).Note != draft);
        }
        Click(RetrySave);
        Check("memoRetryPersistsOriginalRun", !SaveAlert.IsVisible && new Services.CourseTrackingService(trackerPath)
            .ReadPlayHistory().Single(run => run.Id == memoId).Note == draft);
        File.WriteAllText(reportPath, JsonSerializer.Serialize(new { verifiedAt = DateTimeOffset.Now, checks, errors = Array.Empty<string>() }, new JsonSerializerOptions { WriteIndented = true }));
    }
}
