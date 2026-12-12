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
        InitializeComponent(); _service = service;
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
        _version = points.Count; _byClear = RangeMode.SelectedIndex == 1;
        double from = double.NegativeInfinity, to = double.PositiveInfinity;
        string? error = null;
        if (_byClear)
        {
            int max = int.MaxValue;
            if (!int.TryParse(Low.Text, out int min) || min < 0 ||
                (!string.IsNullOrWhiteSpace(High.Text) && !int.TryParse(High.Text, out max)) || max < min)
                error = "클리어 구간을 확인하세요.";
            from = min; to = max;
        }
        else
        {
            var start = From.SelectedDate; var end = Until.SelectedDate;
            if (start > end) error = "종료일은 시작일 이후로 선택하세요.";
            if (start.HasValue) from = new DateTimeOffset(start.Value.Date).ToUnixTimeMilliseconds();
            if (end.HasValue) to = new DateTimeOffset(end.Value.Date.AddDays(1)).ToUnixTimeMilliseconds() - 1;
        }
        _shown.Clear();
        LifePoint? previous = null;
        bool newLine = true;
        LifePoint AtBoundary(LifePoint p, double x) => _byClear ? p with { Clears = (int)x } :
            p with { At = DateTimeOffset.FromUnixTimeMilliseconds((long)x) };
        void Add(LifePoint p, bool boundary)
        {
            _shown.Add(new Sample(p, boundary, newLine)); newLine = false;
        }
        if (error == null)
        foreach (var point in points.OrderBy(p => p.At))
        {
            if (_byClear && point.Clears == null) { previous = null; newLine = true; continue; }
            double x = Axis(point);
            if (previous != null && (_byClear && previous.Clears > point.Clears)) { previous = null; newLine = true; }
            if (previous != null)
            {
                double before = Axis(previous);
                if (before < from && x > from) Add(AtBoundary(previous, from), true);
                if (before <= to && x > to && to != from) Add(AtBoundary(previous, to), true);
            }
            if (x >= from && x <= to) Add(point, false);
            previous = point;
        }
        Empty.Text = error ?? "선택한 범위에 목숨 기록이 없습니다.";
        Empty.Visibility = _shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Summary.Text = $"목숨 변화 {_shown.Count(s => !s.Boundary):N0}건";
        Draw();
    }
    private double Axis(LifePoint p) => _byClear ? p.Clears!.Value : p.At.ToUnixTimeMilliseconds();
    private void PlotChanged(object sender, SizeChangedEventArgs e) => Draw();
    private void Draw()
    {
        Plot.Children.Clear();
        double w = Plot.ActualWidth - 96, h = Plot.ActualHeight - 72;
        if (_shown.Count == 0 || w <= 0 || h <= 0) return;
        double lo = _shown.Min(s => Axis(s.Point)), hi = _shown.Max(s => Axis(s.Point));
        int max = Math.Max(4, (int)Math.Ceiling(_shown.Max(s => s.Point.Lives) / 4.0) * 4);
        void Label(string text, double x, double y)
        {
            var label = new TextBlock { Text = text, Foreground = Brushes.LightGray };
            Canvas.SetLeft(label, x); Canvas.SetTop(label, y); Plot.Children.Add(label);
        }
        Label("목숨", 0, 0);
        for (int i = 0; i <= 4; i++)
        {
            double y = 24 + h * (1 - i / 4.0);
            Plot.Children.Add(new Line { X1 = 40, X2 = 40+w, Y1=y, Y2=y, Stroke=Brushes.DimGray, Opacity=.5 });
            Label((max*i/4).ToString(), 2, y-8);
        }
        string Tick(double x) => _byClear ? $"{x:0}클" : DateTimeOffset.FromUnixTimeMilliseconds((long)x).ToLocalTime().ToString("MM-dd HH:mm");
        Label(Tick(lo), 30, h+32); if (hi > lo) Label(Tick(hi), w-4, h+32);
        var line = new Polyline { Stroke=Brushes.MediumAquamarine, StrokeThickness=2 };
        Plot.Children.Add(line);
        foreach (var sample in _shown)
        {
            var p = sample.Point;
            double x = 40 + (hi == lo ? .5 : (Axis(p)-lo)/(hi-lo))*w, y = 24+h*(1-p.Lives/(double)max);
            if (sample.Break && line.Points.Count > 0)
            {
                line = new Polyline { Stroke=Brushes.MediumAquamarine, StrokeThickness=2 }; Plot.Children.Add(line);
            }
            if (line.Points.Count > 0) line.Points.Add(new Point(x, line.Points[^1].Y));
            line.Points.Add(new Point(x,y));
            var dot = new Ellipse { Width=6, Height=6, Fill=Brushes.MediumAquamarine,
                ToolTip=$"{(sample.Boundary ? "구간 경계 · 유지" : p.At.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"))}  ·  목숨 {p.Lives}  ·  {p.Clears?.ToString() ?? "미확인"}클" };
            Canvas.SetLeft(dot,x-3); Canvas.SetTop(dot,y-3); Plot.Children.Add(dot);
        }
    }
}
