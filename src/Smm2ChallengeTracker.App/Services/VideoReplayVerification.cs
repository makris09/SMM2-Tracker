using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using Smm2ChallengeTracker.App.Models;

namespace Smm2ChallengeTracker.App.Services;

internal static class VideoReplayVerification
{
    private static double Timestamp(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        if (!double.TryParse(name, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) ||
            !double.IsFinite(seconds) || seconds < 0)
            throw new InvalidDataException($"파일 이름에 초 단위 시각을 적으세요. {Path.GetFileName(path)}");
        return seconds;
    }

    internal static async Task<bool> RunAsync(string folder, string reportPath)
    {
        var input = Directory.EnumerateFiles(folder)
            .Where(path => Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".jpeg")
            .Select(path => (Path: path, Seconds: Timestamp(path)))
            .OrderBy(x => x.Seconds)
            .ToArray();
        if (input.Length == 0)
            throw new InvalidDataException("초 단위 시각을 파일 이름으로 쓴 JPG 이미지가 없습니다.");

        var gaps = input.Zip(input.Skip(1), (first, next) => next.Seconds - first.Seconds).Order().ToArray();
        if (gaps.Length > 0 && gaps[0] <= 0)
            throw new InvalidDataException("같은 시각을 가리키는 이미지가 두 개 이상 있습니다.");
        int interval = gaps.Length == 0 ? 500 : (int)Math.Clamp(Math.Round(gaps[gaps.Length / 2] * 1000), 1, 10000);

        var vision = new CourseVision();
        var filter = new CourseSignalFilter();
        var tracker = new CourseTracker();
        var settings = CourseVerification.TestSettings();
        settings.CaptureIntervalMs = interval;
        using var capture = new CaptureSession(vision, interval);
        var events = new List<object>();
        var rawEvents = new List<object>();
        var failures = new List<string>();
        var previousRaw = CourseSignal.Unknown;
        var previous = CourseSignal.Unknown;
        var origin = DateTimeOffset.UnixEpoch;
        var lastScore = double.NegativeInfinity;
        var milliseconds = new List<double>(input.Length);
        string? unreadable = null;
        int playbackFrames = 0;
        bool livesRead = false;

        foreach (var (path, seconds) in input)
        {
            var frame = GameFrame.Decode(await File.ReadAllBytesAsync(path));
            var at = origin.AddSeconds(seconds);
            var clock = Stopwatch.StartNew();
            var result = capture.Observe(frame, at);
            milliseconds.Add(clock.Elapsed.TotalMilliseconds);
            if (result.Restart is { } restart)
            {
                var before = tracker.Current?.Deaths;
                tracker.Apply(CourseSignal.HudRestart, restart);
                events.Add(new
                {
                    seconds = (restart - origin).TotalSeconds,
                    detectedAt = seconds,
                    signal = "HudRestart",
                    code = tracker.Current?.Code,
                    deaths = tracker.Current?.Deaths,
                    applied = tracker.Current?.Deaths > before
                });
            }
            if (result.Map is { } map)
            {
                tracker.ObserveMap(map, at);
                events.Add(new { seconds, signal = "MapReview", map.Value, tracker.Data.EndlessClears, tracker.MapWarning });
            }
            if (result.Playback)
            {
                playbackFrames++;
                previous = CourseSignal.Unknown;
                continue;
            }
            if (result.HeldCard) continue;

            var detection = result.Detection;
            if (detection.Signal != previousRaw)
            {
                rawEvents.Add(new { seconds, signal = detection.Signal.ToString(), detection.Score });
                previousRaw = detection.Signal;
            }
            var signal = filter.Filter(detection.Signal, result.Dark, at);
            if (signal is CourseSignal.Unknown or CourseSignal.Death or CourseSignal.Restart) continue;
            if (unreadable != null && signal != CourseSignal.Start)
            {
                failures.Add(unreadable);
                unreadable = null;
            }
            bool scoreScreen = signal is CourseSignal.EndlessMap or CourseSignal.EndlessLobby;
            if (signal == previous && unreadable == null && !(scoreScreen && seconds - lastScore >= 1))
            {
                if (signal == CourseSignal.Start && detection.Endless && !livesRead)
                {
                    var lives = CourseVision.ReadLives(frame);
                    tracker.ObserveLives(lives, at, "시작 화면 확인");
                    livesRead = lives.HasValue;
                }
                continue;
            }

            CourseInfo? info = null;
            if (signal == CourseSignal.Start)
            {
                try
                {
                    info = await CourseVision.ReadIdentityAsync(frame, detection.Endless, settings,
                        CancellationToken.None, result.EarlyCode);
                    unreadable = null;
                    livesRead = info.Lives.HasValue;
                }
                catch (Exception ex)
                {
                    tracker.Apply(signal, at);
                    unreadable ??= $"{seconds}초에 맵을 확인하지 못했습니다. {ex.Message}";
                    continue;
                }
                if (CourseVision.HasTextReader(settings))
                {
                    try
                    {
                        var names = await CourseVision.ReadNamesAsync(frame, settings, CancellationToken.None);
                        info = info with { Title = names.Title, Creator = names.Creator };
                    }
                    catch (Exception ex) { failures.Add($"{seconds}초에 제목을 읽지 못했습니다. {ex.Message}"); }
                }
            }
            tracker.Apply(signal, at, info);
            if (scoreScreen)
            {
                lastScore = seconds;
                var lives = await vision.ReadEndlessLivesAsync(frame, settings, CancellationToken.None);
                tracker.ObserveLives(lives, at, "지도와 대기 화면 확인");
            }
            events.Add(new
            {
                seconds,
                signal = signal.ToString(),
                info,
                tracker.Activity,
                tracker.IsCourseActive,
                tracker.Data.IsEndless,
                tracker.Data.EndlessLives,
                tracker.Data.EndlessClears
            });
            previous = signal;
        }
        if (unreadable != null) failures.Add(unreadable);
        var report = new
        {
            verifiedAt = DateTimeOffset.Now,
            frames = input.Length,
            intervalMs = interval,
            playbackFrames,
            averageDetectionMs = milliseconds.Average(),
            maximumDetectionMs = milliseconds.Max(),
            rawEvents,
            events,
            data = tracker.Checkpoint(origin.AddSeconds(input[^1].Seconds)),
            errors = failures
        };
        await File.WriteAllTextAsync(reportPath, JsonSerializer.Serialize(report,
            new JsonSerializerOptions { WriteIndented = true }));
        return failures.Count == 0;
    }
}
