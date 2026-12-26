namespace Smm2ChallengeTracker.App.Models;

internal sealed record OverlayMetric(string Key, string Name, string Sample, bool Animated = false);

internal static class OverlayMetrics
{
    internal static readonly IReadOnlyList<OverlayMetric> Kinds =
    [
        new("course-time", Ui.PlayTime, "00:12:34", Animated: true),
        new("course-code", Ui.Code, "ABC-123-XYZ", Animated: true),
        new("course-clears", Ui.EndlessClears, "50"),
        new("course-deaths", Ui.Deaths, "8", Animated: true),
        new("course-title", Ui.Title, Ui.SampleTitle, Animated: true),
        new("course-creator", Ui.Creator, Ui.SampleMaker, Animated: true),
        new("course-status", Ui.Status, Ui.Playing),
        new("course-mode", Ui.Mode, Ui.Endless),
        new("course-attempt", Ui.Attempt, Ui.SampleAttempt),
        new("course-lives", Ui.Lives, "9"),
        new("course-note", Ui.Warning, Ui.CheckVideo),
        new("course-source", Ui.Source, Ui.CaptureCard)
    ];

    internal static OverlayMetric? Find(string key) => Kinds.FirstOrDefault(item => item.Key == key);
}
