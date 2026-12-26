namespace Smm2ChallengeTracker.App.Models;

internal static class OverlayFonts
{
    public const string NotoSansKR = "Noto Sans KR";
    public const string Pretendard = "Pretendard";

    // Old layouts and presets have no font property.
    public static string Resolve(string? name) => name == Pretendard ? Pretendard : NotoSansKR;
}

public enum CourseSignal
{
    Unknown, Playing, Start, Restart, Exit, Clear, EndlessMap, Death,
    MainMenu, EndlessLobby, Suspend, PauseMenu, Fade, HudRestart, PlayAgain
}

public sealed record CourseInfo(string Code, string Title, string Creator, string Mode, int? Lives);
public sealed class CourseRun
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Code { get; set; } = "";
    public string Title { get; set; } = "";
    public string Creator { get; set; } = "";
    // Only snapshot copies carry the worker's transient state.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool NamesPending { get; internal set; }
    public string Mode { get; set; } = "미확인";
    public string Note { get; set; } = "";
    public bool PlayedInEndless { get; set; }
    public int Attempt { get; set; } = 1;
    public int Deaths { get; set; }
    // Preserve historical values. Restart detection uses the timer image directly.
    public int? TimeLimit { get; set; }
    public int? Lives { get; set; }
    public double ElapsedSeconds { get; set; }
    public DateTimeOffset? ClearedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public string EndReason { get; set; } = "";

    // Older histories use "코스" for the same events.
    internal static string ResultLabel(string? reason) => reason switch
    {
        "어마챌 중단" => Ui.Suspended,
        "다른 코스 시작" or "어마챌 코스 이동" or "다른 맵 시작" or "어마챌 맵 이동" => Ui.Moved,
        "코스 나감" or "맵 나감" => Ui.Exited,
        "맵 미확인으로 클리어 집계 제외" => Ui.Unknown,
        _ => Ui.Incomplete
    };

    public DateTimeOffset StartedAt { get; set; }
    internal CourseRun Copy() => (CourseRun)MemberwiseClone();
    public string DisplayTitle => Attempt <= 1 || string.IsNullOrWhiteSpace(Title)
        ? Title : $"{Title} ({Attempt}회차)";

    internal static string FormatPlayTime(double seconds)
    {
        long total = (long)Math.Max(0, seconds);
        return $"{total / 3600:00}:{total / 60 % 60:00}:{total % 60:00}";
    }

    internal void UpdateNames(string title, string creator)
    {
        if (!string.IsNullOrWhiteSpace(title)) Title = title.Trim();
        if (!string.IsNullOrWhiteSpace(creator)) Creator = creator.Trim();
    }
}
public sealed class CourseTrackingData
{
    public Dictionary<string, string> OverlayDirections { get; set; } = new();
    public Dictionary<string, double> OverlayFontPoints { get; set; } = new();
    public List<CourseOverlayElement> OverlayLayout { get; set; } = [];
    public string OverlayFont { get; set; } = OverlayFonts.NotoSansKR;
    public int OverlayWidth { get; set; } = 1920;
    public int OverlayHeight { get; set; } = 1080;
    public List<CourseRun> Runs { get; set; } = [];
    public string? CurrentId { get; set; }
    public bool IsEndless { get; set; }
    public int EndlessClears { get; set; }
    public string EndlessClearsSource { get; set; } = "초기값";
    public DateTimeOffset? EndlessClearsUpdatedAt { get; set; }
    // Older saves may contain a pending +1 or a misread extra digit.
    // Preserve the stored number while waiting for the first verified map.
    public bool EndlessClearsConfirmed { get; set; }
    public bool ClearOcrPending { get; set; }
    public int? EndlessLives { get; set; }
    public string EndlessLivesSource { get; set; } = "미확인";
    public DateTimeOffset? EndlessLivesUpdatedAt { get; set; }
    public bool LivesAwaitingObservation { get; set; }
    public List<LifePoint> LifePoints { get; set; } = [];
    public List<EndlessProgress> EndlessHistory { get; set; } = [];

    internal CourseTrackingData Copy()
    {
        var copy = (CourseTrackingData)MemberwiseClone();
        copy.OverlayDirections = new(OverlayDirections);
        copy.OverlayFontPoints = new(OverlayFontPoints);
        copy.OverlayLayout = OverlayLayout.ConvertAll(item => item.Copy());
        copy.Runs = Runs.ConvertAll(run => run.Copy());
        // These two histories contain immutable records.
        copy.LifePoints = new(LifePoints);
        copy.EndlessHistory = new(EndlessHistory);
        return copy;
    }
}
public sealed record LifePoint(DateTimeOffset At, int Lives, int? Clears);
public sealed record EndlessProgress(DateTimeOffset At, int? Lives, int? Clears, string Source, string? CourseCode);
public sealed class CourseOverlayElement
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    internal CourseOverlayElement Copy() => (CourseOverlayElement)MemberwiseClone();
    public string Kind { get; set; } = "course-time";
    public double X { get; set; } = 40;
    public double Y { get; set; } = 40;
    public double Width { get; set; } = 650;
    public double Height { get; set; } = 180;
    public double FontPoints { get; set; } = 64;
    public bool AutoSize { get; set; }
    public bool Center { get; set; }
    public bool AlignRight { get; set; }
}
public sealed record CourseConnectionSettings
{
    public string DisplayLanguage { get; set; } = "system";
    public string Address { get; set; } = "ws://127.0.0.1:4455";
    public string SourceName { get; set; } = "";
    public string TesseractPath { get; set; } = @"C:\Program Files\Tesseract-OCR\tesseract.exe";
    public string Languages { get; set; } = "jpn+kor+eng";
    public string ImagePath { get; set; } = "";
    public int CaptureIntervalMs { get; set; } = 500;
    public bool DetectShortFades { get; set; }
    public bool UseWizul { get; set; }
}
