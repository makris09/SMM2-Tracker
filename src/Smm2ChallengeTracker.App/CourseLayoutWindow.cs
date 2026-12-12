using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Smm2ChallengeTracker.App.Models;
using Smm2ChallengeTracker.App.Services;

namespace Smm2ChallengeTracker.App;

internal sealed class CourseLayoutWindow : UserControl
{
    internal static readonly FontFamily OverlayFont = new(new Uri("pack://application:,,,/"), "./Assets/#Noto Sans KR, Malgun Gothic");
    internal static readonly (string Key, string Name, string Sample)[] Kinds =
    [ ("course-time", "플레이 시간", "00:12:34"), ("course-code", "맵 코드", "ABC-123-XYZ"),
      ("course-clears", "어마챌 클리어 수", "50"), ("course-deaths", "사망 횟수", "8"),
      ("course-title", "맵 제목", "맵 제목 미리보기"), ("course-creator", "만든 사람", "Mario"),
      ("course-status", "현재 상태", "플레이 중"), ("course-mode", "모드", "어마챌"),
      ("course-attempt", "회차", "1회차"), ("course-lives", "목숨", "9"),
      ("course-note", "인식 안내", "영상 연결 확인"), ("course-source", "영상 소스", "캡처보드") ];
    private readonly CourseTrackingService _service;
    internal readonly List<CourseOverlayElement> Elements;
    internal readonly Canvas Surface = new() { Width = 1920, Height = 1080, Background = new SolidColorBrush(Color.FromRgb(30, 38, 52)), ClipToBounds = true };
    private readonly ListBox _list = new() { Height = 185 };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12), Foreground = Brushes.LightSteelBlue };
    private readonly Dictionary<string, TextBox> _fields = new();
    internal TextBox FontInput => _fields["FontPoints"];
    private string? _selected;
    private bool _dirty;
    internal sealed record LayoutPreset(int Width, int Height, List<CourseOverlayElement> Elements);
    private readonly ComboBox _presets = new() { IsEditable = true, Width = 180, Margin = new Thickness(0,0,8,8) };
    private static string PresetPath => System.IO.Path.Combine(App.DataDirectory, "overlay-presets.json");
    internal static SortedDictionary<string, LayoutPreset> ReadPresets() =>
        System.IO.File.Exists(PresetPath) ? JsonSerializer.Deserialize<SortedDictionary<string, LayoutPreset>>(System.IO.File.ReadAllText(PresetPath))
            ?? throw new System.IO.InvalidDataException("프리셋 파일을 읽지 못했습니다.") : new();
    private void EditPreset(bool delete)
    {
        var name = _presets.Text.Trim();
        if (name.Length is 0 or > 64) throw new ArgumentException("프리셋 이름을 1~64자로 입력하세요.");
        var presets = ReadPresets();
        if (delete && !presets.ContainsKey(name)) throw new ArgumentException("삭제할 프리셋을 선택하세요.");
        if (presets.ContainsKey(name) && MessageBox.Show(Window.GetWindow(this), $"{name} 프리셋을 {(delete ? "삭제" : "덮어쓰기")}할까요?", "배치 프리셋", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        if (delete) presets.Remove(name);
        else
        {
            ApplyResolution(); if (_fieldsPending) ApplyFields();
            presets[name] = new((int)Surface.Width, (int)Surface.Height, Elements);
        }
        System.IO.File.WriteAllText(PresetPath + ".tmp", JsonSerializer.Serialize(presets));
        System.IO.File.Move(PresetPath + ".tmp", PresetPath, true);
        _presets.ItemsSource = presets.Keys.ToList(); _presets.Text = delete ? "" : name;
        _status.Text = delete ? "프리셋을 삭제했습니다." : "배치 프리셋을 저장했습니다.";
    }
    internal void SaveNamedPreset(string name) { _presets.Text = name; EditPreset(false); }
    internal void LoadNamedPreset(string name) { _presets.Text = name; LoadPreset(); }
    private void LoadPreset()
    {
        if (!ReadPresets().TryGetValue(_presets.Text.Trim(), out var preset)) throw new ArgumentException("불러올 프리셋을 선택하세요.");
        _fieldsPending = false;
        Elements.Clear(); Elements.AddRange(preset.Elements);
        _selected = Elements.FirstOrDefault()?.Id;
        SetResolution(preset.Width, preset.Height);
        _status.Text = "프리셋을 불러왔습니다. 적용을 누르면 OBS에 반영됩니다.";
    }
    private bool _selecting;
    private bool _filling, _fieldsPending;
    private readonly TextBox _resolutionWidth = new() { Width = 90 }, _resolutionHeight = new() { Width = 90 };
    private bool _resolutionPending;
    private readonly TextBlock _previewNote = new() { Foreground = Brushes.LightGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
    private CourseOverlayElement? _dragItem;
    private Point _dragOrigin;
    private double _dragX, _dragY;
    private double _dragWidth, _dragHeight;
    private (int X, int Y) _edge;
    private static (int X, int Y) Edge(Border box, Point p)
    {
        int Side(double v, double extent) => v < Math.Min(10, extent / 4) ? -1 : v > extent - Math.Min(10, extent / 4) ? 1 : 0;
        return (Side(p.X, box.ActualWidth), Side(p.Y, box.ActualHeight));
    }
    internal CourseLayoutWindow(CourseTrackingService service, string url)
    {
        _service = service;
        var initial = JsonSerializer.SerializeToElement(service.Snapshot());
        Elements = initial.GetProperty("OverlayLayout").Deserialize<List<CourseOverlayElement>>() ?? [];
        Surface.Width = initial.GetProperty("OverlayWidth").GetInt32(); Surface.Height = initial.GetProperty("OverlayHeight").GetInt32();
        Background = new SolidColorBrush(Color.FromRgb(35, 36, 43)); Foreground = Brushes.White;

        var root = new DockPanel { Margin = new Thickness(12) }; Content = root;
        var footer = new DockPanel(); DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        var applyButton = AddButton("적용", ApplyAndClose); DockPanel.SetDock(applyButton, Dock.Right); footer.Children.Add(applyButton); footer.Children.Add(_status);
        var top = new StackPanel(); DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
        top.Children.Add(new TextBlock { Text = "요소를 추가하고 배치한 뒤, 오른쪽 아래 적용을 누르세요.", FontSize = 19, Margin = new Thickness(0, 0, 0, 10) });
        var toolbar = new WrapPanel(); top.Children.Add(toolbar);
        var addKind = new ComboBox { Width = 175, Margin = new Thickness(0, 0, 8, 8), Foreground = Brushes.Black };
        foreach (var kind in Kinds) addKind.Items.Add(new ComboBoxItem { Content = kind.Name, Tag = kind.Key });
        addKind.SelectedIndex = 0; toolbar.Children.Add(addKind);
        Button AddButton(string text, Action action)
        {
            var button = new Button { Content = text, Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 8, 8) };
            button.Click += (_, _) => { try { action(); } catch (Exception ex) { _status.Text = ex.Message; } }; return button;
        }
        toolbar.Children.Add(AddButton("요소 추가", () => AddElement(((ComboBoxItem)addKind.SelectedItem).Tag.ToString()!)));
        toolbar.Children.Add(AddButton("선택 요소 제거", RemoveSelected));
        toolbar.Children.Add(AddButton("글자에 칸 맞추기", AutoSizeSelected));
        toolbar.Children.Add(AddButton("칸에 글자 크기 맞추기", FitFontSelected));
        toolbar.Children.Add(AddButton("상자 내부 중앙 정렬", CenterSelected));
        var presetsRow = new WrapPanel();
        top.Children.Add(presetsRow);
        presetsRow.Children.Add(new TextBlock { Text = "배치 프리셋  ", VerticalAlignment = VerticalAlignment.Center });
        presetsRow.Children.Add(_presets);
        string? presetWarning = null;
        try { _presets.ItemsSource = ReadPresets().Keys.ToList(); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or JsonException or System.IO.InvalidDataException)
        { presetWarning = "프리셋 목록을 읽을 수 없습니다: " + ex.Message; }
        presetsRow.Children.Add(AddButton("프리셋 저장", () => EditPreset(false)));
        presetsRow.Children.Add(AddButton("불러오기", LoadPreset));
        presetsRow.Children.Add(AddButton("삭제", () => EditPreset(true)));
        var resolution = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        resolution.Children.Add(new TextBlock { Text = "오버레이 해상도  ", VerticalAlignment = VerticalAlignment.Center });
        _resolutionWidth.Text = Surface.Width.ToString(); _resolutionHeight.Text = Surface.Height.ToString();
        resolution.Children.Add(_resolutionWidth); resolution.Children.Add(new TextBlock { Text = " × ", VerticalAlignment = VerticalAlignment.Center }); resolution.Children.Add(_resolutionHeight);
        resolution.Children.Add(new TextBlock { Text = " px · OBS 브라우저 크기도 동일하게 설정", VerticalAlignment = VerticalAlignment.Center });
        foreach (var input in new[] { _resolutionWidth, _resolutionHeight })
        {
            input.TextChanged += (_, _) => { _resolutionPending = true; MarkDirty(); };
            input.LostKeyboardFocus += (_, _) => { try { ApplyResolution(); } catch (Exception ex) { _status.Text = ex.Message; } };
            input.KeyDown += (_, e) => { if (e.Key == Key.Enter) { try { ApplyResolution(); } catch (Exception ex) { _status.Text = ex.Message; } } };
        }
        top.Children.Add(resolution); top.Children.Add(_previewNote);
        var properties = new StackPanel { Width = 235, Margin = new Thickness(12, 0, 0, 0) };
        var propertiesScroll = new ScrollViewer { Content = properties, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Width = 255 };
        DockPanel.SetDock(propertiesScroll, Dock.Right); root.Children.Add(propertiesScroll);
        properties.Children.Add(new TextBlock { Text = "배치 요소 (아래 항목이 앞쪽)", Margin = new Thickness(0, 0, 0, 6) }); properties.Children.Add(_list);
        _list.SelectionChanged += (_, _) => { if (!_selecting && _list.SelectedItem is ListBoxItem item) SelectElement((string)item.Tag); };
        foreach (var (key, title) in new[] { ("X", "가로 위치 X (px)"), ("Y", "세로 위치 Y (px)"), ("Width", "영역 너비 (px)"), ("Height", "영역 높이 (px)"), ("FontPoints", "글자 크기 (pt) · 72pt = 96px") })
        {
            properties.Children.Add(new TextBlock { Text = title, Margin = new Thickness(0, 7, 0, 2) });
            var field = new TextBox(); _fields[key] = field; properties.Children.Add(field);
            field.TextChanged += (_, _) => { if (!_filling) { _fieldsPending = true; MarkDirty(); } };
            field.LostKeyboardFocus += (_, _) => { if (_fieldsPending) { try { ApplyFields(); } catch (Exception ex) { _status.Text = ex.Message; } } };
            field.KeyDown += (_, args) => { if (args.Key == Key.Enter) { try { ApplyFields(); } catch (Exception ex) { _status.Text = ex.Message; } } };
        }
        properties.Children.Add(new TextBlock { Text = "자동 크기 조정은 표시되는 글자에 맞춰 상자를 줄이거나 늘립니다. 너비·높이를 직접 입력하면 자동 조정이 해제됩니다. 적용을 눌러야 OBS에 반영됩니다.", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightGray });
        var view = new Viewbox { Stretch = Stretch.Uniform, Child = Surface, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        root.Children.Add(new Border { BorderBrush = Brushes.SlateGray, BorderThickness = new Thickness(1), Child = view });
        Surface.MouseMove += (_, e) => {
            if (!Surface.IsMouseCaptured || _dragItem is null || e.LeftButton != MouseButtonState.Pressed) return;
            var point = e.GetPosition(Surface);
            if (_edge != (0, 0))
            {
                var dx = point.X - _dragOrigin.X; var dy = point.Y - _dragOrigin.Y;
                var right = _dragX + _dragWidth; var bottom = _dragY + _dragHeight;
                var left = _edge.X < 0 ? Math.Clamp(_dragX + dx, 0, right - 16) : _dragX;
                var top = _edge.Y < 0 ? Math.Clamp(_dragY + dy, 0, bottom - 16) : _dragY;
                if (_edge.X > 0) right = Math.Clamp(right + dx, left + 16, Surface.Width);
                if (_edge.Y > 0) bottom = Math.Clamp(bottom + dy, top + 16, Surface.Height);
                _dragItem.AutoSize = false; _dragItem.X = left; _dragItem.Y = top;
                _dragItem.Width = right - left; _dragItem.Height = bottom - top;
                MarkDirty(); Render(); return;
            }
            _dragItem.X = Math.Round(Math.Clamp(_dragX + point.X - _dragOrigin.X, 0, Surface.Width - _dragItem.Width));
            _dragItem.Y = Math.Round(Math.Clamp(_dragY + point.Y - _dragOrigin.Y, 0, Surface.Height - _dragItem.Height));
            var border = Surface.Children.OfType<Border>().First(x => (string)x.Tag == _dragItem.Id);
            Canvas.SetLeft(border, _dragItem.X); Canvas.SetTop(border, _dragItem.Y); FillFields(); MarkDirty();
        };
        Surface.MouseLeftButtonUp += (_, e) => { if (Surface.IsMouseCaptured) { Surface.ReleaseMouseCapture(); _dragItem = null; e.Handled = true; } };

        Render(); _status.Text = presetWarning ?? "입력 후 Enter 또는 다른 항목을 선택하면 미리보기에 반영됩니다.";
    }
    internal event Action? Applied;
    internal bool MayClose() => !_dirty || MessageBox.Show(Window.GetWindow(this), "저장하지 않은 배치를 닫을까요?", "배치 편집", MessageBoxButton.YesNo) == MessageBoxResult.Yes;
    internal void ApplyAndClose() { SaveLayout(); Applied?.Invoke(); }
    private void ApplyResolution()
    {
        if (!_resolutionPending) return;
        if (!int.TryParse(_resolutionWidth.Text, out var width) || !int.TryParse(_resolutionHeight.Text, out var height))
            throw new ArgumentException("해상도에는 정수를 입력하세요.");
        SetResolution(width, height);
    }
    internal void SetResolution(int width, int height)
    {
        if (width is < 320 or > 7680 || height is < 180 or > 4320)
            throw new ArgumentException("해상도는 320×180~7680×4320 범위로 설정하세요.");
        if (_fieldsPending) ApplyFields();
        Surface.Width = width; Surface.Height = height;
        foreach (var item in Elements)
        {
            item.Width = Math.Min(item.Width, width); item.Height = Math.Min(item.Height, height);
            item.X = Math.Clamp(item.X, 0, width - item.Width); item.Y = Math.Clamp(item.Y, 0, height - item.Height);
        }
        _resolutionWidth.Text = width.ToString(); _resolutionHeight.Text = height.ToString();
        _resolutionPending = false; MarkDirty(); Render();
    }
    internal void AutoSizeSelected()
    {
        ApplyResolution(); if (_fieldsPending) ApplyFields();
        var item = Elements.FirstOrDefault(x => x.Id == _selected); if (item is null) return;
        item.AutoSize = true; MarkDirty(); Render();
    }
    internal void CenterSelected()
    {
        ApplyResolution(); if (_fieldsPending) ApplyFields();
        var item = Elements.FirstOrDefault(x => x.Id == _selected); if (item is null) return;
        item.Center = !item.Center; MarkDirty(); Render();
    }
    internal void FitFontSelected()
    {
        ApplyResolution(); if (_fieldsPending) ApplyFields();
        var item = Elements.FirstOrDefault(x => x.Id == _selected); if (item is null) return;
        item.AutoSize = false;
        double low = 1, high = 600;
        for (var i = 0; i < 15; i++)
        {
            item.FontPoints = (low + high) / 2; Render();
            var box = Surface.Children.OfType<Border>().Single(x => (string)x.Tag == item.Id);
            box.Child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var measured = box.Child.DesiredSize;
            if (measured.Width + 4 <= item.Width && measured.Height + 4 <= item.Height) low = item.FontPoints;
            else high = item.FontPoints;
        }
        item.FontPoints = Math.Floor(low * 100) / 100;
        MarkDirty(); Render();
    }
    private static string DisplayText(string key, JsonElement data)
    {
        var course = data.GetProperty("Course"); var active = data.GetProperty("IsCourseActive").GetBoolean() && course.ValueKind == JsonValueKind.Object;
        string Text(string name) => course.TryGetProperty(name, out var value) ? value.ToString() : "";
        var sample = Kinds.First(x => x.Key == key).Sample;
        if (!active && key is "course-time" or "course-code" or "course-title" or "course-creator" or "course-deaths") return sample;
        return key switch
        {
            "course-code" => Text("Code"), "course-title" => Text("Title"), "course-creator" => Text("Creator"),
            "course-deaths" => Text("Deaths"), "course-time" => TimeSpan.FromSeconds(course.GetProperty("ElapsedSeconds").GetDouble()).ToString(@"hh\:mm\:ss"),
            "course-clears" => data.GetProperty("EndlessClearsKnown").GetBoolean() ? data.GetProperty("EndlessClears").ToString() + "클" : (active ? "—" : sample + "클"),
            "course-lives" => data.GetProperty("EndlessLives").ValueKind == JsonValueKind.Number ? data.GetProperty("EndlessLives").ToString() : sample,
            "course-status" => data.GetProperty("Activity").GetString() ?? sample,
            "course-mode" => data.GetProperty("IsEndless").GetBoolean() ? "어마챌" : "일반",
            "course-attempt" => active ? Text("Attempt") + "회차" : sample,
            "course-source" => string.IsNullOrWhiteSpace(data.GetProperty("Source").GetString()) ? sample : data.GetProperty("Source").GetString()!,
            "course-note" => string.IsNullOrWhiteSpace(data.GetProperty("Error").GetString()) ? sample : data.GetProperty("Error").GetString()!,
            _ => sample
        };
    }
    internal void AddElement(string kind)
    {
        ApplyResolution();
        if (_fieldsPending) ApplyFields();
        if (Elements.Count >= 30) throw new InvalidOperationException("최대 30개까지 추가할 수 있습니다.");
        if (!Kinds.Any(x => x.Key == kind)) throw new ArgumentException("지원하지 않는 요소입니다.");
        var item = new CourseOverlayElement { Kind = kind, X = 40 + Elements.Count % 5 * 36, Y = 40 + Elements.Count % 5 * 120,
            Width = kind is "course-title" or "course-code" ? 1100 : 650, Height = kind == "course-clears" ? 240 : 180 };
        item.Width = Math.Min(item.Width, Surface.Width); item.Height = Math.Min(item.Height, Surface.Height);
        item.X = Math.Min(item.X, Surface.Width - item.Width); item.Y = Math.Min(item.Y, Surface.Height - item.Height);
        Elements.Add(item); _selected = item.Id; MarkDirty(); Render();
    }
    internal void RemoveSelected()
    {
        if (_selected is null) return;
        Elements.RemoveAll(x => x.Id == _selected); _selected = Elements.LastOrDefault()?.Id; MarkDirty(); Render();
    }
    private void MarkDirty() { _dirty = true; _status.Text = "오른쪽 아래 적용을 누르면 배치와 해상도가 저장됩니다."; }
    internal void SaveLayout()
    {
        ApplyResolution();
        // Commit values still being edited before saving.
        if (_selected is not null && _fieldsPending) ApplyFields();
        _service.SetOverlayLayout(Elements, (int)Surface.Width, (int)Surface.Height); _dirty = false; _status.Text = "배치를 저장했습니다. 통합 OBS 링크에 자동 반영됩니다.";
    }
    internal bool SelectElement(string id)
    {
        if (_fieldsPending)
        {
            try { ApplyFields(); }
            catch (Exception ex)
            {
                _status.Text = ex.Message; _selecting = true;
                foreach (ListBoxItem item in _list.Items) item.IsSelected = (string)item.Tag == _selected;
                _selecting = false; return false;
            }
        }
        _selected = id; _selecting = true;
        foreach (ListBoxItem item in _list.Items) item.IsSelected = (string)item.Tag == id;
        _selecting = false;
        foreach (Border border in Surface.Children) border.BorderBrush = (string)border.Tag == id ? Brushes.LightSteelBlue : Brushes.SlateGray;
        FillFields();
        return true;
    }
    private void FillFields()
    {
        _filling = true; _fieldsPending = false;
        var item = Elements.FirstOrDefault(x => x.Id == _selected);
        foreach (var field in _fields.Values) field.IsEnabled = item is not null;
        if (item is null) { foreach (var field in _fields.Values) field.Text = ""; _filling = false; return; }
        foreach (var (key, value) in new[] { ("X", item.X), ("Y", item.Y), ("Width", item.Width), ("Height", item.Height), ("FontPoints", item.FontPoints) })
            _fields[key].Text = value.ToString("0.##", CultureInfo.CurrentCulture);
        _filling = false;
    }
    internal void SetFields(double x, double y, double width, double height, double points)
    {
        foreach (var (key, value) in new[] { ("X", x), ("Y", y), ("Width", width), ("Height", height), ("FontPoints", points) }) _fields[key].Text = value.ToString(CultureInfo.CurrentCulture);
        ApplyFields();
    }
    private void ApplyFields()
    {
        var item = Elements.FirstOrDefault(x => x.Id == _selected); if (item is null) return;
        double Read(string key) => double.TryParse(_fields[key].Text, out var value) && double.IsFinite(value) ? value : throw new ArgumentException("위치와 크기에 숫자를 입력하세요.");
        var x = Read("X"); var y = Read("Y"); var width = Read("Width"); var height = Read("Height"); var points = Read("FontPoints");
        if (x < 0 || y < 0 || width < 16 || height < 16 || x + width > Surface.Width || y + height > Surface.Height || points < 1 || points > 600)
            throw new ArgumentException("영역을 지정한 해상도 안에 배치하고 글자 크기는 1~600pt로 입력하세요.");
        if (Math.Abs(item.Width - width) > .1 || Math.Abs(item.Height - height) > .1) item.AutoSize = false;
        item.X = x; item.Y = y; item.Width = width; item.Height = height; item.FontPoints = points;
        MarkDirty(); Render();
    }
    private void Render()
    {
        Surface.Children.Clear(); _selecting = true; _list.Items.Clear();
        var data = JsonSerializer.SerializeToElement(_service.Snapshot());
        var active = data.GetProperty("IsCourseActive").GetBoolean();
        _previewNote.Text = active ? "현재 추적값 미리보기 · 자동 크기는 값이 바뀌면 OBS에서도 다시 맞춰집니다." : "현재 맵 없음: 편집에는 예시 값을 표시합니다. OBS의 맵 정보는 다음 코스 시작 화면을 인식하면 표시됩니다.";
        foreach (var item in Elements)
        {
            var kind = Kinds.First(x => x.Key == item.Kind);
            _list.Items.Add(new ListBoxItem { Content = kind.Name, Tag = item.Id, IsSelected = item.Id == _selected });
            var border = new Border { Tag = item.Id, Width = item.Width, Height = item.Height, BorderThickness = new Thickness(2),
                BorderBrush = item.Id == _selected ? Brushes.LightSteelBlue : Brushes.SlateGray, Background = Brushes.Transparent, ClipToBounds = true, Cursor = Cursors.SizeAll };
            var panel = new StackPanel { Margin = new Thickness(6), HorizontalAlignment = item.Center ? HorizontalAlignment.Center : HorizontalAlignment.Left, VerticalAlignment = item.Center ? VerticalAlignment.Center : VerticalAlignment.Top }; TextBlock.SetFontFamily(panel, OverlayFont); TextBlock.SetFontWeight(panel, FontWeights.Bold); border.Child = panel;
            var valueRow = new StackPanel { Orientation = Orientation.Horizontal }; panel.Children.Add(new Border { Padding = new Thickness(3), Child = valueRow });
            var size = item.FontPoints * 96 / 72;
            double iconSize = 0;
            if (item.Kind == "course-deaths")
            {
                var digit = MeasureText("0", size);
                digit.LineHeight = size * 1.15;
                var inkBounds = digit.BuildGeometry(new Point(0, 0)).Bounds;
                var stroke = Math.Clamp(size * .067, 2, 5);
                iconSize = inkBounds.Height + stroke;
                var bitmap = OverlayServer.LoadMarioSprite();
                var icon = new Image { Source = bitmap, Width = iconSize, Height = iconSize, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, Math.Max(0, inkBounds.Top - stroke / 2), size * .16, 0) };
                RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.NearestNeighbor); valueRow.Children.Add(icon);
                valueRow.Children.Add(new PreviewText("X", size * .65, 0, double.PositiveInfinity) { Margin = new Thickness(0, 0, size * .16, 0) });
            }
            var text = DisplayText(item.Kind, data);
            var prefix = item.Kind == "course-deaths" ? iconSize + size * .32 + MeasureText("X", size * .65).WidthIncludingTrailingWhitespace + 1 : 0;
            var cellWidth = item.Kind switch
            {
                "course-code" => size * .68,
                "course-time" => size * .61,
                "course-deaths" or "course-lives" or "course-clears" or "course-attempt" => size * .62,
                _ => 0
            };
            var preview = new PreviewText(text, size, cellWidth, item.AutoSize ? Math.Max(1, Surface.Width - 22 - prefix) : double.PositiveInfinity, item.Kind);
            valueRow.Children.Add(preview);
            if (item.AutoSize)
            {
                preview.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                var desiredWidth = 22 + prefix + preview.DesiredSize.Width;
                var lineHeight = preview.DesiredSize.Height;
                item.Width = Math.Min(Surface.Width, Math.Ceiling(desiredWidth));
                item.Height = Math.Min(Surface.Height, Math.Ceiling(22 + lineHeight));
                item.X = Math.Min(item.X, Surface.Width - item.Width); item.Y = Math.Min(item.Y, Surface.Height - item.Height);
                border.Width = item.Width; border.Height = item.Height;
            }
            Canvas.SetLeft(border, item.X); Canvas.SetTop(border, item.Y); Surface.Children.Add(border);
            border.MouseMove += (_, e) =>
            {
                var edge = Edge(border, e.GetPosition(border));
                border.Cursor = edge switch { (0,0) => Cursors.SizeAll, (0,_) => Cursors.SizeNS,
                    (_,0) => Cursors.SizeWE, _ when edge.X == edge.Y => Cursors.SizeNWSE, _ => Cursors.SizeNESW };
            };
            border.MouseLeftButtonDown += (_, e) => {
                if (!SelectElement(item.Id)) return;
                _dragItem = item; _dragOrigin = e.GetPosition(Surface); _dragX = item.X; _dragY = item.Y;
                _edge = Edge(border, e.GetPosition(border)); _dragWidth = item.Width; _dragHeight = item.Height;
                Surface.CaptureMouse(); e.Handled = true;
            };
        }
        _selecting = false; FillFields();
    }
    private static FormattedText MeasureText(string text, double size) => new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
        new Typeface(OverlayFont, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), size, Brushes.White, 1);

    private sealed class PreviewText : FrameworkElement
    {
        private readonly GeometryGroup _ink = new();
        private readonly Size _size;
        private readonly Pen _outline;

        public PreviewText(string text, double fontSize, double cellWidth, double maxWidth, string kind = "")
        {
            _outline = new Pen(Brushes.Black, Math.Clamp(fontSize * .067, 2, 5)) { LineJoin = PenLineJoin.Round };
            VerticalAlignment = VerticalAlignment.Center;
            double x = 0, height = fontSize * 1.15;
            var parts = cellWidth > 0 ? text.Select(ch => ch.ToString()) : new[] { text };
            foreach (var part in parts)
            {
                var run = MeasureText(part, fontSize);
                run.LineHeight = fontSize * 1.15;
                if (cellWidth == 0 && double.IsFinite(maxWidth)) run.MaxTextWidth = maxWidth;
                var advance = cellWidth > 0 && part.Length == 1 && (char.IsAsciiLetterOrDigit(part[0]) || part[0] is '-' or ':')
                    ? cellWidth : run.WidthIncludingTrailingWhitespace;
                advance = (kind, part) switch
                {
                    ("course-code", "W") => fontSize * .98,
                    ("course-code", "-") => fontSize * .42,
                    ("course-time", ":") => fontSize * .34,
                    _ => advance
                };
                _ink.Children.Add(run.BuildGeometry(new Point(x + (advance - run.WidthIncludingTrailingWhitespace) / 2, 0)));
                x += advance;
                height = Math.Max(height, run.Height);
            }
            _size = new Size(x, height);
        }

        protected override Size MeasureOverride(Size availableSize) => _size;
        protected override void OnRender(DrawingContext context)
        {
            context.DrawGeometry(null, _outline, _ink);
            context.DrawGeometry(Brushes.White, null, _ink);
        }
    }
}
