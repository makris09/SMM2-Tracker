using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Smm2ChallengeTracker.App.Models;
using Smm2ChallengeTracker.App.Services;

namespace Smm2ChallengeTracker.App;

public partial class EndlessGraph : UserControl
{
    private readonly CourseTrackingService _service;
    private sealed record Sample(LifePoint Point, bool Boundary, bool Break);
    private List<Sample> _shown = [];
    private bool _byClear;
    private int _version = -1;
    public EndlessGraph(CourseTrackingService service)
    {
        InitializeComponent();
        _service = service;
        var points = service.ReadLifePoints();
        From.SelectedDate = points.FirstOrDefault()?.At.LocalDateTime.Date ?? DateTime.Today;
        Until.SelectedDate = DateTime.Today;
        Refresh();
    }
    private void ModeChanged(object sender, RoutedEventArgs e)
    {
        if (Dates == null || Clears == null) return;
        Dates.Visibility = RangeMode.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
        Clears.Visibility = RangeMode.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        Refresh();
    }
    private void Apply(object sender, RoutedEventArgs e) => Refresh();
    internal void UpdateIfChanged()
    {
        if (_version != _service.LifePointCount) Refresh();
    }
    internal void Refresh()
    {
        var points = _service.ReadLifePoints();
        _version = points.Count;
        _byClear = RangeMode.SelectedIndex == 1;
        double from = double.NegativeInfinity, to = double.PositiveInfinity;
        string? error = null;
        if (_byClear)
        {
            int max = int.MaxValue;
            if (!int.TryParse(Low.Text, out int min) || min < 0 ||
                (!string.IsNullOrWhiteSpace(High.Text) && !int.TryParse(High.Text, out max)) || max < min)
                error = "클리어 구간을 확인하세요.";
            from = min;
            to = max;
        }
        else
        {
            var start = From.SelectedDate;
            var end = Until.SelectedDate;
            if (start > end) error = "종료일이 시작일보다 빠릅니다.";
            if (start.HasValue) from = new DateTimeOffset(start.Value.Date).ToUnixTimeMilliseconds();
            if (end.HasValue && end.Value.Date < DateTime.MaxValue.Date)
                to = new DateTimeOffset(end.Value.Date.AddDays(1)).ToUnixTimeMilliseconds() - 1;
        }
        _shown.Clear();
        if (error == null) SelectRange(points, from, to);
        Empty.Text = error ?? "선택한 범위에 목숨 기록이 없습니다.";
        Empty.Visibility = _shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Summary.Children.Clear();
        SummaryText = "";
        Metric("목숨 기록", $"{_shown.Count(s => !s.Boundary):N0}건");
        if (_shown.Count > 0)
        {
            var last = _shown[^1].Point.Lives;
            var change = last - _shown[0].Point.Lives;
            Metric("최저", _shown.Min(s => s.Point.Lives).ToString());
            Metric("최고", _shown.Max(s => s.Point.Lives).ToString());
            Metric("마지막", last.ToString());
            Metric("변화", change.ToString("+0;-0;0"), change switch
            {
                > 0 => "SuccessBrush",
                < 0 => "DangerBrush",
                _ => "LabelBrush"
            });
        }
        Draw();
    }

    internal string SummaryText { get; private set; } = "";

    private void Metric(string label, string value, string color = "TextBrush")
    {
        SummaryText += $"{label} {value}\n";
        var metric = new StackPanel { Margin = new Thickness(0, 0, 40, 0) };
        metric.Children.Add(new TextBlock { Text = label, Foreground = (Brush)FindResource("LabelBrush") });
        metric.Children.Add(new TextBlock
        {
            Text = value,
            FontSize = 22,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource(color)
        });
        Summary.Children.Add(metric);
    }

    private void SelectRange(IEnumerable<LifePoint> points, double from, double to)
    {
        LifePoint? previous = null;
        bool newLine = true;
        LifePoint AtBoundary(LifePoint point, double x) => _byClear
            ? point with { Clears = (int)x }
            : point with { At = DateTimeOffset.FromUnixTimeMilliseconds((long)x) };

        void Add(LifePoint point, bool boundary)
        {
            _shown.Add(new Sample(point, boundary, newLine));
            newLine = false;
        }

        foreach (var point in points.OrderBy(p => p.At))
        {
            if (_byClear && (point.Clears == null || previous?.Clears > point.Clears))
            {
                previous = null;
                newLine = true;
                if (point.Clears == null) continue;
            }
            double x = Axis(point);
            if (previous != null)
            {
                double before = Axis(previous);
                if (before < from && x > from) Add(AtBoundary(previous, from), true);
                if (before <= to && x > to && to != from) Add(AtBoundary(previous, to), true);
            }
            if (x >= from && x <= to) Add(point, false);
            previous = point;
        }
    }

    private double Axis(LifePoint p) => _byClear ? p.Clears!.Value : p.At.ToUnixTimeMilliseconds();
    private void PlotChanged(object sender, SizeChangedEventArgs e) => Draw();
    private void Draw()
    {
        Plot.Children.Clear();
        const double top = 38;
        double w = Plot.ActualWidth - 96, h = Plot.ActualHeight - top - 44;
        if (_shown.Count == 0 || w <= 0 || h <= 0) return;
        var ink = (Brush)FindResource("TextBrush");
        var muted = (Brush)FindResource("LabelBrush");
        var grid = (Brush)FindResource("LineBrush");
        double lo = _shown.Min(s => Axis(s.Point)), hi = _shown.Max(s => Axis(s.Point));
        int max = Math.Max(4, (int)Math.Ceiling(_shown.Max(s => s.Point.Lives) / 4.0) * 4);
        void Label(string text, double x, double y)
        {
            var label = new TextBlock { Text = text, Foreground = muted };
            Canvas.SetLeft(label, x);
            Canvas.SetTop(label, y);
            Plot.Children.Add(label);
        }
        Label("목숨", 0, 0);
        for (int i = 0; i <= 4; i++)
        {
            double y = top + h * (1 - i / 4.0);
            Plot.Children.Add(new Line
            {
                X1 = 40, X2 = 40 + w, Y1 = y, Y2 = y,
                Stroke = grid
            });
            Label((max*i/4).ToString(), 2, y-8);
        }
        string Tick(double x) => _byClear ? $"{x:0}클" :
            DateTimeOffset.FromUnixTimeMilliseconds((long)x).ToLocalTime().ToString("MM-dd HH:mm");

        Label(Tick(lo), hi > lo ? 30 : 20 + w / 2, top + h + 12);
        if (hi > lo) Label(Tick(hi), w - 4, top + h + 12);

        Polyline StartLine()
        {
            var segment = new Polyline { Stroke = ink, StrokeThickness = 2 };
            Plot.Children.Add(segment);
            return segment;
        }

        var line = StartLine();
        foreach (var sample in _shown)
        {
            var p = sample.Point;
            double x = 40 + (hi == lo ? .5 : (Axis(p) - lo) / (hi - lo)) * w;
            double y = top + h * (1 - p.Lives / (double)max);
            if (sample.Break && line.Points.Count > 0) line = StartLine();
            if (line.Points.Count > 0) line.Points.Add(new Point(x, line.Points[^1].Y));
            line.Points.Add(new Point(x, y));

            var time = sample.Boundary ? "앞선 기록에서 이어진 목숨" : p.At.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
            var clears = p.Clears.HasValue ? p.Clears + "클" : "클리어 미확인";
            var dot = new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = ink,
                ToolTip = $"{time}\n목숨 {p.Lives}, {clears}"
            };
            Canvas.SetLeft(dot, x - 3);
            Canvas.SetTop(dot, y - 3);
            Plot.Children.Add(dot);
        }
    }
}
