using System.IO;
using System.Text.Json;
using Smm2ChallengeTracker.App.Models;

namespace Smm2ChallengeTracker.App.Services;

internal static class VideoReplayVerification
{
    internal static async Task<bool> RunAsync(string folder, string reportPath)
    {
        var vision = new CourseVision(); var filter = new CourseSignalFilter(); var tracker = new CourseTracker();
        var settings = new CourseConnectionSettings();
        using var detector = new HudDeathDetector(500);
        var events = new List<object>(); var failures = new List<string>();
        var rawEvents = new List<object>(); var previousRaw = CourseSignal.Unknown; var previous = CourseSignal.Unknown;
        var origin = new DateTimeOffset(2026, 9, 23, 0, 0, 0, TimeSpan.Zero);
        var lastScore = -10.0; var frames = 0; var milliseconds = new List<double>();
        foreach (var path in Directory.GetFiles(folder, "*.jpg").OrderBy(x => x, StringComparer.Ordinal))
        {
            var seconds = double.Parse(Path.GetFileNameWithoutExtension(path), System.Globalization.CultureInfo.InvariantCulture);
            var frame = GameFrame.Decode(await File.ReadAllBytesAsync(path)); frames++;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var restart in detector.Observe(frame, origin.AddSeconds(seconds)))
            {
                tracker.Apply(CourseSignal.HudRestart, restart);
                events.Add(new { seconds = (restart - origin).TotalSeconds, signal = "HudRestart", code = tracker.Current?.Code, deaths = tracker.Current?.Deaths });
            }
            var detection = vision.Detect(frame); milliseconds.Add(clock.Elapsed.TotalMilliseconds);
            if (detection.Signal != previousRaw)
            { rawEvents.Add(new { seconds, signal = detection.Signal.ToString(), detection.Score }); previousRaw = detection.Signal; }
            var signal = filter.Filter(detection.Signal, detector.IsDark, origin.AddSeconds(seconds));
            if (signal is CourseSignal.Death or CourseSignal.Restart) continue;
            var scoreScreen = signal is CourseSignal.EndlessMap or CourseSignal.EndlessLobby;
            if (signal == CourseSignal.Unknown || (signal == previous && signal is not (CourseSignal.Death or CourseSignal.Restart) &&
                !(scoreScreen && seconds-lastScore >= 1))) continue;
            var at = origin.AddSeconds(seconds); CourseInfo? info = null;
            if (signal == CourseSignal.Start)
            {
                try { info = await vision.ReadCourseAsync(frame, detection.Endless, settings, CancellationToken.None); }
                catch (Exception ex) { tracker.Apply(signal, at); failures.Add($"{seconds}: {ex.Message}"); continue; }
            }
            tracker.Apply(signal, at, info);
            if (scoreScreen)
            {
                lastScore = seconds;
                try
                {
                    if (tracker.ShouldReadEndlessClears)
                    {
                        int? clears = null;
                        try { clears = await vision.ReadEndlessClearsAsync(frame, settings, CancellationToken.None); }
                        finally { tracker.ObserveEndlessClearScreen(clears, at); }
                    }
                    var lives = await vision.ReadEndlessLivesAsync(frame, settings, CancellationToken.None);
                    tracker.ObserveEndless(lives, null, at, "영상 OCR");
                }
                catch (Exception ex) { failures.Add($"{seconds}: {ex.Message}"); }
            }
            events.Add(new { seconds, signal = signal.ToString(), info, tracker.Activity, tracker.IsCourseActive,
                tracker.Data.IsEndless, tracker.Data.EndlessLives, tracker.Data.EndlessClears });
            previous = signal;
        }
        var data = tracker.Checkpoint(origin.AddSeconds(357.5));
        await File.WriteAllTextAsync(reportPath, JsonSerializer.Serialize(new { verifiedAt = DateTimeOffset.Now,
            frames, averageDetectionMs = milliseconds.Average(), maximumDetectionMs = milliseconds.Max(),
            rawEvents, events, data, errors = failures }, new JsonSerializerOptions { WriteIndented = true }));
        return failures.Count == 0;
    }
}
