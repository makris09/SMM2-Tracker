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
                throw new InvalidOperationException(Ui.ApplyFailed +
                    MainWindow.SaveFailureHint(ex, Ui.HistoryFile), ex);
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
            throw new InvalidDataException(Ui.PresetReadFailed);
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
            throw new InvalidOperationException(Ui.PresetSaveFailed +
                MainWindow.SaveFailureHint(ex, Ui.PresetFile), ex);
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
        SavePreset.Content = exists ? Ui.Overwrite : Ui.Save;
        SavePreset.ToolTip = exists
            ? Ui.OverwriteHint
            : Ui.SaveHint;
    }

    private void SetPresetName(string? name)
    {
        _preset = name;
        PresetName.Text = name ?? Ui.NoneSelected;
        PresetName.ToolTip = name;
    }

    internal static string EditorError(Exception error) => error switch
    {
        JsonException or InvalidDataException => Ui.PresetInvalid,
        IOException or UnauthorizedAccessException => MainWindow.SaveFailureHint(error, Ui.PresetFile),
        ArgumentException or InvalidOperationException => error.Message,
        _ => Ui.LayoutError(error.HResult)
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
            PresetRows.Children.Add(ValueLabel(Ui.NoPresets));
        foreach (var (name, preset) in _menuPresets)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var remove = new Button
            {
                Content = "\uE74D", ToolTip = Ui.DeletePreset, VerticalAlignment = VerticalAlignment.Center
            };
            remove.SetResourceReference(StyleProperty, "EditorIcon");
            remove.SetResourceReference(ForegroundProperty, "DangerBrush");
            System.Windows.Automation.AutomationProperties.SetName(remove, Ui.RemovePreset(name));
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
                    Text = applied ? Ui.OnAir : Ui.Editing,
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
            details.Children.Add(ValueLabel($"{preset.Width} × {preset.Height}, {Ui.PresetDetails(preset.Elements.Count)}, {OverlayFonts.Resolve(preset.Font)}"));
            var load = new Button
            {
                Content = details, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 0, 6, 0), Padding = new Thickness(10, 7, 10, 7),
                ToolTip = Ui.Load(name)
            };
            System.Windows.Automation.AutomationProperties.SetName(load, Ui.LoadPreset(name));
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
        MessageBox.Show(Window.GetWindow(this), message, Ui.LayoutPresets, MessageBoxButton.YesNo,
            MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    internal void SaveNamedPreset(string name)
    {
        name = name.Trim();
        if (name.Length is 0 or > 64) throw new ArgumentException(Ui.PresetNameLength);
        CommitInputs();
        var presets = ReadPresets();
        if (presets.ContainsKey(name) && !Confirm(Ui.ConfirmOverwrite(name))) return;
        presets[name] = new((int)Surface.Width, (int)Surface.Height, Elements, _font);
        WritePresets(presets);
        SetPresetName(name);
        if (_current != null) _current = _current with { Preset = name };
        ClosePresets();
        ShowNotice(Ui.SavedPreset(name));
    }

    private void DeletePreset(string name)
    {
        var presets = ReadPresets();
        if (!presets.Remove(name, out var removed)) throw new ArgumentException(Ui.PresetMissing);
        if (!Confirm(Ui.ConfirmDelete(name))) return;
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
        ShowNotice(Ui.DeletedPreset(name), () =>
        {
            var latest = ReadPresets();
            if (!latest.TryAdd(name, removed)) throw new ArgumentException(Ui.PresetExists);
            WritePresets(latest);
            SetPresetName(previous);
            if (_current != null) _current = _current with { Preset = previous };
        });
    }

    internal void LoadNamedPreset(string name)
    {
        CommitInputs();
        if (!ReadPresets().TryGetValue(name, out var preset)) throw new ArgumentException(Ui.PresetMissing);
        CourseTrackingService.ValidateLayout(preset.Elements, preset.Width, preset.Height);
        var before = Signature();
        Restore(preset, name, preset.Elements.LastOrDefault()?.Id);
        ClosePresets();
        Surface.Focus();
        ShowNotice(Ui.LoadedPreset(name), before != Signature() ? UndoLayout : null);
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
