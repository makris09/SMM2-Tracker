using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Smm2ChallengeTracker.App.Models;
using Smm2ChallengeTracker.App.Services;

namespace Smm2ChallengeTracker.App;

internal sealed partial class CourseLayoutWindow
{
    internal FontFamily PreviewFont => (FontFamily)FindResource(
        _font == OverlayFonts.Pretendard ? "TrackerFont" : "NotoFont");

    private static OverlayMetric Metric(string key) =>
        OverlayMetrics.Find(key) ?? throw new ArgumentException(Ui.InvalidElement);

    private static string NameOf(string key) => Metric(key).Name;

    private string Sample(string key)
    {
        var text = DisplayText(key, _preview);
        return string.IsNullOrWhiteSpace(text) ? Metric(key).Sample : text;
    }

    private static string DisplayText(string key, JsonElement data)
    {
        var course = data.GetProperty("Course");
        bool active = data.GetProperty("IsCourseActive").GetBoolean() && course.ValueKind == JsonValueKind.Object;
        string Text(string name, string fallback = "") =>
            course.TryGetProperty(name, out var value) && !string.IsNullOrWhiteSpace(value.ToString())
                ? value.ToString() : fallback;
        var sample = Metric(key).Sample;
        var readingNames = active && course.TryGetProperty("NamesPending", out var reading) && reading.GetBoolean();
        if (!active && key is "course-time" or "course-code" or "course-title" or "course-creator" or "course-deaths") return sample;
        return key switch
        {
            "course-code" => Text("Code"),
            "course-title" => Text("Title", Text("DisplayTitle", readingNames ? Ui.TitlePending : Ui.TitleUnknown)),
            "course-creator" => Text("Creator", readingNames ? Ui.MakerPending : Ui.MakerUnknown),
            "course-deaths" => Text("Deaths"),
            "course-time" => CourseRun.FormatPlayTime(course.GetProperty("ElapsedSeconds").GetDouble()),
            "course-clears" => data.GetProperty("EndlessClearsKnown").GetBoolean()
                ? Ui.Clears(data.GetProperty("EndlessClears").ToString())
                : active ? "—" : Ui.Clears(sample),
            "course-lives" => data.GetProperty("EndlessLives").ValueKind == JsonValueKind.Number
                ? data.GetProperty("EndlessLives").ToString()
                : active ? "—" : sample,
            "course-status" => data.GetProperty("Activity").GetString() ?? sample,
            "course-mode" => data.GetProperty("IsEndless").GetBoolean()
                ? Ui.Endless : active ? Ui.ModeName(Text("Mode", Ui.Normal)) : Ui.WaitingMode,
            "course-attempt" => active ? Ui.RunNumber(Text("Attempt")) : sample,
            "course-source" => data.GetProperty("Source").GetString() ?? sample,
            "course-note" => data.GetProperty("Error").GetString() ?? sample,
            _ => sample
        };
    }

    private void Render()
    {
        Surface.Children.Clear();
        _selecting = true;
        Layers.Items.Clear();
        // The saved layout and browser use back-to-front order. Show the front layer first.
        foreach (var item in Elements)
        {
            var box = CreateBox(item);
            AttachPointer(box, item);
            Surface.Children.Add(box);
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(new TextBlock { Text = NameOf(item.Kind), VerticalAlignment = VerticalAlignment.Center });
            var value = ValueLabel(Sample(item.Kind));
            value.Margin = new Thickness(10, 0, 0, 0);
            value.VerticalAlignment = VerticalAlignment.Center;
            value.TextAlignment = TextAlignment.Right;
            Grid.SetColumn(value, 1);
            row.Children.Add(value);
            var layer = new ListBoxItem
            {
                Content = row, Tag = item.Id, ToolTip = $"{NameOf(item.Kind)}: {value.Text}",
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            System.Windows.Automation.AutomationProperties.SetName(layer, $"{NameOf(item.Kind)} {value.Text}");
            Layers.Items.Insert(0, layer);
        }
        SelectRow();
        UpdateBadges();
        FillFields();
        UpdateStatus();
    }

    private LayerBox CreateBox(CourseOverlayElement item)
    {
        var typeface = new Typeface(PreviewFont, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        bool pretendard = _font == OverlayFonts.Pretendard;
        var border = new LayerBox
        {
            Tag = item.Id, Width = item.Width, Height = item.Height, BorderThickness = new Thickness(2),
            Background = Brushes.Transparent, ClipToBounds = true, Cursor = Cursors.SizeAll
        };
        border.SetSelected(item.Id == _selected);
        var panel = new StackPanel
        {
            Margin = new Thickness(6),
            HorizontalAlignment = item.AlignRight ? HorizontalAlignment.Right :
                item.Center ? HorizontalAlignment.Center : HorizontalAlignment.Left,
            VerticalAlignment = item.Center ? VerticalAlignment.Center : VerticalAlignment.Top
        };
        border.Child = panel;
        var valueRow = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(new Border { Padding = new Thickness(3), Child = valueRow });
        var size = item.FontPoints * 96 / 72;
        double prefix = 0;
        if (item.Kind == "course-deaths")
        {
            var digit = MeasureText(typeface, "0", size);
            digit.LineHeight = size * LineHeightFactor;
            var inkBounds = digit.BuildGeometry(new Point(0, 0)).Bounds;
            var stroke = OutlineWidth(size);
            var iconSize = inkBounds.Height + stroke;
            var icon = new Image
            {
                Source = OverlayAssets.DeathIcon,
                Width = iconSize,
                Height = iconSize,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, Math.Max(0, inkBounds.Top - stroke / 2), size * .16, 0)
            };
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.NearestNeighbor);
            valueRow.Children.Add(icon);
            var multiplier = new PreviewText(typeface, "X", size * .65, 0, double.PositiveInfinity)
            {
                Margin = new Thickness(0, 0, size * .16, 0),
                VerticalAlignment = VerticalAlignment.Top
            };
            var digitCenter = inkBounds.Top + inkBounds.Height / 2;
            multiplier.RenderTransform = new TranslateTransform(0, digitCenter - multiplier.InkCenter);
            valueRow.Children.Add(multiplier);
            multiplier.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            prefix = iconSize + size * .32 + multiplier.DesiredSize.Width;
        }
        var text = Sample(item.Kind);
        // Match the reserved advances in course-overlay.html.
        var cellWidth = item.Kind switch
        {
            "course-code" => size * (pretendard ? .72 : .68),
            "course-time" => size * (pretendard ? .66 : .61),
            "course-deaths" or "course-lives" or "course-clears" or "course-attempt"
                => size * (pretendard ? .66 : .62),
            _ => 0
        };
        var available = item.AutoSize ? Math.Max(1, Surface.Width - 22 - prefix) : double.PositiveInfinity;
        var preview = new PreviewText(typeface, text, size, cellWidth, available, item.Kind, pretendard);
        valueRow.Children.Add(preview);
        // CSS splits the extra line height equally above and below the font.
        // WPF scales the baseline with the line height instead. Move the entire row,
        // including the death icon, without changing its saved box.
        var family = typeface.FontFamily;
        var browserBaseline = size * (family.Baseline + (LineHeightFactor - family.LineSpacing) / 2);
        valueRow.RenderTransform = new TranslateTransform(0, browserBaseline - preview.Baseline);
        if (item.AutoSize)
        {
            preview.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var desiredWidth = 22 + prefix + preview.DesiredSize.Width;
            var lineHeight = preview.DesiredSize.Height;
            var right = item.X + item.Width;
            item.Width = Math.Min(Surface.Width, Math.Max(16, Math.Ceiling(desiredWidth)));
            item.Height = Math.Min(Surface.Height, Math.Ceiling(22 + lineHeight));
            var x = item.AlignRight ? right - item.Width : item.X;
            item.X = Math.Clamp(x, 0, Surface.Width - item.Width);
            item.Y = Math.Min(item.Y, Surface.Height - item.Height);
            border.Width = item.Width;
            border.Height = item.Height;
        }
        Canvas.SetLeft(border, item.X);
        Canvas.SetTop(border, item.Y);
        return border;
    }

    // Draw the selection inside the box so it never changes text measurement or saved coordinates.
    private sealed class LayerBox : Border
    {
        private static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(255, 208, 46));
        private static readonly Pen HoverEdge = new(Brushes.Gray, 2);
        private static readonly Pen SelectionEdge = new(Accent, 4);
        private bool _selected;

        static LayerBox()
        {
            Accent.Freeze();
            HoverEdge.Freeze();
            SelectionEdge.Freeze();
        }

        public void SetSelected(bool selected)
        {
            _selected = selected;
            BorderBrush = selected ? Accent : Brushes.Transparent;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext context)
        {
            base.OnRender(context);
            if (!_selected)
            {
                if (IsMouseOver)
                    context.DrawRectangle(null, HoverEdge, new Rect(0, 0, ActualWidth, ActualHeight));
                return;
            }
            var width = ActualWidth;
            var height = ActualHeight;
            var grip = Math.Min(14, Math.Min(width, height) / 4);
            context.DrawRectangle(null, SelectionEdge, new Rect(2, 2, Math.Max(0, width - 4), Math.Max(0, height - 4)));
            foreach (var x in new[] { 0, (width - grip) / 2, width - grip })
            {
                foreach (var y in new[] { 0, (height - grip) / 2, height - grip })
                {
                    if (x == (width - grip) / 2 && y == (height - grip) / 2) continue;
                    context.DrawRectangle(Brushes.White, SelectionEdge, new Rect(x, y, grip, grip));
                }
            }
        }
    }

    private const double LineHeightFactor = 1.15;

    private static FormattedText MeasureText(Typeface face, string text, double size) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, Brushes.White, 1);

    // Half the pen is covered by the fill. The visible half matches --edge in the browser.
    private static double OutlineWidth(double fontSize) => 2 * Math.Clamp(fontSize * .058, 1, 2.5);

    private sealed class PreviewText : FrameworkElement
    {
        private readonly GeometryGroup _ink = new();
        private readonly Size _size;
        private readonly Pen _outline;
        public double InkCenter => _ink.Bounds.Top + _ink.Bounds.Height / 2;
        public double Baseline { get; }

        public PreviewText(Typeface face, string text, double fontSize, double cellWidth, double maxWidth,
            string kind = "", bool pretendard = false)
        {
            _outline = new Pen(Brushes.Black, OutlineWidth(fontSize)) { LineJoin = PenLineJoin.Round };
            VerticalAlignment = VerticalAlignment.Center;
            double x = 0, height = fontSize * LineHeightFactor;
            var parts = cellWidth > 0 ? text.Select(ch => ch.ToString()) : new[] { text };
            foreach (var part in parts)
            {
                var run = MeasureText(face, part, fontSize);
                run.LineHeight = fontSize * LineHeightFactor;
                if (x == 0) Baseline = run.Baseline;
                if (cellWidth == 0 && double.IsFinite(maxWidth)) run.MaxTextWidth = maxWidth;
                var fixedWidth = part.Length == 1 &&
                    (char.IsAsciiDigit(part[0]) || kind == "course-code" || part[0] == ':');
                var advance = cellWidth > 0 && fixedWidth
                    ? cellWidth : run.WidthIncludingTrailingWhitespace;
                advance = (kind, part) switch
                {
                    ("course-code", "W") => fontSize * (pretendard ? 1 : .98),
                    ("course-code", "M") => fontSize * (pretendard ? 1 : .86),
                    ("course-code", "-") => fontSize * .42,
                    ("course-time", ":") => fontSize * .34,
                    _ => advance
                };
                if (kind == "course-code")
                    advance = Math.Max(advance, run.WidthIncludingTrailingWhitespace);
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
