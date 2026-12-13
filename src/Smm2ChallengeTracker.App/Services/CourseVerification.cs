using System.IO;
using System.Text.Json;
using Smm2ChallengeTracker.App.Models;
namespace Smm2ChallengeTracker.App.Services;

public static class CourseVerification
{
    internal static CourseConnectionSettings TestSettings()
    {
        var settings = new CourseConnectionSettings();
        if (Environment.GetEnvironmentVariable("SMM2_TEST_TESSERACT") is { Length: > 0 } engine)
        {
            if (!File.Exists(engine))
                throw new FileNotFoundException("SMM2_TEST_TESSERACT에 지정한 실행 파일을 찾을 수 없습니다.", engine);
            settings.TesseractPath = engine;
        }
        return settings;
    }

    public static async Task<Dictionary<string, bool>> RunAsync(List<string> errors)
    {
        var ocr = TestSettings();
        var checks = new Dictionary<string, bool>();
        void Check(string name, bool value) { checks[name] = value; if (!value) errors.Add("FAIL: " + name); }
        await CourseNameVerification.RunAsync(Check);
        var at = new DateTimeOffset(2026, 9, 14, 0, 0, 0, TimeSpan.Zero);
        var a = new CourseInfo("AAA-BBB-CCC", "A", "maker", "어마챌", 9);
        var b = new CourseInfo("DDD-EEE-FFF", "B", "maker2", "일반", null);
        var tracker = new CourseTracker();
        tracker.Apply(CourseSignal.Start, at, a);
        Check("courseEntryShowsMapWithoutDeath", tracker.IsCourseActive && tracker.Running && tracker.Current?.Deaths == 0);
        tracker.Apply(CourseSignal.Start, at.AddSeconds(10), a);
        Check("repeatedStartIsNotDeath", tracker.Current?.Deaths == 0 && tracker.Elapsed(at.AddSeconds(10)) == 10);
        tracker.Apply(CourseSignal.Death, at.AddSeconds(11));
        Check("deathMarkerAloneDoesNotCount", tracker.Current?.Deaths == 0 && tracker.Current.TimeLimit == null);
        tracker.Apply(CourseSignal.Fade, at.AddSeconds(13));
        tracker.Apply(CourseSignal.Start, at.AddSeconds(14), a);
        Check("fadeThenStartDoesNotCount", tracker.Current?.Deaths == 0);
        tracker.Apply(CourseSignal.Restart, at.AddSeconds(15));
        tracker.Apply(CourseSignal.Fade, at.AddSeconds(16));
        tracker.Apply(CourseSignal.Start, at.AddSeconds(18), a);
        Check("legacySignalsDoNotCountOrConsumeLives", tracker.Current?.Deaths == 0 && tracker.Data.EndlessLives == 9);
        tracker.Apply(CourseSignal.HudRestart, at.AddSeconds(16));
        Check("manualRestartDoesNotSuppressDetector", tracker.Current?.Deaths == 1 && tracker.Data.EndlessLives == 8);
        tracker.Apply(CourseSignal.HudRestart, at.AddSeconds(19));
        tracker.Apply(CourseSignal.Exit, at.AddSeconds(20)); tracker.Apply(CourseSignal.Exit, at.AddSeconds(21));
        Check("exitClearsCurrentWithoutAddingDeath", tracker.Current is null && !tracker.Running && !tracker.IsCourseActive &&
            tracker.Data.Runs.Single().Deaths == 2 && tracker.Data.Runs.Single().ElapsedSeconds == 20);
        Check("exitKeepsEndlessSession", tracker.Data.IsEndless);
        tracker.Apply(CourseSignal.Start, at.AddSeconds(50), a);
        Check("entryResumesUnclearedCourse", tracker.Current?.Deaths == 2 && tracker.Current.Attempt == 1 && tracker.Elapsed(at.AddSeconds(55)) == 25);
        tracker.ObserveMap(new(at.AddSeconds(50), 205, Both: true), at.AddSeconds(51));
        tracker.Apply(CourseSignal.Clear, at.AddSeconds(60)); tracker.Apply(CourseSignal.Clear, at.AddSeconds(61));
        Check("clearArchivesTimeAndResetsCurrent", tracker.Current is null && tracker.Data.Runs.Last().ClearedAt == at.AddSeconds(60) &&
            tracker.Data.Runs.Last().ElapsedSeconds == 30 && tracker.Data.EndlessClears == 205 && tracker.Data.ClearOcrPending);
        var native = new CourseTracker();
        native.Apply(CourseSignal.Start, at, a);
        native.Apply(CourseSignal.Fade, at.AddSeconds(5));
        native.Apply(CourseSignal.Start, at.AddSeconds(6), a);
        native.Apply(CourseSignal.HudRestart, at.AddSeconds(5));
        Check("nativeRestartAndSameCardCountOnce", native.Current?.Deaths == 1);
        native.Apply(CourseSignal.Start, at.AddSeconds(11), a);
        native.Apply(CourseSignal.HudRestart, at.AddSeconds(10));
        Check("nativeLateRestartWithPreviouslyMissedFadeCounts", native.Current?.Deaths == 2);
        native.Apply(CourseSignal.Start, at.AddSeconds(20), b);
        native.Apply(CourseSignal.HudRestart, at.AddSeconds(19));
        Check("nativeLateRestartDoesNotCountForNewCourse", native.Current?.Deaths == 0);
        using (var detector = new HudDeathDetector(500))
        {
            var detected = new CourseTracker();
            detected.Apply(CourseSignal.Start, at, a);
            var black = new GameFrame(1920, 1080, new byte[1920 * 1080 * 4]);
            var courseCard = CourseVision.Reference("video-course-start.png");
            var gameplay = CourseVision.Reference("video-death.png");
            var instant = at;
            var count = 0;
            void Feed(GameFrame frame, int samples)
            {
                for (var i = 0; i < samples; i++)
                {
                    foreach (var restart in detector.Observe(frame, instant))
                    {
                        count++;
                        detected.Apply(CourseSignal.HudRestart, restart);
                    }
                    instant = instant.AddMilliseconds(500);
                }
            }
            Feed(courseCard, 3); Feed(black, 1); Feed(gameplay, 5);
            Feed(black, 1); Feed(gameplay, 6);
            Check("nativeHudCoreCountsOneRestart", count == 1 && detected.Current?.Deaths == 1 && detected.Data.EndlessLives == 8);
        }
        var restored = new CourseTracker(tracker.Checkpoint(at.AddSeconds(110)));
        Check("restoredHistoryDoesNotBecomeCurrentCourse", restored.Current is null && !restored.IsCourseActive && !restored.Running && restored.Elapsed(at.AddDays(1)) == 0);
        restored.Apply(CourseSignal.Start, at.AddSeconds(120), a);
        Check("clearStartsSecondAttempt", restored.Current?.Attempt == 2 && restored.Current.Deaths == 0);
        restored.Apply(CourseSignal.Fade, at.AddSeconds(122));
        Check("fadeAloneDoesNotSpendLife", restored.Current?.Deaths == 0 && restored.Data.EndlessLives == 9);
        var returningPlayer = new CourseTracker();
        returningPlayer.Apply(CourseSignal.Start, at, a);
        returningPlayer.Apply(CourseSignal.HudRestart, at.AddSeconds(2));
        returningPlayer.Apply(CourseSignal.Exit, at.AddSeconds(3));
        returningPlayer.Apply(CourseSignal.Start, at.AddSeconds(4), b);
        returningPlayer.Apply(CourseSignal.Start, at.AddSeconds(5), a);
        Check("otherMapDoesNotLoseUnclearedTimeOrSpentLife", returningPlayer.Current?.ElapsedSeconds == 3 && returningPlayer.Current.Deaths == 1 && returningPlayer.Current.Lives == 8);
        foreach (var ending in new[] { CourseSignal.Exit, CourseSignal.Clear, CourseSignal.Suspend })
        {
            var stopped = new CourseTracker(); stopped.Apply(CourseSignal.Start, at, a);
            stopped.ObserveMap(new(at, 10, Both: true), at);
            stopped.Stop(at.AddSeconds(3));
            Check("trackingStopKeepsMapVisible" + ending, stopped.IsCourseActive);
            stopped.Apply(ending, at.AddSeconds(9)); stopped.Apply(ending, at.AddSeconds(10));
            Check("endAfterTrackingStopArchivesOnce" + ending, !stopped.IsCourseActive && stopped.Current is null &&
                stopped.Data.Runs.Single().ElapsedSeconds == 3 && stopped.Data.Runs.Single().Deaths == 0 &&
                stopped.Data.EndlessClears == 10 && stopped.Data.ClearOcrPending == (ending == CourseSignal.Clear));
        }
        var withoutOcr = new CourseConnectionSettings { TesseractPath = "" };
        var card = CourseVision.Reference("video-course-start.png");
        var codeOnly = await CourseVision.ReadIdentityAsync(card, false, withoutOcr, CancellationToken.None);
        Check("courseCodeWorksWithoutTextEngine",
            HudDeathDetector.ReadCode(card) == "CW1-1L0-JNG" && codeOnly.Code == "CW1-1L0-JNG" && codeOnly.Title == "");

        var noisyCard = card with { Pixels = (byte[])card.Pixels.Clone() };
        Array.Clear(noisyCard.Pixels, (314 * card.Width + 152) * 4, 3);
        Check("codeIgnoresIsolatedBottomPixel", HudDeathDetector.ReadCode(noisyCard) == codeOnly.Code);
        Array.Clear(noisyCard.Pixels, (255 * card.Width + 110) * 4, 450 * 4);
        Check("codeIgnoresDetachedTopLine", HudDeathDetector.ReadCode(noisyCard) == codeOnly.Code);

        // A local Paddle worker is independent of the Tesseract path.
        var fullCard = await new CourseVision().ReadCourseAsync(card, false, withoutOcr, CancellationToken.None);
        if (PaddleReader.Installed)
            Check("paddleAddsTitleToNativeCode", fullCard.Code == codeOnly.Code && !string.IsNullOrWhiteSpace(fullCard.Title));
        else
            Check("noTextReaderReturnsCodeOnly", fullCard.Code == codeOnly.Code && fullCard.Title == "" && fullCard.Creator == "");
        Check("courseChecksumRejectsMistranscription",
            HudDeathDetector.ValidCode("4F6-L2R-VFF") && !HudDeathDetector.ValidCode("AF6-L2R-VFF"));

        var unknown = new CourseTracker(); unknown.Apply(CourseSignal.Start, at, a);
        unknown.Apply(CourseSignal.Start, at.AddSeconds(5));
        Check("unreadableCodePreservesCurrentMapAndTimer", unknown.Current is not null && unknown.Running && unknown.Data.IsEndless &&
            unknown.Elapsed(at.AddSeconds(5)) == 5);
        unknown.Apply(CourseSignal.Fade, at.AddSeconds(7));
        var originalId = unknown.Current!.Id;
        unknown.Apply(CourseSignal.Start, at.AddSeconds(8));
        Check("startWithUnreadableCodeWaitsForIdentification", unknown.Current.Deaths == 0);
        unknown.Apply(CourseSignal.HudRestart, at.AddSeconds(7));
        unknown.Apply(CourseSignal.Start, at.AddSeconds(8), a);
        Check("sameCodeKeepsIdentityDeathsAndElapsed", unknown.Current!.Id == originalId && unknown.Current.Deaths == 1 && unknown.Elapsed(at.AddSeconds(9)) == 9);
        unknown.Apply(CourseSignal.Start, at.AddSeconds(10), b);
        Check("differentCodeResetsCurrentCounters", unknown.Current!.Id != originalId && unknown.Current.Deaths == 0 && unknown.Elapsed(at.AddSeconds(10)) == 0);
        var progress = new CourseTracker();
        progress.ObserveLives(70, at, "카드");
        progress.ObserveMap(new(at, 205, Both: true), at);
        progress.Apply(CourseSignal.Start, at, a with { Lives = 70 });
        progress.Apply(CourseSignal.HudRestart, at.AddSeconds(2));
        Check("endlessDeathProvisionalLivesMinusOne", progress.Data.EndlessLives == 69 && progress.Data.LivesAwaitingObservation);
        progress.Apply(CourseSignal.Clear, at.AddSeconds(4));
        Check("clearDoesNotInventBonusLives", progress.Data.EndlessLives == 69 && progress.Data.EndlessClears == 205 && progress.Data.ClearOcrPending);
        progress.ObserveLives(71, at.AddSeconds(5), "지도");
        Check("livesAloneCannotConfirmClears", progress.Data.EndlessClears == 205 && progress.Data.ClearOcrPending);
        progress.ObserveMap(new(at.AddSeconds(5), 206, Both: true), at.AddSeconds(6));
        Check("livesAndClearsStoredTogether", progress.Data.EndlessHistory.Last().Lives == 71 && progress.Data.EndlessHistory.Last().Clears == 206 &&
            !progress.Data.LivesAwaitingObservation);
        progress.Apply(CourseSignal.Suspend, at.AddSeconds(8));
        Check("suspendDoesNotConsumeLivesOrEndSession", progress.Data.EndlessLives == 71 && progress.Data.IsEndless && progress.Current is null);
        progress.Apply(CourseSignal.MainMenu, at.AddSeconds(9));
        Check("mainMenuEndsEndlessSession", !progress.Data.IsEndless);
        var unknownScore = new CourseTracker(); unknownScore.Apply(CourseSignal.Start, at, a); unknownScore.Apply(CourseSignal.Clear, at.AddSeconds(1));
        Check("firstClearWaitsForMap", !unknownScore.Data.EndlessClearsUpdatedAt.HasValue && unknownScore.Data.ClearOcrPending);
        Check("courseCodeNormalizationWorks", CourseVision.ParseCode("qdn 363 hmf") == "QDN-363-HMF" && CourseVision.ParseCode("bad") == "");
        Check("forbiddenCourseIdCharactersAreRejected", new[] { "ABO-123-456", "ABI-123-456", "ABZ-123-456", "ABC-123-456!" }
            .All(code => CourseVision.ParseCode(code) == ""));
        Check("confirmedCourseIdRequiresTwoIdenticalValidReads",
            CourseVision.ConfirmCode("CW1-1L0JNG", "CW1 1L0 JNG", "CW1-1LO-JNG") == "CW1-1L0-JNG" &&
            CourseVision.ConfirmCode("CW1-1L0JNG", "CW1-1LO-JNG", "") == "" &&
            CourseVision.ConfirmCode("CW1-1L0-JNG", "CW1-1L1-JNG", "CW1-1L2-JNG") == "");
        var invalid = new CourseTracker();
        invalid.Apply(CourseSignal.Start, at, a with { Code = "" });
        Check("trackerRejectsEmptyCourseCode", invalid.Data.Runs.Count == 0);
        var vision = new CourseVision();
        var scaled = new GameFrame(1280, 720, []);
        Check("hudOffsetAt720p", scaled.PixelOffset(1919, 1079) == 1280 * 720 * 4 - 4 &&
            scaled.PixelOffset(769, 493) == (328 * 1280 + 512) * 4);
        Check("deathPreviewReusesFrozenIcon", OverlayAssets.DeathIcon.IsFrozen &&
            ReferenceEquals(OverlayAssets.DeathIcon, OverlayAssets.DeathIcon));
        Check("overlayMetricCatalog", OverlayMetrics.Kinds.Select(metric => metric.Key).Distinct().Count() == 12 &&
            OverlayMetrics.Kinds.Count(metric => metric.Animated) == 5);
        foreach (var check in await VideoRecognitionVerification.RunAsync(errors, ocr))
            checks[check.Key] = check.Value;
        var counter = new CourseTracker();
        counter.SetEndlessClears(49, at);
        counter.Apply(CourseSignal.Start, at, a);
        counter.Apply(CourseSignal.Clear, at.AddSeconds(1)); counter.Apply(CourseSignal.Clear, at.AddSeconds(2));
        Check("clearBannerDoesNotAddOne", counter.Data.EndlessClears == 49 && counter.Data.ClearOcrPending);
        Check("endlessPostClearCheckWaitsWithoutExpiry", counter.Checkpoint(at.AddMinutes(1)).ClearOcrPending);
        counter.ObserveMap(new(at.AddSeconds(3), 50, true), at.AddSeconds(4));
        Check("confirmedMapReplacesTotalOnce", counter.Data.EndlessClears == 50 && !counter.Data.ClearOcrPending);
        MapVerification.Run(Check, at);
        AttemptVerification.Run(Check, at);
        counter.SetEndlessClears(0, at.AddSeconds(5));
        Check("endlessManualResetAllowsZero", counter.Data.EndlessClears == 0);
        counter.Apply(CourseSignal.MainMenu, at.AddSeconds(19));
        counter.Apply(CourseSignal.Start, at.AddSeconds(20), b); counter.Apply(CourseSignal.Clear, at.AddSeconds(22));
        Check("ordinaryClearDoesNotIncreaseEndlessScore", !counter.Data.IsEndless && counter.Data.EndlessClears == 0);
        foreach (var ordinary in new[] { b, a with { Mode = "일반", Lives = null } })
        {
            var mixed = new CourseTracker();
            mixed.ObserveLives(9, at, "카드");
            mixed.ObserveMap(new(at, 42, Both: true), at);
            mixed.Apply(CourseSignal.Start, at, a);
            mixed.Apply(CourseSignal.Exit, at.AddSeconds(1));
            mixed.Apply(CourseSignal.Start, at.AddSeconds(2), ordinary);
            mixed.Apply(CourseSignal.Clear, at.AddSeconds(3));
            Check("ordinaryClearAfterEndlessExit" + ordinary.Code, !mixed.Data.IsEndless &&
                mixed.Data.EndlessClears == 42 && !mixed.Data.ClearOcrPending &&
                mixed.Data.Runs.Last().Mode == "일반" && mixed.Data.Runs.Last().ClearedAt.HasValue);
            mixed.Apply(CourseSignal.Start, at.AddSeconds(4), a);
            mixed.Apply(CourseSignal.Clear, at.AddSeconds(5));
            Check("endlessAfterOrdinaryWaits" + ordinary.Code, mixed.Data.EndlessClears == 42 && mixed.Data.ClearOcrPending);
            mixed.ObserveMap(new(at.AddSeconds(6), 43, true), at.AddSeconds(7));
            Check("endlessAfterOrdinaryCountsOnce" + ordinary.Code, mixed.Data.EndlessClears == 43);
        }
        var unresolved = new CourseTracker();
        unresolved.Apply(CourseSignal.Start, at, a);
        unresolved.Apply(CourseSignal.Start, at.AddSeconds(2));
        unresolved.Apply(CourseSignal.Clear, at.AddSeconds(3));
        Check("unknownStartDoesNotCreditPreviousEndlessMap", unresolved.Data.EndlessClears == 0 &&
            unresolved.Data.Runs.Single().ClearedAt is null);
        var map = CourseVision.Reference("endless-map.jpeg");
        Check("endlessMapScreenDetected", vision.Detect(map).Signal == CourseSignal.EndlessMap);
        var fadedMap = new GameFrame(map.Width, map.Height, map.Pixels.Select((x,i) => i % 4 == 3 ? x : (byte)(x * .4)).ToArray());
        Check("endlessMapFadeDetected", vision.Detect(fadedMap).Signal == CourseSignal.EndlessMap);
        var start = CourseVision.Reference("course-start.png");
        var clear = CourseVision.Reference("course-clear.png");
        var menu = CourseVision.Reference("pause-menu.png");
        Check("courseReferenceStartDetected", vision.Detect(start).Signal == CourseSignal.Start);
        Check("courseReferenceEndlessLivesDetected", vision.Detect(start).Endless);
        Check("courseReferenceClearDetected", vision.Detect(clear).Signal == CourseSignal.Clear);
        Check("courseReferenceExitDetected", vision.Detect(menu).Signal == CourseSignal.Exit);
        var exitCapture = CourseVision.Reference("pause-menu-exit-20260922.png");
        Check("courseUserExitCaptureDetected", vision.Detect(exitCapture).Signal == CourseSignal.Exit);
        GameFrame Resize(GameFrame source, int width, int height)
        {
            var pixels = new byte[width * height * 4];
            for (var y = 0; y < height; y++) for (var x = 0; x < width; x++)
            {
                var sx = Math.Min(source.Width - 1, (int)((x + .5) * source.Width / width));
                var sy = Math.Min(source.Height - 1, (int)((y + .5) * source.Height / height));
                Array.Copy(source.Pixels, (sy * source.Width + sx) * 4, pixels, (y * width + x) * 4, 4);
            }
            return new(width, height, pixels);
        }
        Check("nativeCodeFrom720pReplay", HudDeathDetector.ReadCode(Resize(card, 1280, 720)) == codeOnly.Code);
        Check("nativeCodeFrom540pReplay", HudDeathDetector.ReadCode(Resize(card, 960, 540)) == codeOnly.Code);
        var exit1080 = Resize(exitCapture, 1920, 1080);
        Check("courseUserExitAtCaptureResolution", vision.Detect(exit1080).Signal == CourseSignal.Exit);
        Check("courseClearAtCaptureResolution", vision.Detect(Resize(clear, 1920, 1080)).Signal == CourseSignal.Clear);
        // Keep exactly the same text, but remove the red selection background.
        foreach (var yellow in new[] { false, true })
        {
            var pixels = (byte[])exit1080.Pixels.Clone();
            for (var y = (int)(exit1080.Height * .71); y < (int)(exit1080.Height * .82); y++)
            for (var x = (int)(exit1080.Width * .65); x < (int)(exit1080.Width * .98); x++)
            {
                var i = (y * exit1080.Width + x) * 4;
                var r = pixels[i + 2]; var g = pixels[i + 1]; var b2 = pixels[i];
                if (r >= 8 && r > g * 1.5 && r > b2 * 1.4)
                { pixels[i] = yellow ? (byte)0 : (byte)240; pixels[i + 1] = yellow ? (byte)205 : (byte)240; pixels[i + 2] = 240; }
            }
            Check("courseUnselectedExitDoesNotEndRun" + yellow, vision.Detect(new(1920, 1080, pixels)).Signal != CourseSignal.Exit);
        }
        foreach (var factor in new[] { .65, .30 })
        {
            GameFrame Fade(GameFrame frame) => new(frame.Width, frame.Height, frame.Pixels.Select((x, i) => i % 4 == 3 ? x : (byte)(x * factor)).ToArray());
            Check("courseFadedExitDetected" + factor, vision.Detect(Fade(menu)).Signal == CourseSignal.Exit);
            Check("courseUserFadedExitDetected" + factor, vision.Detect(Fade(exit1080)).Signal == CourseSignal.Exit);
            Check("courseFadedStartDetected" + factor, vision.Detect(Fade(start)).Signal == CourseSignal.Start);
            Check("courseFadedClearDetected" + factor, vision.Detect(Fade(clear)).Signal == CourseSignal.Clear);
        }
        Check("courseBlackFrameNotMatched", vision.Detect(new GameFrame(1920, 1080, new byte[1920 * 1080 * 4])).Signal == CourseSignal.Unknown);
        var normalPixels = (byte[])start.Pixels.Clone();
        for (var y = (int)(start.Height * .50); y < (int)(start.Height * .80); y++)
        for (var x = (int)(start.Width * .49); x < (int)(start.Width * .62); x++)
        { var i = (y * start.Width + x) * 4; normalPixels[i] = normalPixels[i + 1] = normalPixels[i + 2] = 0; }
        Check("courseNoLivesMeansOrdinaryMode", !vision.Detect(new GameFrame(start.Width, start.Height, normalPixels)).Endless);
        GameFrame MoveLifeDisplay(double scale, double offsetX, double offsetY, double brightness = 1)
        {
            var pixels = (byte[])start.Pixels.Clone();
            var left = (int)(start.Width * .495); var top = (int)(start.Height * .53);
            var regionWidth = (int)(start.Width * .125); var regionHeight = (int)(start.Height * .18);
            for (var y = top; y < top + regionHeight; y++) for (var x = left; x < left + regionWidth; x++)
            { var i = (y * start.Width + x) * 4; pixels[i] = pixels[i + 1] = pixels[i + 2] = 0; }
            for (var y = 0; y < (int)(regionHeight * scale); y++) for (var x = 0; x < (int)(regionWidth * scale); x++)
            {
                var dx = left + (int)(start.Width * offsetX) + x; var dy = top + (int)(start.Height * offsetY) + y;
                var source = ((top + (int)(y / scale)) * start.Width + left + (int)(x / scale)) * 4;
                var target = (dy * start.Width + dx) * 4;
                for (var c = 0; c < 3; c++) pixels[target + c] = start.Pixels[source + c];
            }
            if (brightness < 1) for (var i = 0; i < pixels.Length; i++) if (i % 4 != 3) pixels[i] = (byte)(pixels[i] * brightness);
            return new(start.Width, start.Height, pixels);
        }
        Check("endlessModeSurvivesShiftedLifeDisplay", vision.Detect(MoveLifeDisplay(1, .035, -.025)).Endless);
        Check("endlessModeSurvivesScaledFadedLifeDisplay", vision.Detect(MoveLifeDisplay(1.2, -.025, -.025, .35)).Endless);
        var crossOnly = (byte[])start.Pixels.Clone();
        for (var y = (int)(start.Height * .53); y < (int)(start.Height * .72); y++)
        for (var x = (int)(start.Width * .53); x < (int)(start.Width * .64); x++)
        { var i = (y * start.Width + x) * 4; crossOnly[i] = crossOnly[i + 1] = crossOnly[i + 2] = 0; }
        Check("crossWithoutLifeDigitIsNotEndless", !vision.Detect(new(start.Width, start.Height, crossOnly)).Endless);
        if (File.Exists(ocr.TesseractPath))
        {
            try
            {
                var info = await vision.ReadCourseAsync(start, true, ocr, CancellationToken.None);
                Check("courseSampleCodeOcr", info.Code == "QDN-363-HMF");
                Check("courseSampleTitleOcr", info.Title.Contains("double", StringComparison.OrdinalIgnoreCase));
                Check("courseSampleCreatorOcr", info.Creator.Contains("3527"));
                Check("courseSampleLivesOcr", info.Lives == 9);
                Check("endlessSampleScoreReads50NotLives66", await vision.ReadEndlessClearsAsync(map, ocr, CancellationToken.None) == 50);
            }
            catch (Exception ex) { Check("courseSampleOcr", false); errors.Add(ex.Message); }
        }
        var path = Path.Combine(Path.GetTempPath(), "smm2-course-check-" + Guid.NewGuid().ToString("N"), "course-tracker.json");
        var service = new CourseTrackingService(path);
        foreach (var coordinate in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            var bad = new CourseOverlayElement { Kind = "course-time", X = coordinate };
            try
            {
                CourseTrackingService.ValidateLayout([bad], 1920, 1080);
                Check("nonFiniteLayoutRejected", false);
            }
            catch (ArgumentException) { Check($"nonFiniteLayoutRejected:{coordinate:R}", true); }
        }
        var layoutItem = new CourseOverlayElement { Kind = "course-deaths", X = 100, Y = 200, Width = 500, Height = 180, FontPoints = 72 };
        service.SetOverlayLayout(new[] { layoutItem });
        Check("newLayoutUsesNoto", JsonSerializer.SerializeToElement(service.OverlaySnapshot())
            .GetProperty("OverlayFont").GetString() == OverlayFonts.NotoSansKR);
        File.WriteAllText(path + ".legacy-font", """{"OverlayLayout":[],"OverlayWidth":1280,"OverlayHeight":720}""");
        var oldLayout = new CourseTrackingService(path + ".legacy-font");
        Check("oldLayoutUsesNoto", JsonSerializer.SerializeToElement(oldLayout.OverlaySnapshot())
            .GetProperty("OverlayFont").GetString() == OverlayFonts.NotoSansKR);
        layoutItem.X = 999; // The service must own a copy, not the editor's mutable list.
        var persistedLayout = JsonSerializer.SerializeToElement(new CourseTrackingService(path).Snapshot()).GetProperty("OverlayLayout");
        Check("combinedLayoutPersistsWithoutSharingMutableEditorData", persistedLayout.GetArrayLength() == 1 && persistedLayout[0].GetProperty("X").GetDouble() == 100 && persistedLayout[0].GetProperty("FontPoints").GetDouble() == 72);
        try { service.SetOverlayLayout(new[] { new CourseOverlayElement { X = 1919 } }); Check("combinedLayoutRejectsOutsideCanvas", false); }
        catch (ArgumentException) { Check("combinedLayoutRejectsOutsideCanvas", true); }
        await service.ResetAsync();
        Check("recordResetPreservesCombinedLayout", JsonSerializer.SerializeToElement(service.Snapshot()).GetProperty("OverlayLayout").GetArrayLength() == 1);
        var resolutionService = new CourseTrackingService(path + ".resolution");
        resolutionService.SetOverlayLayout(new[] { new CourseOverlayElement { Kind = "course-code", Width = 400, Height = 80, AutoSize = true, Center = true } }, 1280, 720, OverlayFonts.Pretendard);
        await resolutionService.ResetAsync();
        var resolutionSnapshot = JsonSerializer.SerializeToElement(new CourseTrackingService(path + ".resolution").Snapshot());
        Check("overlayFontSurvivesResetAndRestart", resolutionSnapshot.GetProperty("OverlayFont").GetString()
            == OverlayFonts.Pretendard);
        Check("canvasResolutionAndAutoCenterSurviveResetAndRestart", resolutionSnapshot.GetProperty("OverlayWidth").GetInt32() == 1280 && resolutionSnapshot.GetProperty("OverlayHeight").GetInt32() == 720 && resolutionSnapshot.GetProperty("OverlayLayout")[0].GetProperty("AutoSize").GetBoolean() && resolutionSnapshot.GetProperty("OverlayLayout")[0].GetProperty("Center").GetBoolean());
        var intervalPath = path + ".blank.png";
        new GameFrame(1920, 1080, new byte[1920 * 1080 * 4]).SaveCrop(intervalPath, 0, 0, 1, 1);
        var intervalService = new CourseTrackingService(path + ".interval");
        using (var intervalObs = new ObsWebSocketClient())
        {
            await intervalService.StartAsync(intervalObs, new CourseConnectionSettings { ImagePath = intervalPath, CaptureIntervalMs = 100 });
            var observed = new HashSet<string>();
            for (var i = 0; i < 25; i++)
            {
                await Task.Delay(40);
                var frameAt = JsonSerializer.SerializeToElement(intervalService.Snapshot()).GetProperty("LastFrameAt");
                if (frameAt.ValueKind == JsonValueKind.String) observed.Add(frameAt.GetString()!);
            }
            // Start creates the first file. A fade alone must not rotate it before the regular save.
            var initial = File.ReadAllText(path + ".interval");
            Check("fadeSkipsImmediateSave", !File.Exists(path + ".interval.bak"));
            await intervalService.StopAsync();
            Check("stopPreservesPreviousSave", File.ReadAllText(path + ".interval.bak") == initial);
            Check("captureUsesConfigured100msInterval", observed.Count >= 4 && JsonSerializer.SerializeToElement(intervalService.Snapshot()).GetProperty("IntervalMs").GetInt32() == 100);
            try { await intervalService.StartAsync(intervalObs, new CourseConnectionSettings { ImagePath = intervalPath, CaptureIntervalMs = 0 }); Check("invalidCaptureIntervalRejected", false); }
            catch (ArgumentException) { Check("invalidCaptureIntervalRejected", true); }
        }
        foreach (var (key, direction) in new[] { ("course-time", "left"), ("course-code", "right"),
            ("course-deaths", "up"), ("course-title", "down"), ("course-creator", "right") })
            service.SetOverlayDirection(key, direction);
        var persistedDirections = JsonSerializer.SerializeToElement(new CourseTrackingService(path).Snapshot()).GetProperty("OverlayDirections");
        Check("courseOverlayDirectionsPersistPerElement", persistedDirections.GetProperty("course-time").GetString() == "left" &&
            persistedDirections.GetProperty("course-code").GetString() == "right" && persistedDirections.GetProperty("course-deaths").GetString() == "up" &&
            persistedDirections.GetProperty("course-title").GetString() == "down" && persistedDirections.GetProperty("course-creator").GetString() == "right");
        try { service.SetOverlayDirection("course-status", "left"); Check("courseInvalidOverlaySettingRejected", false); }
        catch (ArgumentException) { Check("courseInvalidOverlaySettingRejected", true); }
        var imagePath = Path.Combine(Path.GetDirectoryName(path)!, "start.png");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        MapVerification.CheckUpgrade(Check, path + ".upgrade", at);
        CheckStorage(Check, path + ".recovery", at);
        var disposed = new HudDeathDetector(500);
        disposed.Dispose();
        disposed.Dispose();
        try { disposed.SetInterval(100); Check("closedDetectorRejectsInterval", false); }
        catch (ObjectDisposedException) { Check("closedDetectorRejectsInterval", true); }
        try { disposed.ObserveTransitions(start, at); Check("closedDetectorRejectsFrame", false); }
        catch (ObjectDisposedException) { Check("closedDetectorRejectsFrame", true); }
        using var closedObs = new ObsWebSocketClient();
        closedObs.Dispose();
        try { await closedObs.RequestAsync("GetInputList"); Check("closedObsRejectsRequest", false); }
        catch (ObjectDisposedException) { Check("closedObsRejectsRequest", true); }
        GameFrame HideCode(byte[] input)
        {
            var pixels = (byte[])input.Clone();
            var background = ((int)(start.Height * .26) * start.Width + (int)(start.Width * .40)) * 4;
            for (var y = (int)(start.Height * .235); y < (int)(start.Height * .295); y++)
            for (var x = (int)(start.Width * .055); x < (int)(start.Width * .34); x++)
                Array.Copy(input, background, pixels, (y * start.Width + x) * 4, 3);
            return new GameFrame(start.Width, start.Height, pixels);
        }

        // An absent text engine no longer makes a readable card fail.
        var nativeStart = await CourseVision.ReadIdentityAsync(start, true, withoutOcr, CancellationToken.None);
        Check("nativeEndlessStartWithoutTextEngine",
            nativeStart.Code == "QDN-363-HMF" && nativeStart.Lives == 9 && nativeStart.Mode == "어마챌");
        var hiddenCode = HideCode(start.Pixels);
        if (!CourseVision.HasTextReader(withoutOcr))
        {
            try
            {
                await vision.ReadCourseAsync(hiddenCode, true, withoutOcr, CancellationToken.None);
                Check("courseMissingOcrEngineReported", false);
            }
            catch (InvalidOperationException ex)
            {
                Check("courseMissingOcrEngineReported", ex.Message.Contains("맵 코드"));
            }
        }
        var missingEngineImage = imagePath + ".no-ocr.png";
        hiddenCode.SaveCrop(missingEngineImage, 0, 0, 1, 1);
        var missingEngineService = new CourseTrackingService(path + ".no-ocr");
        using (var noOcrObs = new ObsWebSocketClient())
        {
            await missingEngineService.StartAsync(noOcrObs, new CourseConnectionSettings
            { ImagePath = missingEngineImage, TesseractPath = Path.Combine(Path.GetDirectoryName(path)!, "missing-tesseract.exe") });
            try
            {
                var modeWithoutOcr = false;
                for (var i = 0; i < 50; i++)
                {
                    await Task.Delay(100);
                    var s = JsonSerializer.SerializeToElement(missingEngineService.Snapshot());
                    if (s.GetProperty("IsEndless").GetBoolean() && !s.GetProperty("Pending").GetBoolean())
                    {
                        modeWithoutOcr = s.GetProperty("Course").ValueKind == JsonValueKind.Null &&
                            s.GetProperty("Error").GetString()!.Length > 0;
                        break;
                    }
                }
                Check("endlessModeDoesNotRequireSuccessfulMapOcr", modeWithoutOcr);
            }
            finally { await missingEngineService.StopAsync(); }
        }
        var unreadable = HideCode(normalPixels);
        Check("courseRetryFixtureHasStartWithoutReadableCodeOrLives", vision.Detect(unreadable).Signal == CourseSignal.Start && !vision.Detect(unreadable).Endless);
        var early = await CourseVision.ReadIdentityAsync(unreadable, true, withoutOcr,
            CancellationToken.None, codeOnly.Code);
        Check("skipKeepsValidatedCodeWhileWaitingForLives", early.Code == codeOnly.Code && early.Mode == "어마챌");
        unreadable.SaveCrop(imagePath, 0, 0, 1, 1);
        if (File.Exists(ocr.TesseractPath))
        {
            using var obs = new ObsWebSocketClient();
            ocr.ImagePath = imagePath;
            await service.StartAsync(obs, ocr);
            for (var i = 0; i < 30; i++)
            {
                await Task.Delay(100);
                if (JsonSerializer.SerializeToElement(service.Snapshot()).GetProperty("Pending").GetBoolean()) break;
            }
            var exhausted = false;
            for (var i = 0; i < 180; i++)
            {
                var retryState = JsonSerializer.SerializeToElement(service.Snapshot());
                if (!retryState.GetProperty("Pending").GetBoolean() && retryState.GetProperty("Error").GetString()!.Contains("맵 코드"))
                { exhausted = true; break; }
                await Task.Delay(100);
            }
            Check("heldStartExhaustsInitialCodeAttempts", exhausted);
            var replacement = imagePath + ".next.png";
            start.SaveCrop(replacement, 0, 0, 1, 1); File.Move(replacement, imagePath, true);
            var ready = false;
            for (var i = 0; i < 80; i++)
            {
                await Task.Delay(100);
                var value = JsonSerializer.SerializeToElement(service.Snapshot());
                if (value.GetProperty("Course").ValueKind != JsonValueKind.Null && !value.GetProperty("Pending").GetBoolean()) { ready = true; break; }
            }
            await Task.Delay(600);
            var value2 = JsonSerializer.SerializeToElement(service.Snapshot());
            Check("courseImagePipelineReadsMapAndDeduplicatesHeldStart", ready && value2.GetProperty("RecentRuns").GetArrayLength() == 1 && value2.GetProperty("Course").GetProperty("Deaths").GetInt32() == 0);
            Check("courseRetryUsesLatestFrameForEndlessAndLives", ready && value2.GetProperty("Course").GetProperty("Mode").GetString() == "어마챌" && value2.GetProperty("Course").GetProperty("Lives").GetInt32() == 9);
            var modeImage = imagePath + ".mode.png";
            new GameFrame(start.Width, start.Height, normalPixels).SaveCrop(modeImage, 0, 0, 1, 1);
            var modeService = new CourseTrackingService(path + ".mode");
            var modeOptions = new CourseConnectionSettings { ImagePath = modeImage, TesseractPath = ocr.TesseractPath, Languages = ocr.Languages };
            await modeService.StartAsync(obs, modeOptions);
            try
            {
                async Task<bool> WaitForMode(bool endless)
                {
                    for (var i = 0; i < 80; i++)
                    {
                        await Task.Delay(100);
                        var s = JsonSerializer.SerializeToElement(modeService.Snapshot());
                        if (s.GetProperty("Course").ValueKind != JsonValueKind.Null && !s.GetProperty("Pending").GetBoolean() &&
                            s.GetProperty("IsEndless").GetBoolean() == endless) return true;
                    }
                    return false;
                }
                var initiallyOrdinary = await WaitForMode(false);
                var clearMode = modeImage + ".next.png"; start.SaveCrop(clearMode, 0, 0, 1, 1); File.Move(clearMode, modeImage, true);
                var upgraded = await WaitForMode(true);
                var modeState = JsonSerializer.SerializeToElement(modeService.Snapshot());
                Check("heldStartUpdatesModeAfterSuccessfulOcrWithoutExtraDeath", initiallyOrdinary && upgraded &&
                    modeState.GetProperty("Course").GetProperty("Mode").GetString() == "어마챌" &&
                    modeState.GetProperty("Course").GetProperty("Deaths").GetInt32() == 0 && modeState.GetProperty("RecentRuns").GetArrayLength() == 1);
                new GameFrame(start.Width, start.Height, normalPixels).SaveCrop(clearMode, 0, 0, 1, 1); File.Move(clearMode, modeImage, true);
                await Task.Delay(650);
                Check("sameStartKeepsPositiveLifeEvidenceDuringLaterOcclusion", JsonSerializer.SerializeToElement(modeService.Snapshot()).GetProperty("IsEndless").GetBoolean());
            }
            finally { await modeService.StopAsync(); }
            async Task<JsonElement> WaitForActivity(string activity)
            {
                for (var i = 0; i < 60; i++)
                {
                    var state = JsonSerializer.SerializeToElement(service.Snapshot());
                    if (state.GetProperty("Activity").GetString() == activity) return state;
                    await Task.Delay(100);
                }
                return JsonSerializer.SerializeToElement(service.Snapshot());
            }
            void ReplaceCapture(GameFrame frame)
            { frame.SaveCrop(replacement, 0, 0, 1, 1); File.Move(replacement, imagePath, true); }
            ReplaceCapture(exit1080);
            var exited = await WaitForActivity("맵 나감");
            var exitTime = exited.GetProperty("RecentRuns")[0].GetProperty("ElapsedSeconds").GetDouble();
            await Task.Delay(1100);
            var heldExit = JsonSerializer.SerializeToElement(service.Snapshot());
            if (heldExit.GetProperty("Activity").GetString() != "맵 나감") errors.Add("Exit pipeline diagnostic: " + heldExit.GetRawText());
            Check("courseExitImagePipelineStopsTimerAndCountsOnce", !exited.GetProperty("IsRunning").GetBoolean() &&
                heldExit.GetProperty("Activity").GetString() == "맵 나감" &&
                heldExit.GetProperty("Course").ValueKind == JsonValueKind.Null &&
                heldExit.GetProperty("RecentRuns")[0].GetProperty("ElapsedSeconds").GetDouble() == exitTime &&
                heldExit.GetProperty("RecentRuns")[0].GetProperty("Deaths").GetInt32() == 0);
            ReplaceCapture(start);
            var reentered = await WaitForActivity("맵 시작");
            Check("courseExitImagePipelineReentryResumesRun", reentered.GetProperty("IsRunning").GetBoolean() &&
                reentered.GetProperty("RecentRuns").GetArrayLength() == 1 &&
                reentered.GetProperty("Course").GetProperty("Deaths").GetInt32() == 0);
            service.SetEndlessClears(0);
            ReplaceCapture(Resize(clear, 1920, 1080));
            var cleared = await WaitForActivity("맵 클리어!");
            var clearTime = cleared.GetProperty("RecentRuns")[0].GetProperty("ElapsedSeconds").GetDouble();
            await Task.Delay(1100);
            var heldClear = JsonSerializer.SerializeToElement(service.Snapshot());
            Check("courseClearImagePipelineStopsTimerAndCountsOnce", !cleared.GetProperty("IsRunning").GetBoolean() &&
                heldClear.GetProperty("Activity").GetString() == "맵 클리어!" &&
                heldClear.GetProperty("Course").ValueKind == JsonValueKind.Null &&
                heldClear.GetProperty("RecentRuns")[0].GetProperty("ElapsedSeconds").GetDouble() == clearTime &&
                heldClear.GetProperty("TotalClears").GetInt32() == 1 && heldClear.GetProperty("EndlessClears").GetInt32() == 0 && heldClear.GetProperty("ClearOcrPending").GetBoolean());
            ReplaceCapture(new GameFrame(start.Width, start.Height, normalPixels));
            var ordinaryStart = await WaitForActivity("맵 시작");
            ReplaceCapture(Resize(clear, 1920, 1080));
            var ordinaryClear = await WaitForActivity("맵 클리어!");
            Check("ordinaryAfterEndlessImagePipeline", !ordinaryStart.GetProperty("IsEndless").GetBoolean() &&
                ordinaryClear.GetProperty("TotalClears").GetInt32() == 2 && ordinaryClear.GetProperty("EndlessClears").GetInt32() == 0);
        }
        await service.StopAsync();
        // These tests use a fake text reader and a full-size card. Run
        // them even when an external title reader has not been installed.
        await CheckSlowNamesAsync(Check, Path.GetDirectoryName(path)!, card,
            Resize(clear, 1920, 1080), ocr.TesseractPath);
        {
            var scorePath = Path.Combine(Path.GetDirectoryName(path)!, "score.json");
            var scoreService = new CourseTrackingService(scorePath, (_, _, _) => Task.FromResult<int?>(86));
            var route = MapVerification.PurpleTestMap();
            var scoreImage = imagePath + ".score.png"; route.SaveCrop(scoreImage, 0, 0, 1, 1);
            ocr.ImagePath = scoreImage;
            using var obs = new ObsWebSocketClient();
            scoreService.SetEndlessClears(341);
            await scoreService.StartAsync(obs, ocr);
            async Task<bool> WaitForScore()
            {
                for (var i = 0; i < 70; i++)
                {
                    await Task.Delay(100);
                    if (JsonSerializer.SerializeToElement(scoreService.Snapshot()).GetProperty("EndlessClears").GetInt32() == 342) return true;
                }
                return false;
            }
            try
            {
                Check("endlessImagePipelineSynchronizesScore", await WaitForScore());
                scoreService.SetEndlessClears(77);
                await Task.Delay(1400);
                Check("heldMapDoesNotUndoManualCorrection",
                    JsonSerializer.SerializeToElement(scoreService.Snapshot()).GetProperty("EndlessClears").GetInt32() == 77);
                var changedFrame = scoreImage + ".next.png"; unreadable.SaveCrop(changedFrame, 0, 0, 1, 1); File.Move(changedFrame, scoreImage, true);
                var endlessRetained = false;
                for (var i = 0; i < 60; i++)
                {
                    await Task.Delay(100);
                    var changed = JsonSerializer.SerializeToElement(scoreService.Snapshot());
                    if (changed.GetProperty("IsEndless").GetBoolean() && !changed.GetProperty("Pending").GetBoolean())
                    { endlessRetained = true; break; }
                }
                Check("unreadableStartKeepsEndlessUntilMainMenu", endlessRetained);
            }
            finally { await scoreService.StopAsync(); }
            var loadedScore = JsonSerializer.SerializeToElement(new CourseTrackingService(scorePath).Snapshot());
            Check("endlessScorePersistsSeparatelyFromMapHistory", loadedScore.GetProperty("EndlessClears").GetInt32() == 77 && loadedScore.GetProperty("RecentRuns").GetArrayLength() == 0);
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var scoreCalls = 0;
            var slowService = new CourseTrackingService(scorePath + ".slow", async (_, _, ct) =>
            { Interlocked.Increment(ref scoreCalls); entered.TrySetResult(); await release.Task.WaitAsync(ct); return 50; });
            route.SaveCrop(scoreImage, 0, 0, 1, 1);
            await slowService.StartAsync(obs, ocr);
            try
            {
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                await Task.Delay(2200);
                var replacementFrame = scoreImage + ".start.png";
                card.SaveCrop(replacementFrame, 0, 0, 1, 1);
                File.Move(replacementFrame, scoreImage, true);
                await Task.Delay(700);
                release.TrySetResult();
                var startProcessed = false;
                for (var i = 0; i < 70; i++)
                {
                    await Task.Delay(100);
                    if (JsonSerializer.SerializeToElement(slowService.Snapshot()).GetProperty("Course").ValueKind != JsonValueKind.Null)
                    { startProcessed = true; break; }
                }
                Check("slowLifeOcrDoesNotQueueRepeatedFramesAheadOfStart", startProcessed && scoreCalls == 1);
            }
            finally { release.TrySetResult(); await slowService.StopAsync(); }
        }
        var snapshot = JsonSerializer.SerializeToElement(service.Snapshot());
        Check("courseSnapshotDoesNotExposeObsPassword", !snapshot.GetRawText().Contains("Password") && snapshot.TryGetProperty("Course", out _));
        Check("courseSeparateStorePersists", File.Exists(path) && JsonSerializer.Deserialize<CourseTrackingData>(File.ReadAllText(path)) is not null);
        try { Check("courseObsProtocolAuthFragmentedScreenshotAndError", await ObsProtocolVerification.RunAsync()); }
        catch (Exception ex) { Check("courseObsProtocolAuthFragmentedScreenshotAndError", false); errors.Add(ex.ToString()); }
        Check("queuedObsRequestRejectsShutdown", await ObsProtocolVerification.CheckQueuedShutdownAsync());
        using (var httpServer = new OverlayServer(service.OverlaySnapshot, 0))
        {
            httpServer.Start(); using var http = new System.Net.Http.HttpClient();
            foreach (var kind in new[] { "overlay", "time", "code", "clears", "deaths", "title", "creator", "status", "mode", "attempt", "lives", "note", "source" })
            {
                using var removed = await http.GetAsync($"http://127.0.0.1:{httpServer.Port}/course-{kind}.html");
                Check("removedMapUrl_" + kind, removed.StatusCode == System.Net.HttpStatusCode.NotFound);
            }
            foreach (var route in new[] { "/viewer.html", "/guide.html", "/overlay.html", "/api/public-state" })
            {
                using var removed = await http.GetAsync($"http://127.0.0.1:{httpServer.Port}{route}");
                Check("removedPublicRoute_" + route, removed.StatusCode == System.Net.HttpStatusCode.NotFound);
            }
            var combined = await http.GetStringAsync($"http://127.0.0.1:{httpServer.Port}/course-combined.html");
            Check("combinedRouteServes1920Canvas", combined.Contains("width:1920px;height:1080px") && combined.Contains("OverlayLayout") && combined.Contains("postMessage"));
            foreach (var (name, mime) in new[] { ("NotoSansKR-Bold.ttf", "font/ttf"), ("Pretendard-Bold.woff2", "font/woff2") })
            {
                using var response = await http.GetAsync($"http://127.0.0.1:{httpServer.Port}/fonts/{name}");
                var font = await response.Content.ReadAsByteArrayAsync();
                using var embedded = typeof(OverlayServer).Assembly.GetManifestResourceStream(
                    "Smm2ChallengeTracker.App.Assets." + name)!;
                Check("localOverlayFont_" + name, response.IsSuccessStatusCode && combined.Contains("/fonts/" + name) &&
                    response.Content.Headers.ContentType?.MediaType == mime && response.Headers.CacheControl?.Private == true &&
                    System.Security.Cryptography.SHA256.HashData(embedded).SequenceEqual(System.Security.Cryptography.SHA256.HashData(font)));
            }
            using var missingFont = await http.GetAsync($"http://127.0.0.1:{httpServer.Port}/fonts/unknown.ttf");
            Check("onlyPackagedFontsServed", missingFont.StatusCode == System.Net.HttpStatusCode.NotFound &&
                !combined.Contains("data:font/"));
            var spritePage = combined;
            Check("originalMarioSpriteEmbedded", spritePage.Contains("data:image/png;base64,") && !spritePage.Contains("__MARIO_DEATH__"));
            var state = await http.GetStringAsync($"http://127.0.0.1:{httpServer.Port}/api/course-state");
            Check("courseApiServesCurrentRecordWithoutSecrets", state.Contains("RecentRuns") && !state.Contains("Password") && !state.Contains("TesseractPath"));
        }
        return checks;
    }
    private static void CheckStorage(Action<string, bool> check, string path, DateTimeOffset at)
    {
        var tracker = new CourseTracker();
        tracker.Apply(CourseSignal.Start, at, new CourseInfo("123-456-789", "Original", "", "일반", null));
        tracker.Current!.TimeLimit = 300; // Value from a previous tracker version.
        tracker.Data.OverlayLayout.Add(new CourseOverlayElement { X = 25 });
        tracker.Data.OverlayDirections["course-time"] = "left";
        tracker.Data.OverlayFontPoints["course-time"] = 72;
        var checkpoint = tracker.Checkpoint(at.AddSeconds(7));
        tracker.Current.Title = "Changed";
        tracker.Data.OverlayLayout[0].X = 80;
        tracker.Data.OverlayDirections.Clear();
        tracker.Data.OverlayFontPoints.Clear();
        tracker.Data.LifePoints.Add(new(at, 10, null));
        tracker.Data.EndlessHistory.Add(new(at, 10, null, "test", null));
        check("checkpointOwnsMutableData", checkpoint.Runs.Single().Title == "Original" &&
            checkpoint.Runs[0].ElapsedSeconds == 7 && tracker.Current.ElapsedSeconds == 0 &&
            checkpoint.OverlayLayout[0].X == 25 && checkpoint.OverlayDirections["course-time"] == "left" &&
            checkpoint.OverlayFontPoints["course-time"] == 72 && checkpoint.LifePoints.Count == 0 &&
            checkpoint.EndlessHistory.Count == 0);

        var backup = path + ".bak";
        var good = JsonSerializer.Serialize(checkpoint);
        File.WriteAllText(backup, good);
        File.WriteAllText(path, "{");
        var recovered = new CourseTrackingService(path);
        var id = recovered.ReadPlayHistory().Single().Id;
        // Deny replacement on Windows, then retry using the same service.
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            try { recovered.SaveNote(id, "blocked"); check("lockedSaveFails", false); }
            catch (IOException) { check("lockedSaveFails", true); }
        }
        check("failedRecoveryKeepsBackupAndRollsBackNote",
            File.ReadAllText(backup) == good && recovered.ReadPlayHistory().Single().Note == "");
        recovered.SaveNote(id, "first");
        var first = File.ReadAllText(path);
        var run = JsonSerializer.Deserialize<CourseTrackingData>(first)!.Runs.Single();
        check("firstRecoveryProtectsBackup", File.ReadAllText(backup) == good &&
            run.Note == "first" && run.TimeLimit == 300 && run.ElapsedSeconds == 7);
        recovered.SaveNote(id, "second");
        check("nextSaveRotatesValidBackup", File.ReadAllText(backup) == first &&
            new CourseTrackingService(path).ReadPlayHistory().Single().Note == "second");
    }

    private static async Task CheckSlowNamesAsync(Action<string, bool> check, string directory,
        GameFrame start, GameFrame clear, string engine)
    {
        var path = Path.Combine(directory, "name-reader.png");
        var state = Path.Combine(directory, "name-reader.json");
        var options = new CourseConnectionSettings
        {
            // A bare command name enables the injected name reader.
            // No external command runs while the test shows cards or results.
            TesseractPath = File.Exists(engine) ? engine : "mock-name-reader",
            ImagePath = path,
            CaptureIntervalMs = 100
        };
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var service = new CourseTrackingService(state, null, async (_, _, token) =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                entered.TrySetResult();
                await release.Task.WaitAsync(token);
                return ("First", "Alice");
            }
            throw new IOException("Private OCR diagnostic");
        });

        void ReplaceImage(GameFrame frame)
        {
            var next = path + ".next.png";
            frame.SaveCrop(next, 0, 0, 1, 1);
            File.Move(next, path, true);
        }

        async Task<bool> WaitFor(Func<bool> condition)
        {
            for (int i = 0; i < 60; i++)
            {
                if (condition()) return true;
                await Task.Delay(100);
            }
            return false;
        }

        using var obs = new ObsWebSocketClient();
        ReplaceImage(start);
        await service.StartAsync(obs, options);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(8));
            check("codeVisibleBeforeLabels", service.ReadPlayHistory().Single().Code == "CW1-1L0-JNG");
            var pending = JsonSerializer.SerializeToElement(service.OverlaySnapshot());
            check("nameLookupDoesNotPauseTimer", !pending.GetProperty("Pending").GetBoolean() &&
                pending.GetProperty("Course").GetProperty("NamesPending").GetBoolean());
            check("pendingNamesNotSaved", !File.ReadAllText(state).Contains("NamesPending"));
            ReplaceImage(clear);
            check("slowLabelsCannotDelayClear",
                await WaitFor(() => service.ReadPlayHistory().First().ClearedAt.HasValue));
            ReplaceImage(start);
            check("newAttemptStartsWhilePreviousNamesPending",
                await WaitFor(() => service.ReadPlayHistory().Count == 2));
            check("bothAttemptsAwaitNames", service.ReadPlayHistory().All(run => run.NamesPending));

            release.TrySetResult();
            check("nameFailureReachesOperator", await WaitFor(() => service.TextNotice.Length > 0));
            var runs = service.ReadPlayHistory();
            check("successAndFailureFinishNames", runs.All(run => !run.NamesPending));
            var savedRuns = JsonSerializer.Deserialize<CourseTrackingData>(File.ReadAllText(state))!.Runs;
            check("lateNamesSavedBeforeStop", savedRuns.Count == 2 &&
                savedRuns[0].Title == "First" && savedRuns[0].Creator == "Alice" && savedRuns[1].Title == "");
            check("lateNamesBelongToOriginalRun", runs.Count == 2 &&
                runs[0].Title == "First" && runs[1].Title == "" && runs[1].Attempt == 2);
            var overlay = JsonSerializer.SerializeToElement(service.OverlaySnapshot());
            check("nameFailurePreservesCodeAndStaysOffStream",
                overlay.GetProperty("Course").GetProperty("Code").GetString() == "CW1-1L0-JNG" &&
                overlay.GetProperty("Error").GetString() == "" &&
                !overlay.GetRawText().Contains("Private OCR diagnostic"));
        }
        finally
        {
            release.TrySetResult();
            await service.StopAsync();
        }

        var correction = new CourseInfo("CW1-1L0-JNG", "New title", "Bob", "일반", null);
        service.CorrectCurrent(correction);
        service.CorrectCurrent(correction with { Title = "Final", Creator = " " });
        check("blankCreatorPreservesPreviousValue", service.ReadPlayHistory().Last().Creator == "Bob");
        service.CorrectCurrent(correction with { Title = "", Creator = "Carol" });
        var saved = new CourseTrackingService(state).ReadPlayHistory().Last();
        check("blankTitlePreservesPreviousValue", saved.Title == "Final" && saved.Creator == "Carol");
        try
        {
            service.CorrectCurrent(correction with { Title = "", Creator = "" });
            check("emptyCorrectionRejected", false);
        }
        catch (InvalidOperationException) { check("emptyCorrectionRejected", true); }
    }

    public static async Task<bool> RunReportAsync(string path)
    {
        var errors = new List<string>();
        var checks = await RunAsync(errors);
        var report = new
        {
            verifiedAt = DateTimeOffset.Now,
            externalOcr = CourseVision.HasTextReader(TestSettings()),
            checks,
            errors
        };
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(report,
            new JsonSerializerOptions { WriteIndented = true }));
        return errors.Count == 0 && checks.Values.All(x => x);
    }
}
