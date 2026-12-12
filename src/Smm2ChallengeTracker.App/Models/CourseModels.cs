namespace Smm2ChallengeTracker.App.Models;

public enum CourseSignal { Unknown, Playing, Start, Restart, Exit, Clear, EndlessMap, Death, MainMenu, EndlessLobby, Suspend, PauseMenu, Fade, HudRestart }
public sealed record CourseInfo(string Code, string Title, string Creator, string Mode, int? Lives);
public sealed class CourseRun
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Code { get; set; } = "";
    public string Title { get; set; } = "";
    public string Creator { get; set; } = "";
    public string Mode { get; set; } = "미확인";
    public string Note { get; set; } = "";
    public bool PlayedInEndless { get; set; }
    public int Attempt { get; set; } = 1;
    public int Deaths { get; set; }
    public int? TimeLimit { get; set; }
    public int? Lives { get; set; }
    public double ElapsedSeconds { get; set; }
    public DateTimeOffset? ClearedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public string EndReason { get; set; } = "";
    public DateTimeOffset StartedAt { get; set; }
    internal CourseRun Copy() => (CourseRun)MemberwiseClone();
    public string DisplayTitle => Attempt <= 1 ? Title : $"{Title} ({Attempt}회차)";
}
public sealed class CourseTrackingData
{
    public Dictionary<string, string> OverlayDirections { get; set; } = new();
    public Dictionary<string, double> OverlayFontPoints { get; set; } = new();
    public List<CourseOverlayElement> OverlayLayout { get; set; } = [];
    public int OverlayWidth { get; set; } = 1920;
    public int OverlayHeight { get; set; } = 1080;
    public List<CourseRun> Runs { get; set; } = [];
    public string? CurrentId { get; set; }
    public bool IsEndless { get; set; }
    public int EndlessClears { get; set; }
    public string EndlessClearsSource { get; set; } = "초기값";
    public DateTimeOffset? EndlessClearsUpdatedAt { get; set; }
    public bool ClearOcrPending { get; set; }
    public int? EndlessLives { get; set; }
    public string EndlessLivesSource { get; set; } = "미확인";
    public DateTimeOffset? EndlessLivesUpdatedAt { get; set; }
    public bool LivesAwaitingObservation { get; set; }
    public List<LifePoint> LifePoints { get; set; } = [];
    public List<EndlessProgress> EndlessHistory { get; set; } = [];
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
}
public sealed class CourseConnectionSettings
{
    public string Address { get; set; } = "ws://127.0.0.1:4455";
    public string SourceName { get; set; } = "";
    public string TesseractPath { get; set; } = @"C:\Program Files\Tesseract-OCR\tesseract.exe";
    public string Languages { get; set; } = "jpn+kor+eng";
    public string ImagePath { get; set; } = "";
    public int CaptureIntervalMs { get; set; } = 500;
}
