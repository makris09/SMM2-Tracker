using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Controls;
using Smm2ChallengeTracker.App.Models;
using Smm2ChallengeTracker.App.Services;

namespace Smm2ChallengeTracker.App;

public partial class PlayHistoryWindow : UserControl
{
    private const int PageSize = 10;
    private readonly CourseTrackingService _tracking;
    private List<Row> _rows = [];
    private int _page;
    private string _sort = nameof(Row.Started);
    private ListSortDirection _direction = ListSortDirection.Descending;
    internal sealed record Row(string Id, string Note, string Code, string Title,
        string Creator, int Attempt, double Seconds, int Deaths, string Mode,
        DateTimeOffset Started, string Result)
    {
        public string DurationText => CourseRun.FormatPlayTime(Seconds);
        public string DateText => Started.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

        public static Row From(CourseRun run)
        {
            var code = run.Code.ToUpperInvariant().Replace('O', '0').Replace('I', '1');
            var mode = run.PlayedInEndless ? "어마챌" : run.Mode;
            var title = string.IsNullOrWhiteSpace(run.Title) ? "제목 미확인" : run.Title;
            var creator = string.IsNullOrWhiteSpace(run.Creator) ? "—" : run.Creator;
            var result = run.ClearedAt.HasValue ? "클리어" : CourseRun.ResultLabel(run.EndReason);
            return new(run.Id, run.Note, code, title, creator, run.Attempt,
                run.ElapsedSeconds, run.Deaths, mode, run.StartedAt, result);
        }

        public bool Matches(string query)
        {
            if (query.Length == 0) return true;
            var fields = new[] { Code, Title, Creator, Mode, DateText, Result, Note };
            if (fields.Any(x => x.Contains(query, StringComparison.OrdinalIgnoreCase))) return true;
            var compact = query.Replace("-", "");
            return compact.Length > 0 && Code.Replace("-", "").Contains(compact, StringComparison.OrdinalIgnoreCase);
        }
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
        var query = Query.Text.Trim();
        var cleared = ClearedOnly.IsChecked == true;
        var endless = EndlessOnly.IsChecked == true;
        var matches = _rows.Where(row => (!cleared || row.Result == "클리어") &&
            (!endless || row.Mode == "어마챌") && row.Matches(query));
        var view = new ListCollectionView(matches.ToList());
        view.SortDescriptions.Add(new SortDescription(_sort, _direction));
        if (_sort != nameof(Row.Started))
            view.SortDescriptions.Add(new SortDescription(nameof(Row.Started), ListSortDirection.Descending));
        var pages = Math.Max(1, (view.Count + PageSize - 1) / PageSize);
        _page = Math.Clamp(_page, 0, pages - 1);
        Records.ItemsSource = view.Cast<Row>().Skip(_page * PageSize).Take(PageSize).ToList();
        foreach (var c in Records.Columns) c.SortDirection = c.SortMemberPath == _sort ? _direction : null;
        CountLabel.Text = $"{view.Count}건      {_page + 1} / {pages} 페이지";
        Prev.IsEnabled = _page > 0;
        Next.IsEnabled = _page + 1 < pages;
        Empty.Visibility = view.IsEmpty ? Visibility.Visible : Visibility.Collapsed;
        SelectRecord(this, null);
    }
    private void FilterChanged(object sender, RoutedEventArgs e)
    {
        if (Records == null) return;
        _page = 0;
        ShowPage();
    }

    internal void Next_Click(object sender, RoutedEventArgs e)
    {
        _page++;
        ShowPage();
    }

    private void Prev_Click(object sender, RoutedEventArgs e)
    {
        _page--;
        ShowPage();
    }

    private void SortRecords(object sender, DataGridSortingEventArgs e)
    {
        e.Handled = true;
        _direction = _sort == e.Column.SortMemberPath && _direction == ListSortDirection.Ascending
            ? ListSortDirection.Descending : ListSortDirection.Ascending;
        _sort = e.Column.SortMemberPath;
        _page = 0;
        ShowPage();
    }
    private void SelectRecord(object sender, RoutedEventArgs? e)
    {
        if (Memo == null) return;
        var row = Records.SelectedItem as Row;
        CopyHistoryCode.IsEnabled = !string.IsNullOrWhiteSpace(row?.Code);
        CopyHistoryCode.ToolTip = CopyHistoryCode.IsEnabled ? row!.Code : "맵 코드가 있는 기록을 선택하세요.";
        Memo.IsEnabled = SaveMemo.IsEnabled = row != null;
        MemoTarget.Text = row == null
            ? "기록을 선택하면 해당 맵에 메모를 남길 수 있습니다."
            : $"메모  |  {row.Title}  ({row.Code}, {row.Attempt}회차)";
        Memo.Text = row?.Note ?? "";
        NoteStatus.Text = "";
    }
    private void CopyHistoryCode_Click(object sender, RoutedEventArgs e)
    {
        if (Records.SelectedItem is Row row && !string.IsNullOrWhiteSpace(row.Code))
            NoteStatus.Text = MainWindow.CopyText(row.Code, $"맵 코드를 복사했습니다.  {row.Code}");
    }

    internal void SaveMemo_Click(object sender, RoutedEventArgs e)
    {
        if (Records.SelectedItem is not Row row) return;
        try
        {
            _tracking.SaveNote(row.Id, Memo.Text);
            Reload();
            Records.SelectedItem = Records.Items.OfType<Row>().FirstOrDefault(x => x.Id == row.Id);
            NoteStatus.Text = "메모를 저장했습니다.";
        }
        catch (Exception ex) { NoteStatus.Text = "메모를 저장하지 못했습니다. " + ex.Message; }
    }
}
