using System.IO;
using System.Text.Json;
using Smm2ChallengeTracker.App.Models;

namespace Smm2ChallengeTracker.App.Services;

internal static class VideoRecognitionVerification
{
    internal static async Task<Dictionary<string, bool>> RunAsync(
        List<string> errors, CourseConnectionSettings settings)
    {
        var checks = new Dictionary<string, bool>();
        void Check(string name, bool result, object? detail = null)
        { checks[name] = result; if (!result) errors.Add(name + ": " + JsonSerializer.Serialize(detail)); }
        var vision = new CourseVision();
        var gate = new CourseSignalFilter();
        Check("heldDeathCountsOnlyOnceAcrossPollingAndTrackingRestarts", gate.Filter(CourseSignal.Death, false) == CourseSignal.Death &&
            gate.Filter(CourseSignal.Death, false) == CourseSignal.Unknown && gate.Filter(CourseSignal.Death, false) == CourseSignal.Unknown);
        var deathAt = DateTimeOffset.UtcNow;
        gate.Filter(CourseSignal.Unknown, true, deathAt.AddSeconds(2));
        Check("blackTransitionDoesNotDoubleCount", gate.Filter(CourseSignal.Death, false, deathAt.AddSeconds(3)) == CourseSignal.Unknown);
        Check("heldXAfterFiveSecondsStillCountsOnce", gate.Filter(CourseSignal.Death, false, deathAt.AddSeconds(6)) == CourseSignal.Unknown);
        gate.Filter(CourseSignal.Unknown, false, deathAt.AddSeconds(7));
        Check("newDeathAfterFiveSecondsWithoutXCounts", gate.Filter(CourseSignal.Death, false, deathAt.AddSeconds(8)) == CourseSignal.Death);
        gate.Filter(CourseSignal.Start, false);
        Check("heldRestartCountsOnlyOnce", gate.Filter(CourseSignal.Restart, false) == CourseSignal.Restart && gate.Filter(CourseSignal.Restart, false) == CourseSignal.Unknown);
        var resume = new CourseTracker(); var now = DateTimeOffset.UtcNow;
        resume.Apply(CourseSignal.Start, now, new("ABC-123-XYW", "resume", "maker", "일반", null));
        resume.Stop(now.AddSeconds(3)); resume.Resume(now.AddSeconds(20));
        Check("resumeTimerExcludesStoppedTime", resume.Running && resume.Elapsed(now.AddSeconds(25)) == 8);
        foreach (var (name, expected) in new[] { ("video-course-start.png", CourseSignal.Start), ("video-death.png", CourseSignal.Death),
            ("video-endless-death.png", CourseSignal.Death), ("video-course-clear.png", CourseSignal.Clear), ("video-main-menu.png", CourseSignal.MainMenu),
            ("video-endless-map.png", CourseSignal.EndlessMap), ("video-endless-lobby.png", CourseSignal.EndlessLobby),
            ("video-endless-suspend.png", CourseSignal.Suspend), ("video-pause-menu.png", CourseSignal.PauseMenu) })
        {
            var found = vision.Detect(CourseVision.Reference(name));
            Check("videoReference:" + name, found.Signal == expected, found);
        }
        var folder = Path.Combine(Environment.CurrentDirectory, "work", "video-reference");
        foreach (var (seconds, expected) in new[] { ("0124.00", CourseSignal.Playing), ("0124.50", CourseSignal.Death),
            ("0125.50", CourseSignal.Death), ("0126.00", CourseSignal.Death), ("0344.00", CourseSignal.PauseMenu),
            ("0344.50", CourseSignal.PauseMenu), ("0348.00", CourseSignal.Suspend), ("0353.00", CourseSignal.EndlessLobby) })
        {
            var path = Path.Combine(folder, seconds + ".png");
            if (!File.Exists(path)) continue;
            var found = vision.Detect(GameFrame.Decode(await File.ReadAllBytesAsync(path)));
            Check("videoAdjacent:" + seconds, found.Signal == expected, found);
        }
        var death = CourseVision.Reference("video-death.png");
        var pixels = (byte[])death.Pixels.Clone();
        // Remove only the current large marker; leave all actual historical markers.
        for (var y = 505; y < 585; y++) for (var x = 497; x < 583; x++)
        { var i = (y * death.Width + x) * 4; pixels[i] = pixels[i+1] = pixels[i+2] = 0; }
        var pastOnly = vision.Detect(new(death.Width, death.Height, pixels));
        Check("smallHistoricalDeathMarkersDoNotCount", pastOnly.Signal != CourseSignal.Death, pastOnly);
        // The fixed-digit and code checks always run in the base suite.
        // Only the following title, creator and legacy text fixtures need Tesseract.
        if (!File.Exists(settings.TesseractPath)) return checks;
        try
        {
            var info = await vision.ReadCourseAsync(CourseVision.Reference("video-course-start.png"), false, settings, CancellationToken.None);
            Check("videoStartCodeOcr", info.Code == "CW1-1L0-JNG", info);
            Check("videoStartTitleOcr", info.Title.Contains("Jump Budget") && info.Title.Contains("Platforming"), info);
            Check("videoCreatorExcludesFlagAndAvatar", info.Creator == "Prxston", info);
            var japanesePath = Path.Combine(Environment.CurrentDirectory, "work", "japanese-start.png");
            if (File.Exists(japanesePath))
            {
                var japanese = await vision.ReadCourseAsync(GameFrame.Decode(await File.ReadAllBytesAsync(japanesePath)), false,
                    new CourseConnectionSettings { Languages = "kor+eng+jpn", TesseractPath = settings.TesseractPath },
                    CancellationToken.None);
                Check("japaneseTitleWithMixedLanguagesAndUtf8", japanese.Title.Replace(" ", "") == "マリオの冒険世界のコース", japanese);
            }
            var map = CourseVision.Reference("video-endless-map.png");
            var lives = await vision.ReadEndlessLivesAsync(map, settings, CancellationToken.None);
            var clears = await vision.ReadEndlessClearsAsync(map, settings, CancellationToken.None);
            Check("videoFullMapLives86Clears342", lives == 86 && clears == 342, new { lives, clears });
            var lobby = CourseVision.Reference("video-endless-lobby.png");
            lives = await vision.ReadEndlessLivesAsync(lobby, settings, CancellationToken.None);
            clears = await vision.ReadEndlessClearsAsync(lobby, settings, CancellationToken.None);
            Check("videoLobbyLives87Clears344", lives == 87 && clears == 344, new { lives, clears });
            var startPath = Path.Combine(folder, "0277.00.png");
            if (File.Exists(startPath))
            {
                var start = GameFrame.Decode(await File.ReadAllBytesAsync(startPath));
                info = await vision.ReadCourseAsync(start, true, settings, CancellationToken.None);
                Check("videoEndlessStartInfoAndLives", info.Code == "NV8-DMF-JDF" && info.Title == "123er" && info.Creator == "ded#######" && info.Lives == 86, info);
            }
        }
        catch (Exception ex) { Check("videoOcrCompleted", false, ex.ToString()); }
        return checks;
    }
}
