using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Smm2ChallengeTracker.App.Models;
using Smm2ChallengeTracker.App.Services;

namespace Smm2ChallengeTracker.App;

internal sealed partial class CourseLayoutWindow
{
    internal sealed record LayoutPreset(int Width, int Height, List<CourseOverlayElement> Elements,
        string Font = OverlayFonts.NotoSansKR)
    {
        internal static LayoutPreset FromSnapshot(JsonElement state) => new(
            state.GetProperty("OverlayWidth").GetInt32(),
            state.GetProperty("OverlayHeight").GetInt32(),
            state.GetProperty("OverlayLayout").Deserialize<List<CourseOverlayElement>>() ?? [],
            OverlayFonts.Resolve(state.GetProperty("OverlayFont").GetString()));

        // Compare the normalized font for both old presets and the current layout.
        internal string Signature() => JsonSerializer.Serialize(this with { Font = OverlayFonts.Resolve(Font) });

        internal static string? FindName(SortedDictionary<string, LayoutPreset> presets, string signature) =>
            presets.FirstOrDefault(pair => pair.Value.Signature() == signature).Key;

        internal void ApplyTo(CourseTrackingService service)
        {
            try { service.SetOverlayLayout(Elements, Width, Height, Font); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new InvalidOperationException("배치를 적용하지 못했습니다. " +
                    MainWindow.SaveFailureHint(ex, "기록 파일"), ex);
            }
        }
    }

    private static string PresetPath => Path.Combine(App.DataDirectory, "overlay-presets.json");
    private readonly DispatcherTimer _messageTimer = new() { Interval = TimeSpan.FromSeconds(6) };
    private Action? _undo;
    private string? _preset;
    private SortedDictionary<string, LayoutPreset> _menuPresets = new();

    internal static SortedDictionary<string, LayoutPreset> ReadPresets()
    {
        if (!File.Exists(PresetPath)) return new();
        var presets = JsonSerializer.Deserialize<SortedDictionary<string, LayoutPreset>>(File.ReadAllText(PresetPath));
        if (presets == null || presets.Values.Any(p => p?.Elements == null))
            throw new InvalidDataException("프리셋 파일을 읽지 못했습니다.");
        return presets;
    }

    private static void WritePresets(SortedDictionary<string, LayoutPreset> presets)
    {
        try
        {
            Directory.CreateDirectory(App.DataDirectory);
            File.WriteAllText(PresetPath + ".tmp", JsonSerializer.Serialize(presets));
            File.Move(PresetPath + ".tmp", PresetPath, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException("프리셋을 저장하지 못했습니다.\n" +
                MainWindow.SaveFailureHint(ex, "프리셋 파일"), ex);
        }
    }

    private void BindPresets()
    {
        PresetButton.Click += (_, _) =>
        {
            if (PresetLayer.IsVisible) ClosePresets();
            else TryEdit(OpenPresets);
        };
        PresetLayer.MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource == PresetLayer) ClosePresets();
        };
        NewPresetName.TextChanged += (_, _) =>
        {
            UpdateSaveAction();
            PresetError.Visibility = Visibility.Collapsed;
        };
        SavePreset.Click += (_, _) => TryPreset(() => SaveNamedPreset(NewPresetName.Text));
        NewPresetName.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            TryPreset(() => SaveNamedPreset(NewPresetName.Text));
        };
        _messageTimer.Tick += (_, _) => HideNotice();
        UndoButton.Click += (_, _) => TryEdit(Undo);
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) return;
            ClosePresets();
            ShowTiles(false);
        };
        Unloaded += (_, _) => HideNotice();
    }

    private void UpdateSaveAction()
    {
        var exists = _menuPresets.ContainsKey(NewPresetName.Text.Trim());
        SavePreset.Content = exists ? "덮어쓰기" : "저장";
        SavePreset.ToolTip = exists
            ? "확인 후 같은 이름의 프리셋을 바꿉니다. 방송 배치는 바뀌지 않습니다."
            : "새 프리셋으로 저장합니다. 방송 배치는 바뀌지 않습니다.";
    }

    private void SetPresetName(string? name)
    {
        _preset = name;
        PresetName.Text = name ?? "선택 안 함";
        PresetName.ToolTip = name;
    }

    internal static string EditorError(Exception error) => error switch
    {
        JsonException or InvalidDataException => "프리셋 파일을 읽지 못했습니다. 파일 형식을 확인해 주세요.",
        IOException or UnauthorizedAccessException => MainWindow.SaveFailureHint(error, "프리셋 파일"),
        ArgumentException or InvalidOperationException => error.Message,
        _ => $"배치를 처리하지 못했습니다. (오류 코드 0x{error.HResult:X8})"
    };

    private void FindCurrentPreset()
    {
        try { SetPresetName(LayoutPreset.FindName(ReadPresets(), _publishedLayout)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            ShowNotice(EditorError(ex));
        }
    }

    private void OpenPresets()
    {
        CommitInputs();
        ShowTiles(false);
        _menuPresets = ReadPresets();
        PresetRows.Children.Clear();
        if (_menuPresets.Count == 0)
            PresetRows.Children.Add(ValueLabel("저장한 프리셋이 없습니다."));
        foreach (var (name, preset) in _menuPresets)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var remove = new Button
            {
                Content = "\uE74D", ToolTip = "프리셋 삭제", VerticalAlignment = VerticalAlignment.Center
            };
            remove.SetResourceReference(StyleProperty, "EditorIcon");
            remove.SetResourceReference(ForegroundProperty, "DangerBrush");
            System.Windows.Automation.AutomationProperties.SetName(remove, name + " 프리셋 삭제");
            remove.Click += (_, _) => TryPreset(() => DeletePreset(name));
            DockPanel.SetDock(remove, Dock.Right);
            row.Children.Add(remove);
            var details = new StackPanel();
            var header = new DockPanel();
            var applied = preset.Signature() == _publishedLayout;
            if (applied || name == _preset)
            {
                var state = new TextBlock
                {
                    Text = applied ? "적용 중" : "편집 중",
                    FontSize = 12,
                    Margin = new Thickness(6, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                state.SetResourceReference(ForegroundProperty, applied ? "SuccessBrush" : "LabelBrush");
                DockPanel.SetDock(state, Dock.Right);
                header.Children.Add(state);
            }
            header.Children.Add(new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis });
            details.Children.Add(header);
            details.Children.Add(ValueLabel($"{preset.Width} × {preset.Height}, 요소 {preset.Elements.Count}개, {OverlayFonts.Resolve(preset.Font)}"));
            var load = new Button
            {
                Content = details, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 0, 6, 0), Padding = new Thickness(10, 7, 10, 7),
                ToolTip = name + " 불러오기"
            };
            System.Windows.Automation.AutomationProperties.SetName(load, name + " 프리셋 불러오기");
            load.Click += (_, _) => TryPreset(() => LoadNamedPreset(name));
            row.Children.Add(load);
            PresetRows.Children.Add(row);
        }
        NewPresetName.Text = _preset ?? "";
        UpdateSaveAction();
        PresetLayer.Visibility = Visibility.Visible;
        NewPresetName.Focus();
        NewPresetName.SelectAll();
    }

    private void ClosePresets()
    {
        PresetLayer.Visibility = Visibility.Collapsed;
        PresetError.Visibility = Visibility.Collapsed;
    }

    private void TryPreset(Action action)
    {
        try { action(); }
        catch (Exception ex)
        {
            PresetError.Text = EditorError(ex);
            PresetError.Visibility = Visibility.Visible;
        }
    }

    private bool Confirm(string message) =>
        MessageBox.Show(Window.GetWindow(this), message, "배치 프리셋", MessageBoxButton.YesNo,
            MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    internal void SaveNamedPreset(string name)
    {
        name = name.Trim();
        if (name.Length is 0 or > 64) throw new ArgumentException("프리셋 이름을 1~64자로 입력하세요.");
        CommitInputs();
        var presets = ReadPresets();
        if (presets.ContainsKey(name) && !Confirm($"‘{name}’ 프리셋을 덮어쓸까요?")) return;
        presets[name] = new((int)Surface.Width, (int)Surface.Height, Elements, _font);
        WritePresets(presets);
        SetPresetName(name);
        if (_current != null) _current = _current with { Preset = name };
        ClosePresets();
        ShowNotice($"‘{name}’ 프리셋을 저장했습니다.");
    }

    private void DeletePreset(string name)
    {
        var presets = ReadPresets();
        if (!presets.Remove(name, out var removed)) throw new ArgumentException("프리셋을 찾지 못했습니다.");
        if (!Confirm($"‘{name}’ 프리셋을 삭제할까요? 사용 중인 배치는 유지됩니다.")) return;
        WritePresets(presets);
        var previous = _preset;
        if (previous == name)
        {
            SetPresetName(null);
            if (_current != null) _current = _current with { Preset = null };
        }
        for (var i = 0; i < _history.Count; i++)
            if (_history[i].Preset == name) _history[i] = _history[i] with { Preset = null };
        ClosePresets();
        ShowNotice($"‘{name}’ 프리셋을 삭제했습니다.", () =>
        {
            var latest = ReadPresets();
            if (!latest.TryAdd(name, removed)) throw new ArgumentException("같은 이름의 프리셋이 있습니다.");
            WritePresets(latest);
            SetPresetName(previous);
            if (_current != null) _current = _current with { Preset = previous };
        });
    }

    internal void LoadNamedPreset(string name)
    {
        CommitInputs();
        if (!ReadPresets().TryGetValue(name, out var preset)) throw new ArgumentException("프리셋을 찾지 못했습니다.");
        CourseTrackingService.ValidateLayout(preset.Elements, preset.Width, preset.Height);
        var before = Signature();
        Restore(preset, name, preset.Elements.LastOrDefault()?.Id);
        ClosePresets();
        Surface.Focus();
        ShowNotice($"‘{name}’ 프리셋을 불러왔습니다.", before != Signature() ? UndoLayout : null);
    }

    private void Restore(LayoutPreset preset, string? name, string? selected)
    {
        _font = OverlayFonts.Resolve(preset.Font);
        FontChoice.SelectedItem = _font;
        Elements.Clear();
        Elements.AddRange(preset.Elements);
        _selected = selected;
        SetPresetName(name);
        SetCanvasSize(preset.Width, preset.Height);
        Render();
    }

    private void ShowNotice(string message, Action? undo = null)
    {
        _messageTimer.Stop();
        _undo = undo;
        Notice.Text = message;
        Toast.Visibility = Visibility.Visible;
        UndoButton.Visibility = undo == null ? Visibility.Collapsed : Visibility.Visible;
        RefreshUndo();
        _messageTimer.Start();
    }

    private void HideNotice()
    {
        _messageTimer.Stop();
        Toast.Visibility = Visibility.Collapsed;
        _undo = null;
        RefreshUndo();
    }
}
