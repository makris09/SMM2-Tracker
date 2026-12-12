using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Smm2ChallengeTracker.App;

public partial class MainWindow
{
    // Runs only with --course-ui-test and an explicit isolated --data-dir.
    internal async Task VerifyCourseWindowsAsync(string reportPath)
    {
        var checks = new Dictionary<string, bool>();
        _courseTracking.SetOverlayLayout([]); // This mode always uses an explicit isolated data directory.
        void Check(string name, bool result)
        { checks[name] = result; if (!result) throw new InvalidOperationException(name); }
        var directory = Path.GetDirectoryName(Path.GetFullPath(reportPath))!;
        Directory.CreateDirectory(directory);
        void Capture(Window window, string name)
        {
            window.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(window);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(directory, name + ".png")); encoder.Save(file);
        }
        RenderCourseState(); UpdateLayout();
        Check("dashboardRegions", Grid.GetColumnSpan(CourseCard) == 3 && Grid.GetRow(RecentPanel) == 2 && CourseHistoryList.Columns.Count == 5);
        Check("settingsAndUrlsHiddenFromTab", !CourseSettingsPanel.IsVisible && !CourseUrlsPanel.IsVisible);
        Check("captureAndHistoryNavigation", HistoryButton.IsVisible && CourseCaptureButton.IsVisible);
        History_Click(this, new RoutedEventArgs());
        Check("historyInMainWindow", Window.GetWindow(_history) == this && _history!.Records.Columns.Count == 9);
        var fixturePath = Path.Combine(App.DataDirectory, "history-ui-fixture.json");
        var sample = new Models.CourseTrackingData();
        for (int i = 1; i <= 15; i++)
            sample.Runs.Add(new Models.CourseRun { Code = i == 1 || i == 15 ? "123-456-789" : "987-654-321",
                Title = "맵 " + i, Creator = "제작자", Mode = i == 1 ? "어마챌" : "일반", StartedAt = DateTimeOffset.UtcNow.AddDays(i),
                Attempt = i, ElapsedSeconds = i * 10000, Deaths = i });
        var at = DateTimeOffset.Now;
        sample.EndlessHistory.Add(new(at.AddHours(-1), 15, 0, "OCR", null));
        sample.EndlessHistory.Add(new(at.AddMinutes(-5), 15, 1, "OCR", null));
        sample.EndlessHistory.Add(new(at, 14, 2, "OCR", null));
        File.WriteAllText(fixturePath, JsonSerializer.Serialize(sample));
        var service = new Services.CourseTrackingService(fixturePath);
        var history = new PlayHistoryWindow(service);
        HistoryHost.Content = history; UpdateLayout();
        Check("latestFirstTen", history.Records.Items.Count == 10 && ((PlayHistoryWindow.Row)history.Records.Items[0]).Attempt == 15);
        history.Next_Click(this, new RoutedEventArgs());
        Check("lastPageFive", history.Records.Items.Count == 5 && ((PlayHistoryWindow.Row)history.Records.Items[0]).Attempt == 5);
        history.Records.SelectedIndex = 0; history.Memo.Text = "저장 테스트"; history.SaveMemo_Click(this, new RoutedEventArgs());
        Check("notePersistsOnOneRun", new Services.CourseTrackingService(fixturePath).ReadPlayHistory().Single(x => x.Note == "저장 테스트").Attempt == 5);
        history.Query.Text = "어마챌";
        Check("legacyModeSearch", history.Records.Items.Count == 1);
        history.Query.Text = "123456789";
        Check("compactCodeSearch", history.Records.Items.Count == 2);
        history.Query.Text = "없는 제작자";
        Check("emptyHistoryResult", history.Empty.IsVisible);
        history.Query.Clear();
        Capture(this, "play-history"); HistoryHost.Content = _history;
        Graph_Click(this, new RoutedEventArgs());
        var graph = new EndlessGraph(service); GraphHost.Content = graph;
        Check("graphMigratesOnlyLifeChanges", service.ReadLifePoints().Count == 2);
        graph.RangeMode.SelectedIndex = 1; graph.Low.Text = "1"; graph.High.Text = "2"; graph.Refresh();
        Check("graphClearRange", graph.Summary.Text.Contains("1건"));
        graph.High.Text = "1"; graph.Refresh();
        Check("graphCarriesLifeAcrossClearBoundary", graph.Summary.Text.Contains("0건") && graph.Empty.Visibility == Visibility.Collapsed);
        graph.RangeMode.SelectedIndex = 0; graph.From.SelectedDate = DateTime.Today.AddDays(1); graph.Until.SelectedDate = DateTime.Today.AddDays(2); graph.Refresh();
        Check("graphPeriodFilter", graph.Summary.Text.Contains("0건"));
        graph.From.SelectedDate = DateTime.Today.AddDays(-1); graph.Refresh(); Capture(this, "endless-graph");
        GraphHost.Content = _graph;
        Game_Click(this,new RoutedEventArgs()); UpdateLayout();
        Check("captureToggleStartsInStartState", CaptureLabel.Text == "캡처 시작" && CaptureIcon.Text == "\uE768" && CaptureStatus.Text.Contains("대기"));
        Capture(this, "tracking-tab");
        var preview = System.Text.Json.Nodes.JsonNode.Parse(JsonSerializer.Serialize(_courseTracking.Snapshot()))!;
        var previewRun = new Models.CourseRun { Code = "ABC-123-XYZ", Title = "구름 위의 산책", Creator = "하늘별", Mode = "일반", Attempt = 2, Deaths = 3, ElapsedSeconds = 754 };
        preview["Course"] = JsonSerializer.SerializeToNode(previewRun);
        preview["RecentRuns"] = JsonSerializer.SerializeToNode(new[] { previewRun, new Models.CourseRun { Code = "123-456-789", Title = "시계탑의 비밀", Attempt = 1, Deaths = 2, ElapsedSeconds = 472, ClearedAt = DateTimeOffset.Now } });
        preview["Tracking"] = true; preview["IsCourseActive"] = true;
        preview["Source"] = "캡처보드"; preview["Detected"] = "플레이 중";
        RenderDashboard(JsonSerializer.SerializeToElement(preview));
        Check("activeDashboardFields", CourseLiveTitle.Text == previewRun.Title && CourseCode.Text == previewRun.Code &&
            CourseCreator.Text.Contains(previewRun.Creator) && CourseTime.Text == "00:12:34" && CourseAttempt.Text == "2회차" && CourseDeaths.Text == "3회" &&
            CourseHistoryList.Items.Count == 2 && CaptureLabel.Text == "캡처 중지");
        Capture(this, "tracking-dashboard-active");
        preview["Tracking"] = false; preview["Error"] = "영상 소스 연결 끊김";
        RenderDashboard(JsonSerializer.SerializeToElement(preview));
        Check("stoppedCaptureKeepsError", CaptureStatus.Text.Contains("오류") && CourseLiveHealth.Text == "영상 소스 연결 끊김");
        RenderCourseState();
        ShowCourseWindow(false); UpdateLayout();
        Check("settingsInMainWindow", Window.GetWindow(CourseObsAddress) == this && CourseObsAddress.IsVisible);
        CourseObsPassword.Password = "isolated-test";
        CourseCaptureIntervalInput.Text = "1.25";
        Check("captureIntervalAcceptsCustomSeconds", CourseOptions().CaptureIntervalMs == 1250);
        SaveCourseOptions(CourseOptions());
        Check("captureIntervalPersists", JsonSerializer.Deserialize<Models.CourseConnectionSettings>(File.ReadAllText(CourseOptionsPath))!.CaptureIntervalMs == 1250);
        var blankPath = Path.Combine(directory, "capture-test.png");
        var savedAddress = CourseObsAddress.Text;
        var savedSource = CourseSourceInput.Text;
        CourseImageInput.Text = "";
        CourseSourceInput.Text = "verification-capture";
        CourseObsAddress.Text = "invalid-obs-address";
        CourseCapture_Click(this, new RoutedEventArgs());
        for (var i = 0; i < 200 && _captureChanging; i++) await Task.Delay(50);
        Check("captureStartAutomaticallyAttemptsObsConnection",
            CourseActionStatus.Text.Contains("ws://127.0.0.1:4455") &&
            !JsonSerializer.SerializeToElement(_courseTracking.Snapshot()).GetProperty("Tracking").GetBoolean() &&
            CourseCaptureButton.IsEnabled && !_captureChanging);
        CourseObsAddress.Text = savedAddress;
        CourseSourceInput.Text = savedSource;
        Check("captureStartConnectsAndReceivesObsFrameWithoutSettingsConnect",
            await Services.ObsProtocolVerification.RunAsync(async address =>
            {
                CourseObsAddress.Text = address;
                CourseObsPassword.Password = "test-password";
                CourseSourceInput.Text = "Capture";
                CourseCapture_Click(this, new RoutedEventArgs());
                for (var i = 0; i < 160; i++)
                {
                    await Task.Delay(50);
                    var current = JsonSerializer.SerializeToElement(_courseTracking.Snapshot());
                    if (!_captureChanging && current.GetProperty("LastFrameAt").ValueKind != JsonValueKind.Null)
                        break;
                }
                var snapshot = JsonSerializer.SerializeToElement(_courseTracking.Snapshot());
                var received = snapshot.GetProperty("Tracking").GetBoolean() &&
                    snapshot.GetProperty("LastFrameAt").ValueKind != JsonValueKind.Null;
                await _courseTracking.StopAsync();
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
        Check("captureButtonTogglesToStop", CaptureLabel.Text == "캡처 중지" && CaptureIcon.Text == "\uE71A" && CaptureStatus.Text.Contains("캡처 중") && JsonSerializer.SerializeToElement(_courseTracking.Snapshot()).GetProperty("IntervalMs").GetInt32() == 100);
        CourseCapture_Click(this, new RoutedEventArgs());
        for (var i = 0; i < 40 && _captureChanging; i++) await Task.Delay(50);
        RenderCourseState();
        Check("captureButtonStopsAndReturnsToStart", CaptureLabel.Text == "캡처 시작" && CaptureIcon.Text == "\uE768" && CaptureStatus.Text.Contains("대기") && !JsonSerializer.SerializeToElement(_courseTracking.Snapshot()).GetProperty("Tracking").GetBoolean());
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
        Capture(this, "overlay-urls");
        Game_Click(this, new RoutedEventArgs()); ShowCourseWindow(true);
        Check("urlsReopenPreservesDirection", choice.SelectedIndex == 1);
        Game_Click(this, new RoutedEventArgs());
        CourseLayout_Click(this, new RoutedEventArgs());
        var editor = _courseLayoutWindow!;
        Check("editorUsesNotoBold", new Typeface(new FontFamily(new Uri("pack://application:,,,/"), "./Assets/#Noto Sans KR"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal).TryGetGlyphTypeface(out var face) && face.FamilyNames.Values.Any(name => name.StartsWith("Noto Sans KR")) && face.Weight == FontWeights.Bold && "50클회차".All(c => face.CharacterToGlyphMap.ContainsKey(c)));
        editor.AddElement("course-deaths");
        editor.SetFields(120, 220, 600, 180, 72);
        var deathId = editor.Elements.Last().Id;
        editor.AddElement("course-code");
        editor.SetFields(600, 50, 1200, 180, 64);
        var codeId = editor.Elements.Last().Id;
        editor.FontInput.Text = "80";
        editor.SelectElement(deathId);
        Check("unappliedFontInputSurvivesSelectionChange", editor.Elements.Single(x => x.Id == codeId).FontPoints == 80);
        editor.FontInput.Text = "잘못된 입력";
        Check("invalidInputBlocksSameElementDragSelection", !editor.SelectElement(deathId) && editor.FontInput.Text == "잘못된 입력");
        editor.FontInput.Text = "72";
        editor.SetResolution(1280, 720);
        Check("editorCanvasUsesConfiguredResolution", editor.Surface.Width == 1280 && editor.Surface.Height == 720);
        editor.AutoSizeSelected(); editor.CenterSelected();
        var sized = editor.Elements.Single(x => x.Id == deathId);
        Check("autoSizeShrinksBoxAndCenterFlagSet", sized.AutoSize && sized.Center && sized.Width < 600 && sized.Height < 180);
        editor.UpdateLayout(); Capture(this, "combined-layout-editor");
        editor.SelectElement(codeId);
        editor.SetFields(100, 100, 260, 90, 80);
        editor.FitFontSelected();
        var fitted = editor.Elements.Single(x => x.Id == codeId);
        Check("fitFontKeepsBoxAndShrinksText", fitted.Width == 260 && fitted.Height == 90 && fitted.FontPoints < 80 && fitted.FontPoints > 1);
        editor.AutoSizeSelected();
        editor.SetFields(1280 - fitted.Width, 720 - fitted.Height, fitted.Width, fitted.Height, fitted.FontPoints);
        Check("fittedBoxCanTouchBottomRight", fitted.X + fitted.Width == 1280 && fitted.Y + fitted.Height == 720);
        editor.ApplyAndClose();
        Check("applyClosesAndSavesCanvasResolution", !editor.IsVisible && JsonSerializer.SerializeToElement(_courseTracking.Snapshot()).GetProperty("OverlayWidth").GetInt32() == 1280);
        var layout = JsonSerializer.SerializeToElement(_courseTracking.Snapshot()).GetProperty("OverlayLayout");
        Check("layoutAddsPlacesSizesAndSaves", layout.EnumerateArray().Any(x => x.GetProperty("Id").GetString() == deathId && x.GetProperty("X").GetDouble() == 120 && x.GetProperty("Y").GetDouble() == 220 && x.GetProperty("FontPoints").GetDouble() == 72));
        CourseLayout_Click(this, new RoutedEventArgs()); editor = _courseLayoutWindow!;
        Check("layoutRestoresOnReopen", editor.Elements.Any(x => x.Id == deathId && x.X == 120 && x.FontPoints == 72));
        var presetName = "검증-" + Guid.NewGuid().ToString("N");
        editor.SaveNamedPreset(presetName);
        editor.SelectElement(deathId); editor.RemoveSelected(); editor.SetResolution(1920, 1080);
        editor.LoadNamedPreset(presetName);
        Check("presetRestoresResolutionAndElementSettings", editor.Surface.Width == 1280 && editor.Surface.Height == 720 &&
            editor.Elements.Any(x => x.Id == deathId && x.X == 120 && x.FontPoints == 72 && x.AutoSize && x.Center));
        editor.SelectElement(deathId); editor.RemoveSelected(); editor.ApplyAndClose();
        Check("layoutRemovesElement", !JsonSerializer.SerializeToElement(_courseTracking.Snapshot()).GetProperty("OverlayLayout").EnumerateArray().Any(x => x.GetProperty("Id").GetString() == deathId));

        Game_Click(this, new RoutedEventArgs());
        QuickPresets.SelectedItem = presetName;
        Check("compactCaptureAndPresetSelector", CourseCaptureButton.Height == 52 && ApplyQuickPreset.IsEnabled);
        ApplyQuickPreset_Click(this, new RoutedEventArgs());
        var applied = JsonSerializer.SerializeToElement(_courseTracking.Snapshot());
        Check("quickPresetApplies", applied.GetProperty("OverlayWidth").GetInt32() == 1280 &&
            applied.GetProperty("OverlayLayout").EnumerateArray().Any(x => x.GetProperty("Id").GetString() == deathId) && PresetInfo.Text.Contains(presetName));
        File.WriteAllText(reportPath, JsonSerializer.Serialize(new { verifiedAt = DateTimeOffset.Now, checks, errors = Array.Empty<string>() }, new JsonSerializerOptions { WriteIndented = true }));
    }
}
