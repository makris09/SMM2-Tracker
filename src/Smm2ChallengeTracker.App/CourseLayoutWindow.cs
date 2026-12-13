using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Smm2ChallengeTracker.App.Models;
using Smm2ChallengeTracker.App.Services;

namespace Smm2ChallengeTracker.App;

internal sealed partial class CourseLayoutWindow : UserControl
{
    private readonly CourseTrackingService _service;
    private readonly Dictionary<string, TextBox> _fields;
    private readonly Dictionary<string, TextBlock> _badges = new();
    private readonly JsonElement _preview;
    private string _font;
    private string _saved = "";
    private readonly string _publishedLayout;
    private string? _selected;
    private bool _filling;
    private bool _selecting;
    private bool _fieldsPending;
    private bool _resolutionPending;
    private bool _compact;

    internal readonly List<CourseOverlayElement> Elements;
    internal event Action? Applied;
    internal event Action? BackRequested;
    private CourseOverlayElement? Selection => Elements.FirstOrDefault(x => x.Id == _selected);

    internal CourseLayoutWindow(CourseTrackingService service)
    {
        InitializeComponent();
        _service = service;
        _preview = JsonSerializer.SerializeToElement(service.OverlaySnapshot());
        Elements = _preview.GetProperty("OverlayLayout").Deserialize<List<CourseOverlayElement>>() ?? [];
        _selected = Elements.LastOrDefault()?.Id;
        _font = OverlayFonts.Resolve(_preview.GetProperty("OverlayFont").GetString());
        FontChoice.ItemsSource = new[] { OverlayFonts.NotoSansKR, OverlayFonts.Pretendard };
        FontChoice.SelectedItem = _font;
        FontChoice.SelectionChanged += ChangeFont;
        PreviewNote.Text = _preview.GetProperty("IsCourseActive").GetBoolean() ? "현재 게임 미리보기" : "예시 미리보기";
        PreviewNote.ToolTip = "편집기를 열 때의 값입니다. 비어 있는 항목에는 예시가 표시됩니다.";

        _fields = new()
        {
            ["X"] = PositionX, ["Y"] = PositionY, ["Width"] = BoxWidth,
            ["Height"] = BoxHeight, ["FontPoints"] = FontInput
        };
        SetCanvasSize(_preview.GetProperty("OverlayWidth").GetInt32(), _preview.GetProperty("OverlayHeight").GetInt32());
        foreach (var field in _fields.Values) BindNumber(field, false);
        BindNumber(ResolutionWidth, true);
        BindNumber(ResolutionHeight, true);
        BackButton.Click += (_, _) => BackRequested?.Invoke();
        ApplyButton.Click += (_, _) => TryEdit(ApplyAndClose);
        MoveUp.Click += (_, _) => TryEdit(() => MoveSelected(1));
        MoveDown.Click += (_, _) => TryEdit(() => MoveSelected(-1));
        RemoveButton.Click += (_, _) => TryEdit(RemoveSelected);
        AutoSizeMode.Click += (_, _) => TryEdit(AutoSizeSelected);
        ManualSizeMode.Click += (_, _) => TryEdit(() => SetSizing(false));
        AlignStart.Click += (_, _) => TryEdit(() => SetAlignment(HorizontalAlignment.Left));
        AlignMiddle.Click += (_, _) => TryEdit(CenterSelected);
        AlignEnd.Click += (_, _) => TryEdit(() => SetAlignment(HorizontalAlignment.Right));
        UndoEdit.Click += (_, _) => TryEdit(Undo);
        FitFont.Click += (_, _) => TryEdit(FitFontSelected);
        OpenTiles.Click += (_, _) => ShowTiles(!TilePanel.IsVisible);
        SizeChanged += (_, _) => SizeWorkspace();
        Workspace.SizeChanged += (_, _) => UpdateHelp();
        CanvasView.SizeChanged += (_, _) => UpdateHelp();
        Workspace.MouseLeftButtonDown += (_, _) =>
        {
            ShowTiles(false);
            Surface.Focus();
        };
        BindCanvas();
        BindLayerList();
        CreateTiles();
        BindPresets();
        // Preview text may resize an automatic box without any user edit.
        _publishedLayout = Signature();
        Render();
        _saved = Signature();
        UpdateStatus();
        FindCurrentPreset();
        if (_current != null) _current = _current with { Preset = _preset };
    }

    private void TryEdit(Action action)
    {
        try { action(); }
        catch (Exception ex)
        {
            UpdateSegments();
            ShowNotice(ex.Message);
        }
    }

    private void SizeWorkspace()
    {
        // Measure the editor itself. The inspector changes width at this breakpoint.
        var compact = ActualWidth < 994 || ActualHeight < 674;
        if (compact == _compact) return;
        _compact = compact;
        InspectorColumn.Width = new GridLength(compact ? 232 : 248);
        PresetName.MaxWidth = compact ? 86 : 138;
        if (_preview.GetProperty("IsCourseActive").GetBoolean())
            PreviewNote.Text = compact ? "게임 미리보기" : "현재 게임 미리보기";
        UndoLabel.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        OpenTiles.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
        TileHeading.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        Tiles.Columns = compact ? 4 : 6;
        TilePanel.Padding = new Thickness(0, compact ? 4 : 12, 0, 0);
        ShowTiles(false);
    }

    private void ShowTiles(bool open)
    {
        TilePanel.Visibility = !_compact || open ? Visibility.Visible : Visibility.Collapsed;
        UpdateHelp();
        OpenTiles.Content = open ? "요소 목록 닫기" : "＋ 요소 추가";
    }

    private void UpdateHelp()
    {
        CompactHelp.Visibility = _compact && TilePanel.Visibility == Visibility.Collapsed &&
            Workspace.ActualHeight - CanvasView.ActualHeight > 72 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CreateTiles()
    {
        foreach (var kind in Kinds)
        {
            var value = Sample(kind.Key);
            var badge = new TextBlock
            {
                Foreground = (System.Windows.Media.Brush)FindResource("AccentBrush"),
                TextAlignment = TextAlignment.Right,
                Margin = new Thickness(3, 0, 0, 0)
            };
            _badges[kind.Key] = badge;
            var header = new DockPanel();
            DockPanel.SetDock(badge, Dock.Right);
            header.Children.Add(badge);
            header.Children.Add(new TextBlock
            {
                Text = kind.Name, FontSize = kind.Key == "course-clears" ? 12 : 13,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            var content = new StackPanel();
            content.Children.Add(header);
            var imageTest = kind.Key == "course-source" && value.StartsWith("이미지 ", StringComparison.Ordinal);
            content.Children.Add(ValueLabel(imageTest ? "이미지 테스트" : value));
            var tile = new Button
            {
                Tag = kind.Key,
                Content = content,
                ToolTip = kind.Key switch
                {
                    "course-note" => "서버나 영상 연결에 문제가 있거나 캡처 오류가 생길 때만 방송에 표시합니다.",
                    "course-source" => $"현재 영상 소스 이름을 방송에 표시합니다.\n{value}",
                    _ => $"{kind.Name} 추가\n{value}"
                },
                Margin = new Thickness(3),
                Padding = new Thickness(7, 5, 7, 5),
                MinHeight = 47,
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            tile.SetResourceReference(BackgroundProperty, "PanelBrush");
            System.Windows.Automation.AutomationProperties.SetName(tile, kind.Name + " 추가");
            tile.Click += (_, _) => TryEdit(() => AddElement(kind.Key));
            Tiles.Children.Add(tile);
        }
    }

    private static TextBlock ValueLabel(string text)
    {
        var value = new TextBlock
        {
            Text = text, FontSize = 12, FontWeight = FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0)
        };
        value.SetResourceReference(ForegroundProperty, "LabelBrush");
        return value;
    }

    private void UpdateBadges()
    {
        foreach (var (key, badge) in _badges)
        {
            var count = Elements.Count(item => item.Kind == key);
            badge.Text = count > 0 ? count.ToString() : "+";
            System.Windows.Automation.AutomationProperties.SetHelpText(badge, $"배치한 요소 {count}개");
            badge.Background = count > 0 ? (System.Windows.Media.Brush)FindResource("PageBrush") : null;
            badge.Padding = count > 0 ? new Thickness(4, 0, 4, 0) : new Thickness(1, 0, 1, 0);
            badge.ToolTip = count > 0 ? $"배치한 요소 {count}개" : "요소 추가";
            badge.FontWeight = count > 0 ? FontWeights.Bold : FontWeights.Normal;
        }
    }

    private void BindNumber(TextBox field, bool resolution)
    {
        field.TextChanged += (_, _) =>
        {
            if (_filling) return;
            if (resolution) _resolutionPending = true;
            else _fieldsPending = true;
            UpdateStatus();
        };
        field.LostKeyboardFocus += (_, _) => TryEdit(CommitInputs);
        field.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            TryEdit(CommitInputs);
        };
    }

    private void CommitInputs()
    {
        if (_fieldsPending) ApplyFields();
        if (!_resolutionPending) return;
        if (!int.TryParse(ResolutionWidth.Text, out var width) || !int.TryParse(ResolutionHeight.Text, out var height))
            throw new ArgumentException("해상도에는 정수를 입력하세요.");
        SetResolution(width, height);
    }

    internal void SetResolution(int width, int height)
    {
        if (width is < 320 or > 7680 || height is < 180 or > 4320)
            throw new ArgumentException("해상도는 320×180부터 7680×4320까지 설정할 수 있습니다.");
        if (_fieldsPending) ApplyFields();
        SetCanvasSize(width, height);
        foreach (var item in Elements)
        {
            item.Width = Math.Min(item.Width, width);
            item.Height = Math.Min(item.Height, height);
            item.X = Math.Clamp(item.X, 0, width - item.Width);
            item.Y = Math.Clamp(item.Y, 0, height - item.Height);
        }
        Render();
    }

    private void SetCanvasSize(int width, int height)
    {
        Surface.Width = width;
        Surface.Height = height;
        _filling = true;
        ResolutionWidth.Text = width.ToString();
        ResolutionHeight.Text = height.ToString();
        _filling = false;
        _resolutionPending = false;
    }

    private void ChangeFont(object sender, SelectionChangedEventArgs e)
    {
        if (FontChoice.SelectedItem is not string font || font == _font) return;
        try { CommitInputs(); }
        catch (ArgumentException ex)
        {
            ShowNotice(ex.Message);
            FontChoice.SelectedItem = _font;
            return;
        }
        _font = font;
        Render();
    }

    internal void AddElement(string kind)
    {
        CommitInputs();
        if (Elements.Count >= 30) throw new InvalidOperationException("요소는 최대 30개까지 추가할 수 있습니다.");
        if (!Kinds.Any(x => x.Key == kind)) throw new ArgumentException("지원하지 않는 요소입니다.");
        var item = new CourseOverlayElement { Kind = kind, AutoSize = true, FontPoints = 56 };
        CreateBox(item);
        var fits = PlaceInFreeSpace(item);
        Elements.Add(item);
        _selected = item.Id;
        ShowTiles(false);
        Render();
        Surface.Focus();
        if (!fits) ShowNotice("빈자리가 부족해 다른 요소 위에 추가했습니다. 위치나 크기를 조절하세요.");
    }

    // A free rectangle can slide up and left to an edge of the canvas or another box.
    private bool PlaceInFreeSpace(CourseOverlayElement item)
    {
        var occupied = Elements.Select(x => new Rect(x.X, x.Y, x.Width, x.Height)).ToArray();
        foreach (var gap in new[] { 16, 0 })
        {
            var xs = occupied.Select(r => r.Right + gap).Append(gap).Distinct().Order().ToArray();
            var ys = occupied.Select(r => r.Bottom + gap).Append(gap).Distinct().Order();
            foreach (var y in ys)
            {
                if (y + item.Height > Surface.Height) break;
                foreach (var x in xs)
                {
                    if (x + item.Width > Surface.Width) break;
                    var right = x + item.Width;
                    var bottom = y + item.Height;
                    if (occupied.Any(r => r.Right + gap > x && r.Left < right + gap &&
                        r.Bottom + gap > y && r.Top < bottom + gap)) continue;
                    item.X = x;
                    item.Y = y;
                    return true;
                }
            }
        }
        item.X = Math.Min(16 + Elements.Count * 8, Surface.Width - item.Width);
        item.Y = Math.Min(16 + Elements.Count * 8, Surface.Height - item.Height);
        return false;
    }

    internal void RemoveSelected()
    {
        CommitInputs();
        if (Selection is not { } item) return;
        var index = Elements.IndexOf(item);
        Elements.RemoveAt(index);
        _selected = Elements.Count == 0 ? null : Elements[Math.Min(index, Elements.Count - 1)].Id;
        Render();
        ShowNotice($"‘{NameOf(item.Kind)}’ 요소를 삭제했습니다.", UndoLayout);
    }

    internal bool SelectElement(string id)
    {
        try { CommitInputs(); }
        catch (ArgumentException ex)
        {
            ShowNotice(ex.Message);
            SelectRow();
            return false;
        }
        if (Elements.All(item => item.Id != id)) return false;
        _selected = id;
        if (_current != null) _current = _current with { Selected = id };
        SelectRow();
        foreach (LayerBox box in Surface.Children)
            box.SetSelected((string)box.Tag == id);
        FillFields();
        return true;
    }

    private void SelectRow()
    {
        _selecting = true;
        foreach (ListBoxItem item in Layers.Items)
            item.IsSelected = (string)item.Tag == _selected;
        _selecting = false;
        if (Layers.SelectedItem != null) Layers.ScrollIntoView(Layers.SelectedItem);
    }

    private void UpdateSegments()
    {
        var item = Selection;
        AutoSizeMode.IsChecked = item?.AutoSize == true;
        ManualSizeMode.IsChecked = item?.AutoSize == false;
        AlignStart.IsChecked = item is { Center: false, AlignRight: false };
        AlignEnd.IsChecked = item?.AlignRight == true;
        AlignMiddle.IsChecked = item?.Center == true;
    }

    private void FillFields()
    {
        var item = Selection;
        Inspector.Visibility = item == null ? Visibility.Collapsed : Visibility.Visible;
        EmptyList.Visibility = item == null ? Visibility.Visible : Visibility.Collapsed;
        MoveUp.IsEnabled = item != null && item != Elements[^1];
        MoveDown.IsEnabled = item != null && item != Elements[0];
        RemoveButton.IsEnabled = item != null;
        UpdateSegments();
        if (item == null) return;
        SelectedTitle.Text = NameOf(item.Kind);
        _fieldsPending = false;
        _filling = true;
        PositionX.Text = item.X.ToString("0.##");
        PositionY.Text = item.Y.ToString("0.##");
        BoxWidth.Text = item.Width.ToString("0.##");
        BoxHeight.Text = item.Height.ToString("0.##");
        FontInput.Text = item.FontPoints.ToString("0.##");
        _filling = false;
    }

    internal void SetFields(double x, double y, double width, double height, double points)
    {
        PositionX.Text = x.ToString(CultureInfo.CurrentCulture);
        PositionY.Text = y.ToString(CultureInfo.CurrentCulture);
        BoxWidth.Text = width.ToString(CultureInfo.CurrentCulture);
        BoxHeight.Text = height.ToString(CultureInfo.CurrentCulture);
        FontInput.Text = points.ToString(CultureInfo.CurrentCulture);
        ApplyFields();
    }

    private void ApplyFields()
    {
        if (Selection is not { } item) return;
        double Read(string key) =>
            double.TryParse(_fields[key].Text, out var value) && double.IsFinite(value)
                ? value
                : throw new ArgumentException("위치와 크기에 숫자를 입력하세요.");
        var x = Read("X");
        var y = Read("Y");
        var width = Read("Width");
        var height = Read("Height");
        var points = Read("FontPoints");
        if (x < 0 || y < 0 || width < 16 || height < 16 || x + width > Surface.Width ||
            y + height > Surface.Height || points < 1 || points > 600)
            throw new ArgumentException("상자를 화면 안에 배치하고 글자 크기를 1~600pt로 입력하세요.");
        if (Math.Abs(item.Width - width) > .005 || Math.Abs(item.Height - height) > .005)
            item.AutoSize = false;
        item.X = x;
        item.Y = y;
        item.Width = width;
        item.Height = height;
        item.FontPoints = points;
        Render();
    }

    internal void AutoSizeSelected() => SetSizing(true);
    internal void CenterSelected() => SetAlignment(HorizontalAlignment.Center);

    private void SetSizing(bool fit)
    {
        CommitInputs();
        if (Selection is not { } item) return;
        item.AutoSize = fit;
        Render();
    }

    private void SetAlignment(HorizontalAlignment alignment)
    {
        CommitInputs();
        if (Selection is not { } item) return;
        item.Center = alignment == HorizontalAlignment.Center;
        item.AlignRight = alignment == HorizontalAlignment.Right;
        Render();
    }

    internal void FitFontSelected()
    {
        CommitInputs();
        if (Selection is not { } item) return;
        item.AutoSize = false;
        double low = 1, high = 600;
        for (var i = 0; i < 15; i++)
        {
            item.FontPoints = (low + high) / 2;
            var child = CreateBox(item).Child;
            child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var measured = child.DesiredSize;
            if (measured.Width + 4 <= item.Width && measured.Height + 4 <= item.Height)
                low = item.FontPoints;
            else
                high = item.FontPoints;
        }
        item.FontPoints = Math.Floor(low * 100) / 100;
        Render();
    }

    private string Signature() => JsonSerializer.Serialize(new LayoutPreset(
        (int)Surface.Width, (int)Surface.Height, Elements, _font));

    private void UpdateStatus()
    {
        if (Toast.Visibility == Visibility.Visible) HideNotice();
        var pending = _resolutionPending || _fieldsPending;
        var signature = Signature();
        if (!pending && _gesture == null) TrackEdit(signature);
        var dirty = pending || signature != _saved;
        RefreshUndo();
        if (ApplyButton.IsEnabled == dirty && ApplyStatus.Text.Length != 0) return;
        ApplyButton.IsEnabled = dirty;
        ApplyStatus.Text = dirty ? "아직 방송에 반영되지 않음" : "변경 사항 없음";
        ApplyStatus.SetResourceReference(ForegroundProperty, dirty ? "WarningBrush" : "LabelBrush");
    }

    internal bool MayClose() => !ApplyButton.IsEnabled ||
        MessageBox.Show(Window.GetWindow(this), "방송에 적용하지 않은 변경 사항이 있습니다. 변경 사항을 버리고 나갈까요?", "배치 편집",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    internal void ApplyAndClose()
    {
        CommitInputs();
        _service.SetOverlayLayout(Elements, (int)Surface.Width, (int)Surface.Height, _font);
        _saved = Signature();
        UpdateStatus();
        Applied?.Invoke();
    }
}
