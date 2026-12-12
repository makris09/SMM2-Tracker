using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Controls;
using Smm2ChallengeTracker.App.Models;
using Smm2ChallengeTracker.App.Services;

namespace Smm2ChallengeTracker.App;

public partial class PlayHistoryWindow : UserControl
{
    private readonly CourseTrackingService _tracking;
    private List<Row> _rows = [];
    private int _page;
    private string _sort = nameof(Row.Started);
    private ListSortDirection _direction = ListSortDirection.Descending;
    internal sealed record Row(string Id, string Note, string Code, string Title, string Creator, int Attempt, double Seconds,
        int Deaths, string Mode, DateTimeOffset Started)
    {
        public string DurationText => $"{(long)Seconds / 3600:D2}:{(long)Seconds / 60 % 60:D2}:{(long)Seconds % 60:D2}";
        public string DateText => Started.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
        public static Row From(CourseRun run) => new(run.Id, run.Note, run.Code.ToUpperInvariant().Replace('O','0').Replace('I','1'),
            run.Title, run.Creator, run.Attempt, run.ElapsedSeconds, run.Deaths,
            run.PlayedInEndless || run.Mode == "어마챌" ? "어마챌" : run.Mode, run.StartedAt);
        public bool Matches(string query) =>
            new[] { Code, Title, Creator, Mode, DateText, Note }.Any(x => x.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
            Code.Replace("-", "").Contains(query.Replace("-", ""), StringComparison.OrdinalIgnoreCase);
    }

    public PlayHistoryWindow(CourseTrackingService tracking)
    {
        InitializeComponent();
        _tracking = tracking;
        Reload();
    }

    private void Reload_Click(object sender, RoutedEventArgs e) => Reload();

    internal void Reload()
    {
        _rows = _tracking.ReadPlayHistory().Select(Row.From).ToList();
        ShowPage();
    }

    private void ShowPage()
    {
        var view = new ListCollectionView(_rows.Where(r => r.Matches(Query.Text.Trim())).ToList());
        view.SortDescriptions.Add(new SortDescription(_sort, _direction));
        if (_sort != nameof(Row.Started)) view.SortDescriptions.Add(new SortDescription(nameof(Row.Started), ListSortDirection.Descending));
        var pages = Math.Max(1, (view.Count + 9) / 10);
        _page = Math.Clamp(_page, 0, pages - 1);
        Records.ItemsSource = view.Cast<Row>().Skip(_page * 10).Take(10).ToList();
        foreach (var c in Records.Columns) c.SortDirection = c.SortMemberPath == _sort ? _direction : null;
        CountLabel.Text = $"{view.Count}건   ·   {_page + 1} / {pages} 페이지";
        Prev.IsEnabled = _page > 0; Next.IsEnabled = _page + 1 < pages;
        Empty.Visibility = view.IsEmpty ? Visibility.Visible : Visibility.Collapsed;
        SelectRecord(this, null);
    }
    private void FilterChanged(object sender, RoutedEventArgs e) { if (Records != null) { _page = 0; ShowPage(); } }
    internal void Next_Click(object sender, RoutedEventArgs e) { _page++; ShowPage(); }
    private void Prev_Click(object sender, RoutedEventArgs e) { _page--; ShowPage(); }
    private void SortRecords(object sender, DataGridSortingEventArgs e)
    {
        e.Handled = true;
        _direction = _sort == e.Column.SortMemberPath && _direction == ListSortDirection.Ascending
            ? ListSortDirection.Descending : ListSortDirection.Ascending;
        _sort = e.Column.SortMemberPath; _page = 0; ShowPage();
    }
    private void SelectRecord(object sender, RoutedEventArgs? e)
    {
        if (Memo == null) return;
        var row = Records.SelectedItem as Row;
        Memo.IsEnabled = SaveMemo.IsEnabled = row != null;
        Memo.Text = row?.Note ?? ""; NoteStatus.Text = "";
    }
    internal void SaveMemo_Click(object sender, RoutedEventArgs e)
    {
        if (Records.SelectedItem is not Row row) return;
        try
        {
            _tracking.SaveNote(row.Id, Memo.Text);
            Reload();
            Records.SelectedItem = Records.Items.OfType<Row>().FirstOrDefault(x => x.Id == row.Id);
            NoteStatus.Text = "비고를 저장했습니다.";
        }
        catch (Exception ex) { NoteStatus.Text = "저장 실패 · " + ex.Message; }
    }
}
