using System.Text.Json;
using Smm2ChallengeTracker.App.Models;

namespace Smm2ChallengeTracker.App.Services;

// All access is serialized by CourseTrackingService.
public sealed class CourseTracker
{
    public CourseTrackingData Data { get; }
    private DateTimeOffset? _runningSince;
    private DateTimeOffset? _activeSince;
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
    public string Activity { get; private set; } = "추적 대기";
    public CourseRun? Current => Data.Runs.FirstOrDefault(x => x.Id == Data.CurrentId);
    public bool Running => _runningSince.HasValue;
    public bool IsCourseActive { get; private set; }
    public CourseTracker(CourseTrackingData? data = null)
    {
        Data = data ?? new();
        if (Data.LifePoints.Count == 0)
            foreach (var item in Data.EndlessHistory)
                RecordLife(item.At, item.Lives, item.Clears);
        // Stored runs are history, not evidence of a currently visible course.
        Data.CurrentId = null;
    }
    private bool _entryClearCheckPending = true;
    private bool _unidentifiedStart;
    private int? _clearCandidate;
    public bool ShouldReadEndlessClears => Data.ClearOcrPending || _entryClearCheckPending;

    public void ObserveEndlessClearScreen(int? clears, DateTimeOffset at)
    {
        var afterClear = Data.ClearOcrPending;
        if (!ShouldReadEndlessClears) return;
        var candidate = _clearCandidate;
        _clearCandidate = null;
        if (!candidate.HasValue && Data.EndlessClearsUpdatedAt.HasValue &&
            clears is >= 0 and <= 999999 && Math.Abs(clears.Value - Data.EndlessClears) >= 3)
        {
            _clearCandidate = clears;
            return;
        }
        if (afterClear || candidate.HasValue)
        {
            Data.ClearOcrPending = false;
            _entryClearCheckPending = false;
        }
        var lower = Data.EndlessClearsUpdatedAt.HasValue && clears < Data.EndlessClears;
        if ((candidate.HasValue && candidate != clears) ||
            clears is not (>= 0 and <= 999999) || (lower && (afterClear || clears != 0)))
        {
            if (afterClear && Data.EndlessClearsSource == "클리어 +1 (화면 확인 대기)")
                Data.EndlessClearsSource = "클리어 +1 (직전 값 유지)";
            return;
        }
        _entryClearCheckPending = false;
        ObserveEndless(null, clears, at, afterClear ? "클리어 후 화면 OCR" : "어마챌 진입 OCR");
    }

    public void SetEndlessClears(int value, DateTimeOffset at, bool fromOcr)
    {
        if (value < 0 || value > 999999) throw new ArgumentOutOfRangeException(nameof(value), "0~999999 사이로 입력하세요.");
        _clearCandidate = null;
        Data.EndlessClears = value; Data.EndlessClearsUpdatedAt = at;
        Data.EndlessClearsSource = fromOcr ? "OCR" : "수동";
        if (fromOcr) { Data.IsEndless = true; Data.ClearOcrPending = false; _entryClearCheckPending = false; }
        RecordProgress(at, Data.EndlessClearsSource);
    }
    public void ObserveEndless(int? lives, int? clears, DateTimeOffset at, string source)
    {
        Data.IsEndless = true;
        if (IsCourseActive && Current is { } active) { active.PlayedInEndless = true; active.Mode = "어마챌"; }
        if (lives is >= 0 and <= 999)
        {
            Data.EndlessLives = lives; Data.EndlessLivesUpdatedAt = at;
            Data.EndlessLivesSource = source; Data.LivesAwaitingObservation = false;
            if (IsCourseActive && Current is { } current) { current.Lives = lives; current.Mode = "어마챌"; }
        }
        if (clears is >= 0 and <= 999999)
        {
            Data.EndlessClears = clears.Value; Data.EndlessClearsUpdatedAt = at;
            Data.EndlessClearsSource = source; Data.ClearOcrPending = false;
        }
        if (lives.HasValue || clears.HasValue) RecordProgress(at, source);
    }
    private void RecordLife(DateTimeOffset at, int? lives, int? clears)
    {
        if (lives is int value && Data.LifePoints.LastOrDefault()?.Lives != value)
            Data.LifePoints.Add(new(at, value, clears));
    }
    private void RecordProgress(DateTimeOffset at, string source)
    {
        int? clears = Data.EndlessClearsUpdatedAt.HasValue ? Data.EndlessClears : null;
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
        if (IsCourseActive && Current is { } current)
        { current.EndedAt = at; current.EndReason = reason; if (cleared) current.ClearedAt = at; }
        IsCourseActive = false; Data.CurrentId = null; Activity = reason;
    }
    private static string CodeKey(string code) => code.ToUpperInvariant().Replace('O','0').Replace('I','1');
    public void Apply(CourseSignal signal, DateTimeOffset at, CourseInfo? info = null)
    {
        if (signal is CourseSignal.MainMenu or CourseSignal.Start or CourseSignal.Suspend or CourseSignal.Clear)
            _clearCandidate = null;
        if (signal == CourseSignal.MainMenu)
        { EndCourse(at, "메인 메뉴"); Data.IsEndless = false; Data.ClearOcrPending = false; _entryClearCheckPending = true; return; }
        if (signal is CourseSignal.EndlessMap or CourseSignal.EndlessLobby)
        {
            if (IsCourseActive) EndCourse(at, "어마챌 코스 이동");
            Data.IsEndless = true;
            Activity = signal == CourseSignal.EndlessMap ? "어마챌 코스 이동" : "어마챌 코스 선택";
            return;
        }
        if (signal == CourseSignal.Suspend)
        { Data.IsEndless = true; EndCourse(at, "어마챌 중단 · 코스 종료"); return; }
        if (signal == CourseSignal.HudRestart)
        {
            // The native detector reports the original fade timestamp, sometimes after a map change.
            if (Running && _activeSince is { } started && at >= started && Current is { } run)
                CountDeath(run, at);
            return;
        }
        if (signal == CourseSignal.Start)
        {
            _unidentifiedStart = info is null || string.IsNullOrEmpty(info.Code) || CourseVision.ParseCode(info.Code) != info.Code;
            if (_unidentifiedStart || info is null)
            { Activity = "맵 정보 재확인 중 (현재 기록 유지)"; return; }
            // Session state and historical participation do not identify the current play mode.
            Data.IsEndless = info.Mode == "어마챌";
            if (!Data.IsEndless) _entryClearCheckPending = true;
            var codeKey = CodeKey(info.Code);
            var sameRun = IsCourseActive && Current is { } active && CodeKey(active.Code) == codeKey;
            var previous = Data.Runs.LastOrDefault(x => CodeKey(x.Code) == codeKey);
            var run = sameRun ? Current : previous?.ClearedAt is null ? previous : null;
            if (!sameRun && IsCourseActive) EndCourse(at, "다른 코스 시작");
            else Pause(at);
            if (run is null)
            {
                run = new CourseRun { Code = info.Code, StartedAt = at,
                    Attempt = Data.Runs.Count(x => CodeKey(x.Code) == codeKey && x.ClearedAt.HasValue) + 1 };
                Data.Runs.Add(run);
            }
            if (!string.IsNullOrWhiteSpace(info.Title)) run.Title = info.Title;
            run.EndedAt = null; run.EndReason = "";
            if (!string.IsNullOrWhiteSpace(info.Creator)) run.Creator = info.Creator;
            run.PlayedInEndless |= Data.IsEndless || run.Mode == "어마챌";
            run.Mode = Data.IsEndless ? "어마챌" : "일반";
            var observedLives = info.Lives;
            // A held/re-entered start card can still display the lives before the death.
            if (previous?.Id == run.Id && Data.LivesAwaitingObservation &&
                observedLives > Data.EndlessLives) observedLives = null;
            run.Lives = Data.IsEndless ? observedLives ?? Data.EndlessLives ?? run.Lives : null;
            _activeSince ??= at;
            Data.CurrentId = run.Id; _runningSince = at; IsCourseActive = true;
            if (Data.IsEndless && observedLives.HasValue) ObserveEndless(observedLives, null, at, "시작 화면 OCR");
            Activity = "코스 시작"; return;
        }
        if (!IsCourseActive || Current is null) return;
        switch (signal)
        {
            case CourseSignal.Exit: EndCourse(at, "코스 나감"); break;
            case CourseSignal.Clear:
                if (_unidentifiedStart)
                {
                    EndCourse(at, "맵 미확인으로 클리어 집계 제외");
                    break;
                }
                if (Data.IsEndless && Current.Mode == "어마챌")
                {
                    Data.EndlessClears = Math.Min(999999, Data.EndlessClears + 1);
                    Data.EndlessClearsSource = "클리어 +1 (화면 확인 대기)";
                    Data.EndlessClearsUpdatedAt = at;
                    Data.ClearOcrPending = true;
                    _entryClearCheckPending = false;
                    // Bonus lives vary from 0 to 3. Only an observed count replaces lives.
                    Data.LivesAwaitingObservation = true; RecordProgress(at, "클리어 +1");
                }
                EndCourse(at, "코스 클리어!", cleared: true); break;
            case CourseSignal.PauseMenu: Activity = "일시정지 메뉴"; break;
            case CourseSignal.Playing when Running: Activity = "플레이 중"; break;
        }
    }
    public void Pause(DateTimeOffset at)
    {
        if (Current is not null) Current.ElapsedSeconds = Elapsed(at);
        _runningSince = null;
    }
    public void Stop(DateTimeOffset at, string reason = "추적 중지") { Pause(at); _activeSince = null; _clearCandidate = null; Activity = reason; }
    public void Resume(DateTimeOffset at)
    { if (IsCourseActive && Current is not null && !Running) { _runningSince = _activeSince = at; Activity = "추적 재개"; } }
    public CourseTrackingData Checkpoint(DateTimeOffset at)
    {
        var copy = JsonSerializer.Deserialize<CourseTrackingData>(JsonSerializer.Serialize(Data))!;
        var current = copy.Runs.FirstOrDefault(x => x.Id == copy.CurrentId);
        if (current is not null) current.ElapsedSeconds = Elapsed(at);
        return copy;
    }
}
