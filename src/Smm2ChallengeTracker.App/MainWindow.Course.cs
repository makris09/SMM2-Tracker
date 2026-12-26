using System.Globalization;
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
            PresetInfo.Text = presets.Count == 0 ? Ui.PresetInfo :
                current == null ? Ui.UnsavedLayout : "";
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
            PresetInfo.Text = Ui.AppliedPreset(name);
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
                CourseActionStatus.Text = Ui.Applied;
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

    private CourseConnectionSettings LoadOptions(out bool invalid)
    {
        invalid = false;
        if (File.Exists(CourseOptionsPath))
        {
            try { return ReadSavedOptions(File.ReadAllText(CourseOptionsPath)); }
            catch (JsonException) { invalid = true; }
        }
        return new CourseConnectionSettings { UseWizul = true };
    }

    private void InitializeCourseTracking(CourseConnectionSettings settings, bool isolated)
    {
        _courseTracking = new CourseTrackingService(Path.Combine(App.DataDirectory, "course-tracker.json"));
        DisplayLanguageInput.SelectedValue = Ui.Normalize(settings.DisplayLanguage);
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
                CourseActionStatus.Text = Ui.HistoryFailed + SaveFailureHint(ex, Ui.HistoryFile);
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
        var message = SaveAlertText.Text + Ui.DiscardChanges;
        return MessageBox.Show(this, message, Ui.SaveFailed, MessageBoxButton.YesNo,
            MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
    }

    private void ShowCourseWindow(bool urls)
    {
        CourseSettingsPanel.Visibility = urls ? Visibility.Collapsed : Visibility.Visible;
        CourseUrlsPanel.Visibility = urls ? Visibility.Visible : Visibility.Collapsed;
        SettingsTitle.Text = urls ? Ui.Overlay : Ui.Settings;
        OpenEditorButton.Visibility = CourseUrlsPanel.Visibility;
        OpenEditorButton.Content = _courseLayoutWindow == null ? Ui.EditLayout : Ui.ContinueLayout;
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
        DisplayLanguageInput.SelectionChanged += (_, _) => ReportOptions();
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
        if (!TrySaveOptions() || before == _storedOptions) return;
        if (before != null && before.DisplayLanguage != _storedOptions?.DisplayLanguage)
            CourseActionStatus.Text = Ui.LanguageSaved;
        else
            CourseActionStatus.Text = CaptureStopIcon.Visibility == Visibility.Visible ? Ui.SavedNext : Ui.Saved;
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
            var hint = invalid?.Message ?? SaveFailureHint(ex, Ui.SettingsFile);
            SetOptionsError(Ui.SettingsFailed + hint, invalid?.Input);
            return false;
        }
    }

    internal static string SaveFailureHint(Exception error, string file)
    {
        // Use the Windows error code, not the system language or a path in the exception message.
        return error switch
        {
            IOException when (error.HResult & 0xffff) is 32 or 33 =>
                Ui.FileLocked(file),
            // Replacing an open destination with File.Move can also return access denied.
            UnauthorizedAccessException => Ui.AccessDenied(file),
            IOException when (error.HResult & 0xffff) is 39 or 112 =>
                Ui.DiskFull,
            DirectoryNotFoundException => Ui.MissingFolder,
            _ => Ui.RetrySaving(error.HResult)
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
        FixSetting.Content = CourseSettingsPanel.IsVisible ? Ui.GoToField : Ui.OpenSettings;
        RetrySave.Visibility = _invalidOption == null || _history?.MemoError != null
            ? Visibility.Visible : Visibility.Collapsed;
        RetrySave.Content = _invalidOption == null ? Ui.Retry : Ui.RetryNote;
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
        CourseActionStatus.Text = CopyText(text, sender == CopyCodeButton ? Ui.CopiedCode : Ui.CopiedUrl);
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
            return Ui.ClipboardError;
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
            System.Windows.Automation.AutomationProperties.SetName(input, label + Ui.EffectSuffix);
            var saved = directions.TryGetProperty(key, out var value) ? value.GetString() : "left";
            foreach (var (direction, caption) in new[] { ("left", Ui.Left),
                ("right", Ui.Right),
                ("up", Ui.Up),
                ("down", Ui.Down),
                ("fade", Ui.Fade), ("none", Ui.NoEffect) })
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
                    CourseActionStatus.Text = Ui.SavedEffect(label);
                }
                catch (Exception ex)
                {
                    CourseActionStatus.Text = Ui.EffectFailed + ex.Message;
                }
            };
            row.Children.Add(input);
            var play = new Button { Content = Ui.Preview, Margin = new Thickness(8, 0, 8, 0), MinHeight = 34 };
            System.Windows.Automation.AutomationProperties.SetName(play, Ui.PreviewEffect(label));
            var sample = new TextBlock
            {
                Text = key switch
                {
                    "course-time" => "00:12:34",
                    "course-code" => "ABC-123-XYZ",
                    "course-deaths" => Ui.SampleDeaths,
                    "course-title" => Ui.SampleTitle,
                    _ => Ui.SampleMaker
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
        DisplayLanguage = Ui.Normalize(DisplayLanguageInput.SelectedValue as string),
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
            CourseActionStatus.Text = Ui.LoadingSources;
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
                ? Ui.SelectSource
                : Ui.NoSources;
        }
        catch (Exception ex)
        {
            CourseActionStatus.Text = connected
                ? Ui.SourceFailed
                : ex.Message;
        }
        finally
        {
            _loadingSources = false;
            RenderCourseState();
        }
    }
    // The editable list offers dot decimals even on systems that use a decimal comma.
    // Group separators would turn the 0.5 preset into five seconds on those systems.
    internal static bool TryInterval(string text, CultureInfo region, out double seconds)
    {
        const NumberStyles style = NumberStyles.Float;
        return (double.TryParse(text, style, region, out seconds) ||
                double.TryParse(text, style, CultureInfo.InvariantCulture, out seconds))
            && seconds is >= 0.1 and <= 10;
    }

    private int ReadCaptureInterval()
    {
        if (!TryInterval(CourseCaptureIntervalInput.Text, CultureInfo.CurrentCulture, out var seconds))
            throw new InvalidOptionException(CourseCaptureIntervalInput, Ui.InvalidInterval);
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
        SidebarAction.Text = expanded ? label
            : _captureChanging ? Ui.Wait
            : CaptureStopIcon.Visibility == Visibility.Visible ? Ui.Stop : Ui.Start;
    }

    private void RenderCapture(bool tracking, bool obsConnected)
    {
        var label = _captureChanging ? (_stoppingCapture ? Ui.Stopping : Ui.Starting) : tracking ? Ui.StopCapture : Ui.StartCapture;
        CaptureLabel.Text = label;
        bool canStop = tracking && !_captureChanging;
        CaptureStopIcon.Visibility = canStop ? Visibility.Visible : Visibility.Collapsed;
        CaptureIcon.Visibility = canStop ? Visibility.Collapsed : Visibility.Visible;
        CaptureIcon.Text = _captureChanging ? "\uE823" : "\uE768";
        UpdateSidebarAction();
        System.Windows.Automation.AutomationProperties.SetName(CourseCaptureButton, label);
        CaptureStatus.Text = _captureChanging ? label + "…" : tracking ? Ui.Capturing : Ui.Idle;
        CaptureStatus.SetResourceReference(TextBlock.ForegroundProperty, tracking ? "SuccessBrush" : "LabelBrush");
        SidebarSource.Text = tracking && _imageCapture ? Ui.ImageMode :
            obsConnected ? Ui.Connected : Ui.WaitingObs;
        CompactCapture.Text = _captureChanging ? Ui.Busy : tracking ? Ui.CompactActive : Ui.CompactIdle;
        SidebarCaptureButton.SetResourceReference(ForegroundProperty, tracking ? "DangerBrush" : "AccentBrush");
        SidebarCaptureButton.ToolTip = $"{label}, {SidebarSource.Text}";
        CourseCaptureButton.IsEnabled = !_captureChanging && !_loadingSources;
        LoadSourcesButton.IsEnabled = !tracking && CourseCaptureButton.IsEnabled;
        LoadSourcesButton.ToolTip = tracking ? Ui.StopBeforeLoad : null;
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
                CourseActionStatus.Text = Ui.StoppedSaved;
                return;
            }

            var options = CourseOptions();
            if (CourseVision.HasTextReader(options) && string.IsNullOrWhiteSpace(options.Languages))
                throw new InvalidOperationException(Ui.NeedLanguages);

            if (string.IsNullOrWhiteSpace(options.ImagePath))
            {
                if (string.IsNullOrWhiteSpace(options.SourceName))
                {
                    ShowCourseWindow(false);
                    CourseActionStatus.Text = CourseSourceInput.HasItems
                        ? Ui.NeedSource
                        : Ui.NeedSources;
                    if (CourseSourceInput.HasItems) CourseSourceInput.Focus();
                    else CourseObsAddress.Focus();
                    return;
                }
                CourseActionStatus.Text = Ui.Connecting;
                await ConnectObsAsync(options.Address);
            }
            SaveCourseOptions(options);
            _imageCapture = !string.IsNullOrWhiteSpace(options.ImagePath);
            await _courseTracking.StartAsync(_courseObs, options);
            CourseActionStatus.Text = options.UseWizul || CourseVision.HasTextReader(options)
                ? ""
                : Ui.IdsOnly;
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
                throw new InvalidOperationException(Ui.InvalidCount);
            _courseTracking.SetEndlessClears(value);
            CourseClearsInput.Clear();
            CourseActionStatus.Text = Ui.CountChanged(value);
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
                CourseActionStatus.Text = Ui.MapChanged;
            }
            else if (accept)
            {
                CourseClearsInput.Clear();
                CourseActionStatus.Text = Ui.CountAccepted(candidate);
            }
            else
            {
                CourseActionStatus.Text = Ui.CountKept;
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
            Filter = Ui.ImageFilter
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
                throw new InvalidOperationException(Ui.NoRun);

            var code = course.GetProperty("Code").GetString()!;
            var title = CourseCorrectTitle.Text.Trim();
            var creator = CourseCorrectCreator.Text.Trim();
            _courseTracking.CorrectCurrent(new CourseInfo(code, title, creator, "", null));
            CourseCorrectTitle.Clear();
            CourseCorrectCreator.Clear();
            CourseActionStatus.Text = Ui.CourseSaved;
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
            CourseOverlayLinks.ItemsSource = new[] { new { Label = Ui.Combined, Url = $"{baseUrl}/course-combined.html" } };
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
        var livesText = lives.ValueKind == JsonValueKind.Null ? Ui.Unknown : lives.GetInt32().ToString();
        var clearsText = data.GetProperty("EndlessClearsKnown").GetBoolean() ? data.GetProperty("EndlessClears").GetInt32().ToString() : Ui.Unknown;
        var pending = data.GetProperty("ClearOcrPending").GetBoolean();
        var phase = endless ? Ui.EndlessActive : Ui.EndlessIdle;
        var source = data.GetProperty("EndlessClearsSource").GetString();
        var confirmed = clearsText == Ui.Unknown ? Ui.UnknownClears : $"{Ui.Clears(clearsText)} ({Ui.CountSource(source)})";
        CourseClearsStatus.Text = $"{phase}, {Ui.Lives} {livesText}, {confirmed}";
        if (endless && pending)
            CourseClearsStatus.Text += Ui.AwaitMap;
        OverlayFontLabel.Text = data.GetProperty("OverlayFont").GetString();
        OverlayResolution.Text = $"{data.GetProperty("OverlayWidth")} × {data.GetProperty("OverlayHeight")} px";
        var course = data.GetProperty("Course");
        var active = course.ValueKind == JsonValueKind.Object && data.GetProperty("IsCourseActive").GetBoolean();
        var readingNames = active && course.TryGetProperty("NamesPending", out var reading) && reading.GetBoolean();
        CourseLiveTitle.Text = active ? course.GetProperty("Title").GetString() : Ui.AwaitCourse;
        if (string.IsNullOrWhiteSpace(CourseLiveTitle.Text))
            CourseLiveTitle.Text = readingNames ? Ui.TitlePending : Ui.TitleUnknown;
        CourseLiveTitle.ToolTip = CourseLiveTitle.Text;
        CourseMode.Text = endless ? Ui.Endless : active ? Ui.ModeName(course.GetProperty("Mode").GetString()) : "";
        CourseMode.Visibility = string.IsNullOrEmpty(CourseMode.Text) ? Visibility.Collapsed : Visibility.Visible;
        CourseLives.Text = livesText;
        CourseClears.Text = clearsText == Ui.Unknown ? clearsText : Ui.ClearNumber(clearsText);
        LivesStat.Visibility = ClearsStat.Visibility = endless ? Visibility.Visible : Visibility.Collapsed;
        RenderMapReview(_courseTracking.MapReview());

        var code = active ? course.GetProperty("Code").GetString() : null;
        CourseCode.Text = !active ? "" : string.IsNullOrWhiteSpace(code) ? Ui.UnknownId : code;
        CopyCodeButton.Visibility = string.IsNullOrWhiteSpace(code) ? Visibility.Collapsed : Visibility.Visible;
        var creator = active ? course.GetProperty("Creator").GetString() : null;
        CourseCreator.Text = !active ? Ui.DashboardHint
            : !string.IsNullOrWhiteSpace(creator) ? Ui.CreatorPrefix + creator
            : readingNames ? Ui.MakerPending : Ui.MakerUnknown;
        CourseCreator.Margin = new Thickness(active || endless ? 16 : 0, 0, 0, 0);
        CourseCreator.ToolTip = active ? CourseCreator.Text : null;
        CourseTime.Text = active ? CourseRun.FormatPlayTime(course.GetProperty("ElapsedSeconds").GetDouble()) : "00:00:00";
        CourseAttempt.Text = active ? course.GetProperty("Attempt").GetInt32().ToString() : "";
        CourseDeaths.Text = active ? course.GetProperty("Deaths").GetInt32().ToString() : "0";
        // The last numbers stay after capture stops mid-map. A pause in the game keeps capturing.
        var stopped = active && !tracking;
        StoppedText.Text = stopped ? Ui.Stopped : "";
        StoppedNotice.Visibility = stopped ? Visibility.Visible : Visibility.Hidden;
        CourseTime.Opacity = DeathsValue.Opacity = !active ? .4 : stopped ? .6 : 1;
        if (stopped && !_captureChanging)
        {
            CaptureStatus.Text = Ui.StoppedStatus;
            CaptureStatus.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
            CompactCapture.Text = Ui.CompactStopped;
        }
        AttemptStat.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        var detected = DescribeSignal(data.GetProperty("Detected").GetString());
        var interval = data.GetProperty("IntervalMs").GetInt32() / 1000.0;
        var signal = detected == "" || detected == Ui.Playing ? "" : "\n" + detected;
        CourseLiveHealth.Text = tracking
            ? $"{data.GetProperty("Source").GetString()}, {Ui.Every(interval)}{signal}\n{data.GetProperty("Error").GetString()}".TrimEnd()
            : CourseImageInput.Text.Trim().Length > 0 ? Ui.ImageWarning
            : CourseSourceInput.Text.Trim().Length > 0 ? Ui.SourceName(CourseSourceInput.Text)
            : Ui.SourcePrompt;
        var livesNotice = data.GetProperty("ClearOcrError").GetString();
        if (tracking && endless && !string.IsNullOrEmpty(livesNotice))
            CourseLiveHealth.Text += "\n" + livesNotice;
        if (tracking && !string.IsNullOrEmpty(_courseTracking.TextNotice))
            CourseLiveHealth.Text += "\n" + _courseTracking.TextNotice;

        var captureError = data.GetProperty("Error").GetString();
        if (!tracking && !_captureChanging && !string.IsNullOrWhiteSpace(captureError))
        {
            CaptureStatus.Text = Ui.CaptureError;
            CaptureStatus.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
            CompactCapture.Text = Ui.Error;
            SidebarCaptureButton.ToolTip = captureError + Ui.RestartCapture;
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
                status = Ui.Cleared;
            else
                status = CourseRun.ResultLabel(status);

            if (string.IsNullOrWhiteSpace(title))
                title = row.TryGetProperty("NamesPending", out var busy) && busy.GetBoolean() ? Ui.TitlePending : Ui.TitleUnknown;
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
            return new EndlessChange($"{at:MM/dd HH:mm:ss}", lives == "" ? "—" : lives, clears == "" ? "—" : clears, Ui.CountSource(source));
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
        KeepMapButton.Content = CourseClears.Text == Ui.Unknown ? Ui.KeepCount : Ui.Keep(CourseClears.Text);
        ApplyMapButton.Content = Ui.Correct(review.Suggestion);
    }

    private static string DescribeSignal(string? detected) => detected switch
    {
        "Unknown" => Ui.Checking,
        "Playing" => Ui.Playing,
        "Start" => Ui.CourseStart,
        "HudRestart" or "Restart" => Ui.Restart,
        "PlayAgain" => Ui.PlayAgain,
        "Exit" => Ui.ExitCourse,
        "Clear" => Ui.Cleared,
        "EndlessMap" => Ui.EndlessMap,
        "Death" => Ui.DeathMarker,
        "MainMenu" => Ui.MainMenu,
        "EndlessLobby" => Ui.EndlessLobby,
        "Suspend" => Ui.Suspend,
        "PauseMenu" => Ui.Paused,
        "Fade" => Ui.Transition,
        _ => detected ?? ""
    };
}
