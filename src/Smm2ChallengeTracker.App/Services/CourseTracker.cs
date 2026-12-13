using System.Text.Json;
using Smm2ChallengeTracker.App.Models;

namespace Smm2ChallengeTracker.App.Services;

// All access is serialized by CourseTrackingService.
public sealed class CourseTracker
{
    public CourseTrackingData Data { get; }
    private DateTimeOffset? _runningSince;
    private DateTimeOffset? _activeSince;

    private DateTimeOffset? _unidentifiedStart;
    private readonly List<DateTimeOffset> _unassignedDeaths = [];
    private CourseInfo? _clearedCourse;
    private int? _gapCandidate;
    private DateTimeOffset _manualAt;

    public string Activity { get; private set; } = "캡처 대기";
    public CourseRun? Current => Data.Runs.FirstOrDefault(x => x.Id == Data.CurrentId);
    public bool Running => _runningSince.HasValue;
    public bool IsCourseActive { get; private set; }
    public CourseTracker(CourseTrackingData? data = null)
    {
        Data = data ?? new();
        // A manual correction in a legacy save was already verified by the operator.
        if (Data.EndlessClearsSource == "수동" && Data.EndlessClearsUpdatedAt.HasValue)
            Data.EndlessClearsConfirmed = true;
        if (Data.LifePoints.Count == 0)
            foreach (var item in Data.EndlessHistory)
                RecordLife(item.At, item.Lives, item.Clears);
        // Stored runs are history, not evidence of a currently visible course.
        Data.CurrentId = null;
    }
    internal bool HasConfirmedClears => Data.EndlessClearsConfirmed &&
        Data.EndlessClearsUpdatedAt.HasValue && Data.EndlessClears is >= 0 and <= 999999;
    internal string MapWarning { get; private set; } = "";
    internal int? SuggestedClears { get; private set; }

    public void ObserveClock(int seconds)
    {
        if (Running && Current is { TimeLimit: null } run && seconds is >= 5 and <= 500)
            run.TimeLimit = ((seconds + 5) / 10) * 10;
    }

    private void CountDeath(CourseRun run, DateTimeOffset at)
    {
        run.Deaths++;
        if (Data.IsEndless && Data.EndlessLives is { } lives)
        {
            Data.EndlessLives = Math.Max(0, lives - 1);
            run.Lives = Data.EndlessLives;
            Data.EndlessLivesSource = "사망 -1 (화면 확인 대기)";
            Data.EndlessLivesUpdatedAt = at;
            Data.LivesAwaitingObservation = true;
            RecordProgress(at, Data.EndlessLivesSource);
        }
        Activity = "사망";
    }

    private void ResetMapReview()
    {
        _gapCandidate = null;
        SuggestedClears = null;
        MapWarning = "";
    }

    internal void ObserveMap(MapResult result, DateTimeOffset at)
    {
        // A delayed event or held map cannot undo a correction made in the UI.
        if (result.Since <= _manualAt) return;
        if (!result.Value.HasValue || (result.Partial &&
            (!HasConfirmedClears || result.Value.Value - Data.EndlessClears is not (0 or 1))))
        {
            if (!Data.IsEndless) return;
            ResetMapReview();
            if (!HasConfirmedClears)
                MapWarning = "클리어 수를 확인하지 못했습니다. 다음 지도에서 다시 확인합니다.";
            else if (result.Conflict)
                MapWarning = "지도에서 읽은 숫자가 서로 달라 기존 값을 유지합니다.";
            else
                MapWarning = "지도 숫자를 읽을 수 없어 기존 값을 유지합니다.";
            return;
        }
        int value = result.Value.Value;
        if (value is < 0 or > 999999) return;
        var delta = value - Data.EndlessClears;
        var verifiedGap = result.Both && _gapCandidate.HasValue && value == _gapCandidate + 1;
        if (HasConfirmedClears && delta is not (0 or 1) && !verifiedGap)
        {
            // Only two separate, dual-position maps can bridge a small lost gap.
            // A repeated outlier, a decrease or a new run needs an operator.
            _gapCandidate = result.Both && delta is 2 or 3 ? value : null;
            SuggestedClears = value;
            MapWarning = $"지도에서 {value}클을 읽었습니다. 방송에는 {Data.EndlessClears}클이 표시됩니다.";
            return;
        }
        Data.IsEndless = true;
        ConfirmClears(value, at, verifiedGap ? "연속 지도 확인" : "어마챌 지도 확인");
    }

    internal bool ResolveMap(int candidate, bool accept, DateTimeOffset at)
    {
        // The warning may have changed while the operator was reading it.
        if (!Data.IsEndless || SuggestedClears != candidate) return false;
        if (accept)
            SetEndlessClears(candidate, at);
        else
        {
            _manualAt = at;
            ResetMapReview();
        }
        return true;
    }

    internal void SetEndlessClears(int value, DateTimeOffset at)
    {
        if (value is < 0 or > 999999)
            throw new ArgumentOutOfRangeException(nameof(value), "0~999999 사이로 입력하세요.");

        _manualAt = at;
        ConfirmClears(value, at, "수동");
    }

    private void ConfirmClears(int value, DateTimeOffset at, string source)
    {
        ResetMapReview();
        Data.EndlessClears = value;
        Data.EndlessClearsUpdatedAt = at;
        Data.EndlessClearsSource = source;
        Data.EndlessClearsConfirmed = true;
        Data.ClearOcrPending = false;
        RecordProgress(at, source);
    }

    // A life indicator identifies the mode even when a digit is covered.
    // Only ObserveMap and a manual correction can change the clear count.
    internal void ObserveLives(int? lives, DateTimeOffset at, string source)
    {
        Data.IsEndless = true;
        var run = IsCourseActive ? Current : null;
        if (run != null)
        {
            run.PlayedInEndless = true;
            run.Mode = "어마챌";
        }
        if (lives is not (>= 0 and <= 999)) return;

        Data.EndlessLives = lives;
        Data.EndlessLivesUpdatedAt = at;
        Data.EndlessLivesSource = source;
        Data.LivesAwaitingObservation = false;
        if (run != null) run.Lives = lives;
        RecordProgress(at, source);
    }

    private void RecordLife(DateTimeOffset at, int? lives, int? clears)
    {
        if (lives is int value && Data.LifePoints.LastOrDefault()?.Lives != value)
            Data.LifePoints.Add(new(at, value, clears));
    }
    private void RecordProgress(DateTimeOffset at, string source)
    {
        int? clears = HasConfirmedClears ? Data.EndlessClears : null;
        RecordLife(at, Data.EndlessLives, clears);
        var last = Data.EndlessHistory.LastOrDefault();
        if (last is not null && last.Lives == Data.EndlessLives && last.Clears == clears && last.Source == source) return;
        Data.EndlessHistory.Add(new(at, Data.EndlessLives, clears, source, Current?.Code));
    }
    public double Elapsed(DateTimeOffset at) => (Current?.ElapsedSeconds ?? 0) +
        (_runningSince is { } since ? Math.Max(0, (at - since).TotalSeconds) : 0);
    private void EndCourse(DateTimeOffset at, string reason, bool cleared = false)
    {
        Pause(at);
        _activeSince = null;
        _unidentifiedStart = null;
        _unassignedDeaths.Clear();
        if (IsCourseActive && Current is { } current)
        {
            current.EndedAt = at;
            current.EndReason = reason;
            if (cleared) current.ClearedAt = at;
        }
        IsCourseActive = false;
        Data.CurrentId = null;
        Activity = reason;
    }

    private static string CodeKey(string code) => code.ToUpperInvariant().Replace('O', '0').Replace('I', '1');

    public void Apply(CourseSignal signal, DateTimeOffset at, CourseInfo? info = null)
    {
        if (signal == CourseSignal.PlayAgain)
        {
            if (!IsCourseActive && !Data.IsEndless && _clearedCourse is { } course)
                Apply(CourseSignal.Start, at, course);
            return;
        }
        if (signal is CourseSignal.Start or CourseSignal.MainMenu or CourseSignal.EndlessMap or
            CourseSignal.EndlessLobby or CourseSignal.Suspend or CourseSignal.Exit)
            _clearedCourse = null;
        if (signal == CourseSignal.MainMenu)
        {
            EndCourse(at, "메인 메뉴");
            Data.IsEndless = false;
            Data.ClearOcrPending = false;
            ResetMapReview();
            return;
        }
        if (signal is CourseSignal.EndlessMap or CourseSignal.EndlessLobby)
        {
            if (IsCourseActive) EndCourse(at, "어마챌 맵 이동");
            Data.IsEndless = true;
            Activity = signal == CourseSignal.EndlessMap ? "어마챌 맵 이동" : "어마챌 맵 선택";
            return;
        }
        if (signal == CourseSignal.Suspend)
        {
            Data.IsEndless = true;
            EndCourse(at, "어마챌 중단");
            return;
        }
        if (signal == CourseSignal.HudRestart)
        {
            // The native detector reports the original fade timestamp, sometimes after a map change.
            // Retain the last visible run while retrying its identity, but
            // don't charge it for actions on an unreadable new course.
            if (!Running || _activeSince is not { } started || at < started || Current is not { } run)
                return;
            if (_unidentifiedStart is { } unknown && at >= unknown)
                _unassignedDeaths.Add(at);
            else
                CountDeath(run, at);
            return;
        }
        if (signal == CourseSignal.Start)
        {
            StartCourse(info, at);
            return;
        }
        if (!IsCourseActive || Current is null) return;
        switch (signal)
        {
            case CourseSignal.Exit:
                EndCourse(at, "맵 나감");
                break;
            case CourseSignal.Clear:
                if (_unidentifiedStart.HasValue)
                {
                    EndCourse(at, "맵 미확인으로 클리어 집계 제외");
                    break;
                }
                if (Data.IsEndless && Current.Mode == "어마챌")
                {
                    // The clear banner closes this run. Only the purple map
                    // establishes the challenge total and any bonus lives.
                    Data.ClearOcrPending = true;
                    Data.LivesAwaitingObservation = true;
                }
                if (!Data.IsEndless && Current.Mode == "일반")
                    _clearedCourse = new(Current.Code, Current.Title, Current.Creator, Current.Mode, null);
                EndCourse(at, "맵 클리어!", cleared: true);
                break;
            case CourseSignal.PauseMenu:
                Activity = "일시 정지 메뉴";
                break;
            case CourseSignal.Playing when Running:
                Activity = "플레이 중";
                break;
        }
    }

    private void StartCourse(CourseInfo? info, DateTimeOffset at)
    {
        if (info is null || string.IsNullOrEmpty(info.Code) || CourseVision.ParseCode(info.Code) != info.Code)
        {
            _unidentifiedStart ??= at;
            Activity = "맵 정보 확인 중";
            return;
        }

        _unidentifiedStart = null;
        // Only the current title determines the mode. The life indicator
        // can still arrive after the code and correct this observation.
        Data.IsEndless = info.Mode == "어마챌";
        var key = CodeKey(info.Code);
        var previous = Data.Runs.LastOrDefault(x => CodeKey(x.Code) == key);
        var sameRun = IsCourseActive && Current is { } active && CodeKey(active.Code) == key;
        var run = sameRun ? Current : previous?.ClearedAt is null ? previous : null;
        if (IsCourseActive && !sameRun)
        {
            EndCourse(at, "다른 맵 시작");
        }
        else
        {
            if (sameRun && run != null)
            {
                foreach (var death in _unassignedDeaths)
                    CountDeath(run, death);
            }
            Pause(at);
        }
        _unassignedDeaths.Clear();
        if (run is null)
        {
            run = new CourseRun
            {
                Code = info.Code,
                StartedAt = at,
                Attempt = Data.Runs.Count(x => CodeKey(x.Code) == key && x.ClearedAt.HasValue) + 1
            };
            Data.Runs.Add(run);
        }

        run.UpdateNames(info.Title, info.Creator);
        run.EndedAt = null;
        run.EndReason = "";
        run.PlayedInEndless |= Data.IsEndless || run.Mode == "어마챌";
        run.Mode = Data.IsEndless ? "어마챌" : "일반";

        // A reappearing card can show the life count from before the death.
        var lives = info.Lives;
        if (previous?.Id == run.Id && Data.LivesAwaitingObservation && lives > Data.EndlessLives)
            lives = null;
        run.Lives = Data.IsEndless ? lives ?? Data.EndlessLives ?? run.Lives : null;
        _activeSince ??= at;
        Data.CurrentId = run.Id;
        _runningSince = at;
        IsCourseActive = true;
        if (Data.IsEndless && lives.HasValue)
            ObserveLives(lives, at, "시작 화면 확인");
        Activity = "맵 시작";
    }

    public void Pause(DateTimeOffset at)
    {
        if (Current is not null) Current.ElapsedSeconds = Elapsed(at);
        _runningSince = null;
    }

    public void Stop(DateTimeOffset at, string reason = "캡처 중지")
    {
        Pause(at);
        _activeSince = null;
        _gapCandidate = null;
        _clearedCourse = null;
        Activity = reason;
    }

    public void Resume(DateTimeOffset at)
    {
        if (!IsCourseActive || Current is null || Running) return;
        _runningSince = _activeSince = at;
        Activity = "캡처 재개";
    }

    public CourseTrackingData Checkpoint(DateTimeOffset at)
    {
        var copy = JsonSerializer.Deserialize<CourseTrackingData>(JsonSerializer.Serialize(Data))!;
        var current = copy.Runs.FirstOrDefault(x => x.Id == copy.CurrentId);
        if (current is not null) current.ElapsedSeconds = Elapsed(at);
        return copy;
    }
}
