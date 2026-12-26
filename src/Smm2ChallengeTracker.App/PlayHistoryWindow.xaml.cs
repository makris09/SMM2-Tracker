using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Controls;
using System.Windows.Input;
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
    private Row? _memoRow;
    internal string? MemoError { get; private set; }
    internal event Action? MemoErrorChanged;

    // Compared by reference: the note changes while the row is selected.
    internal sealed class Row(string id, string note, string code, string title,
        string creator, int attempt, double seconds, int deaths, string mode,
        DateTimeOffset started, string result) : INotifyPropertyChanged
    {
        private string _note = note;
        public event PropertyChangedEventHandler? PropertyChanged;
        public string Id => id;
        public string Code => code;
        public string Title => title;
        public string Creator => creator;
        public int Attempt => attempt;
        public double Seconds => seconds;
        public int Deaths => deaths;
        public string Mode => mode;
        public DateTimeOffset Started => started;
        public string Result => result;
        public string Note
        {
            get => _note;
            set
            {
                _note = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Note)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Details)));
            }
        }
        public string Details => $"{title}\n{Ui.Creator}: {creator}" + (_note.Length == 0 ? "" : $"\n{Ui.Note}: {_note}");
        public string DurationText => CourseRun.FormatPlayTime(Seconds);
        public string DateText => Started.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

        public static Row From(CourseRun run)
        {
            var code = run.Code.ToUpperInvariant().Replace('O', '0').Replace('I', '1');
            var mode = run.PlayedInEndless ? Ui.Endless : Ui.ModeName(run.Mode);
            var title = run.Title;
            var creator = run.Creator;
            if (string.IsNullOrWhiteSpace(title)) title = run.NamesPending ? Ui.TitlePending : Ui.TitleUnknown;
            if (string.IsNullOrWhiteSpace(creator)) creator = run.NamesPending ? Ui.Pending : "—";
            var result = run.ClearedAt.HasValue ? Ui.Cleared : CourseRun.ResultLabel(run.EndReason);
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
        Records.SizeChanged += (_, _) => FitColumns();
        Reload();
    }

    // A narrow table would squeeze every column. The title's tooltip keeps the two hidden values.
    private void FitColumns()
    {
        var visibility = Records.ActualWidth < 840 ? Visibility.Collapsed : Visibility.Visible;
        CreatorColumn.Visibility = NoteColumn.Visibility = visibility;
    }

    private void Reload_Click(object sender, RoutedEventArgs e) => Reload();

    internal void Reload()
    {
        if (!KeepMemo()) return;
        _rows = _tracking.ReadPlayHistory().Select(Row.From).ToList();
        ShowPage();
    }

    private void ShowPage()
    {
        if (!KeepMemo()) return;
        var selected = _memoRow?.Id;
        var query = Query.Text.Trim();
        var cleared = ClearedOnly.IsChecked == true;
        var endless = EndlessOnly.IsChecked == true;
        var matches = _rows.Where(row => (!cleared || row.Result == Ui.Cleared) &&
            (!endless || row.Mode == Ui.Endless) && row.Matches(query));
        var view = new ListCollectionView(matches.ToList());
        view.SortDescriptions.Add(new SortDescription(_sort, _direction));
        if (_sort != nameof(Row.Started))
            view.SortDescriptions.Add(new SortDescription(nameof(Row.Started), ListSortDirection.Descending));
        var pages = Math.Max(1, (view.Count + PageSize - 1) / PageSize);
        _page = Math.Clamp(_page, 0, pages - 1);
        var shown = view.Cast<Row>().Skip(_page * PageSize).Take(PageSize).ToList();
        Records.ItemsSource = shown;
        Records.SelectedItem = shown.FirstOrDefault(row => row.Id == selected);
        foreach (var c in Records.Columns) c.SortDirection = c.SortMemberPath == _sort ? _direction : null;
        CountLabel.Text = Ui.Matches(view.Count);
        PageLabel.Text = $"{_page + 1} / {pages}";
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
        if (row != null && row == _memoRow) return;
        NoteStatus.Text = "";
        if (!KeepMemo())
        {
            Records.SelectedItem = _memoRow;
            return;
        }
        _memoRow = row;
        CopyHistoryCode.IsEnabled = !string.IsNullOrWhiteSpace(row?.Code);
        CopyHistoryCode.ToolTip = CopyHistoryCode.IsEnabled ? row!.Code : Ui.ChooseRun;
        Memo.IsEnabled = row != null;
        MemoTarget.Text = row == null
            ? Ui.ChooseNote
            : $"{row.Title} ({Ui.RunNumber(row.Attempt.ToString())})";
        MemoCode.Text = row == null ? "" : CopyHistoryCode.IsEnabled ? row.Code : Ui.NoCode;
        MemoCode.Visibility = CopyHistoryCode.Visibility = row == null ? Visibility.Collapsed : Visibility.Visible;
        Memo.Text = row?.Note ?? "";
    }

    private void Memo_Left(object sender, KeyboardFocusChangedEventArgs e) => KeepMemo();
    private void Memo_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) KeepMemo();
    }

    // Returns false when the text could not be saved, so callers leave it on screen.
    internal bool KeepMemo()
    {
        if (_memoRow == null || Memo.Text == _memoRow.Note)
        {
            if (MemoError != null) SetMemoError(null);
            return true;
        }
        try
        {
            _tracking.SaveNote(_memoRow.Id, Memo.Text);
            _memoRow.Note = Memo.Text;
            SetMemoError(null);
            NoteStatus.Text = Ui.NoteSaved;
            return true;
        }
        catch (Exception ex)
        {
            SetMemoError(Ui.NoteFailure + MainWindow.SaveFailureHint(ex, Ui.HistoryFile));
            return false;
        }
    }

    private void SetMemoError(string? error)
    {
        NoteStatus.Text = error == null ? "" : Ui.NoteFailed;
        if (MemoError == error) return;
        MemoError = error;
        MemoErrorChanged?.Invoke();
    }

    private void CopyHistoryCode_Click(object sender, RoutedEventArgs e)
    {
        if (Records.SelectedItem is Row row && !string.IsNullOrWhiteSpace(row.Code))
            NoteStatus.Text = MainWindow.CopyText(row.Code, Ui.CopiedCode);
    }
}
