using Smm2ChallengeTracker.App.Models;

namespace Smm2ChallengeTracker.App.Services;

// Small ordered frame sequences. They need no console, OBS instance or video files.
internal static class AttemptVerification
{
    private static readonly byte[] FirstCode = Enumerable.Range(0, 200).Select(x => (byte)x).ToArray();
    private static readonly byte[] NextCode = FirstCode.Reverse().ToArray();

    internal static void Run(Action<string, bool> check, DateTimeOffset at)
    {
        CheckNativeWindow(check, at);
        CheckSkip(check, at);
        CheckCardResume(check, at);
        CheckMapBeforePlayback(check, at);
        CheckCoveredCard(check, at);
        CheckInterruptedFade(check, at);
        CheckFrozenTimer(check, at);
        CheckResultButtons(check);
        CheckTransitions(check, at);
        CheckOwnership(check, at);
        CheckAlbumAndCadence(check, at);
    }

    private static void CheckNativeWindow(Action<string, bool> check, DateTimeOffset at)
    {
        // Keep the real reference HUD. Alternating the lower half prevents
        // brightness from settling even though the HUD is perfectly readable.
        var game = CourseVision.Reference("video-death.png");
        var title = CourseVision.Reference("video-course-start.png");
        var black = new GameFrame(1920, 1080, new byte[1920 * 1080 * 4]);
        var moving = game with { Pixels = (byte[])game.Pixels.Clone() };
        Array.Clear(moving.Pixels, moving.Pixels.Length / 2, moving.Pixels.Length / 2);

        foreach (var (interval, window) in new[] { (500, 3), (100, 15) })
        {
            using var detector = new HudDeathDetector(interval);
            var now = at;
            var output = new List<HudTransition>();
            void Feed(GameFrame frame, int count = 1)
            {
                for (int i = 0; i < count; i++)
                {
                    output.AddRange(detector.ObserveTransitions(frame, now));
                    now = now.AddMilliseconds(interval);
                }
            }

            Feed(title, 3);
            Feed(black, 2);
            Feed(game, 4);
            check($"nativeLearnsStart_{interval}",
                output.Count == 1 && output[0].Kind == HudTransitionKind.CourseStart);

            var fade = now;
            Feed(black, 3);
            var resumed = now;
            for (int i = 0; i < window; i++)
                Feed(i % 2 == 0 ? game : moving);
            check($"movingSceneBoundedAfterFade_{interval}", output.Count == 2 &&
                output[1] == new HudTransition(fade, HudTransitionKind.Restart) &&
                (now - resumed).TotalSeconds <= 1.5);

            var next = now;
            Feed(black, 2);
            Feed(moving);
            Feed(game);
            Feed(black);
            check($"nextBlackCannotBecomePostFrame_{interval}", output.Count == 3 &&
                output[2] == new HudTransition(next, HudTransitionKind.Restart));

            Feed(black, 5);
            Feed(game, 4);
            check($"unstableLeadInCannotReachEarlierBlack_{interval}",
                output.Count == 4 && output[3].Kind == HudTransitionKind.Restart);
        }
    }

    private static void CheckSkip(Action<string, bool> check, DateTimeOffset at)
    {
        foreach (int? lives in new int?[] { 12, 13, 14, null })
        {
            var filter = new AttemptFilter();
            DateTimeOffset? See(double seconds, CourseSignal signal, byte[]? code = null,
                int? count = null, bool skipping = false, bool black = false) =>
                filter.Observe(new(new(signal, 1, true), default, code, Skipping: skipping, CardLives: count),
                    at.AddSeconds(seconds), black, []);

            See(0, CourseSignal.Start, FirstCode, 13);
            See(3, CourseSignal.Start, FirstCode, 13);
            See(4, CourseSignal.Unknown, black: true);
            See(5, CourseSignal.Playing);
            See(6, CourseSignal.Playing, skipping: true);
            See(8, CourseSignal.Unknown, black: true);
            var first = See(10, CourseSignal.Start, NextCode);
            var second = See(10.5, CourseSignal.Start, NextCode, lives);
            var third = See(12, CourseSignal.Start, NextCode, lives);
            DateTimeOffset? expected = lives == 12 ? at.AddSeconds(6) : null;
            check("skipChecksLivesOnce_" + (lives?.ToString() ?? "missing"),
                first == null && second == expected && third == null);

            var tracker = new CourseTracker();
            tracker.Apply(CourseSignal.Start, at, new("AAA-BBB-CCC", "", "", "어마챌", 13));
            if (second is { } death) tracker.Apply(CourseSignal.HudRestart, death);
            tracker.Apply(CourseSignal.Start, at.AddSeconds(10.5), new("DDD-EEE-FFF", "", "", "어마챌", lives));
            check("skipKeepsDeathOnOldCourse_" + (lives?.ToString() ?? "missing"),
                tracker.Data.Runs.Count == 2 && tracker.Data.Runs[0].Deaths == (lives == 12 ? 1 : 0) &&
                tracker.Current is { Code: "DDD-EEE-FFF", Deaths: 0 });
        }
    }

    private static void CheckCardResume(Action<string, bool> check, DateTimeOffset at)
    {
        var filter = new AttemptFilter();
        DateTimeOffset? See(double t, CourseSignal signal, bool dark = false) =>
            filter.Observe(new(new(signal, 1, false), default,
                signal == CourseSignal.Start ? FirstCode : null), at.AddSeconds(t), dark, []);

        See(0, CourseSignal.Start);
        See(3, CourseSignal.Start);
        See(4, CourseSignal.Unknown, true);
        See(5, CourseSignal.Playing);
        See(6, CourseSignal.Playing);
        See(7, CourseSignal.Start);
        var first = See(8, CourseSignal.Unknown, true);
        filter.Interrupt();
        See(25, CourseSignal.Start);
        check("returnToSameRetryDoesNotSwitchMode", filter.HeldCard);
        check("returnToSameRetryDoesNotChargeTwice",
            first != null && See(25.8, CourseSignal.Unknown, true) == null);

        See(27, CourseSignal.Playing);
        See(28, CourseSignal.Playing);
        See(30, CourseSignal.Start);
        filter.Interrupt();
        See(40, CourseSignal.Start);
        check("retryInterruptedBeforeFadeStillCountsOnce",
            See(41, CourseSignal.Unknown, true) != null && See(41.5, CourseSignal.Unknown, true) == null);
    }

    private static void CheckMapBeforePlayback(Action<string, bool> check, DateTimeOffset at)
    {
        var filter = new AttemptFilter();
        DateTimeOffset? See(double t, CourseSignal signal, bool dark = false, bool lives = false) =>
            filter.Observe(new(new(signal, 1, lives), default,
                signal == CourseSignal.Start ? FirstCode : null), at.AddSeconds(t), dark, []);

        See(0, CourseSignal.Start, lives: true);
        See(4, CourseSignal.Unknown, dark: true);
        See(5, CourseSignal.Playing);
        See(6, CourseSignal.Playing);
        See(7, CourseSignal.Start, lives: true);
        var death = See(8, CourseSignal.Unknown, dark: true);

        See(9, CourseSignal.EndlessMap);
        check("recordedMapWaitsForSwitchControls", death != null && filter.HeldCard);
        filter.EnterPlayback(at.AddSeconds(9.5));
        See(29, CourseSignal.Start);
        See(29.5, CourseSignal.Start);
        check("cardWithoutLivesAfterRecordedMapStaysHeld", filter.HeldCard);
        check("recordedMapCannotChargeSameDeathTwice",
            See(30, CourseSignal.Unknown, dark: true) == null);

        See(31, CourseSignal.EndlessMap);
        bool heldOnce = filter.HeldCard;
        See(31.5, CourseSignal.EndlessMap);
        check("sustainedMapAfterRetryEndsCourse", heldOnce && !filter.HeldCard);
        See(32, CourseSignal.EndlessMap);
        check("ordinaryMapNeedsNoExtraSample", !filter.HeldCard);
    }

    private static void CheckCoveredCard(Action<string, bool> check, DateTimeOffset at)
    {
        var card = new FrameEvidence(new(CourseSignal.Start, 1, true), default,
            FirstCode, CardTitle: FirstCode, VerifiedCode: "CW1-1L0-JNG");
        var black = new FrameEvidence(new(CourseSignal.Unknown, 0, false), default, null);
        var play = new FrameEvidence(new(CourseSignal.Playing, 1, true), default, null);
        var covered = (byte[])FirstCode.Clone();
        Array.Fill(covered, (byte)155, 0, 30);

        bool IsRetry(FrameEvidence next)
        {
            var filter = new RetryCard();
            filter.Observe(card, at, false);
            filter.Observe(black, at.AddSeconds(4), true);
            filter.Observe(play, at.AddSeconds(5), false);
            filter.Observe(play, at.AddSeconds(6), false);
            filter.Observe(next, at.AddSeconds(8), false);
            filter.Observe(next, at.AddSeconds(8.5), false);
            bool held = filter.Held;
            return filter.Observe(black, at.AddSeconds(9), true) != null && held;
        }

        var partial = card with { CardCode = covered, VerifiedCode = null };
        check("partlyCoveredRetryKeepsOriginalCourse", IsRetry(partial));
        check("partialCodeAloneCannotProveRetry", !IsRetry(partial with { CardTitle = NextCode }));
        check("titleAloneCannotProveRetry", !IsRetry(partial with { CardCode = NextCode }));
        check("distinctVerifiedCodeBeatsSameTitle", !IsRetry(card with { VerifiedCode = "4F6-L2R-VFF" }));
        check("verifiedRetrySurvivesObscuredLabel", IsRetry(card with { CardCode = NextCode }));
    }

    private static void CheckResultButtons(Action<string, bool> check)
    {
        var vision = new CourseVision();
        var frame = new GameFrame(1920, 1080, new byte[1920 * 1080 * 4]);
        void Fill(int x, int y, int width, int height, byte r, byte g, byte b)
        {
            for (int row = y; row < y + height; row++)
            for (int col = x; col < x + width; col++)
            {
                int i = (row * frame.Width + col) * 4;
                frame.Pixels[i] = b;
                frame.Pixels[i + 1] = g;
                frame.Pixels[i + 2] = r;
            }
        }

        ResultChoice Choice() => FrameEvidence.Read(vision, frame).Choice;
        Fill(0, 0, 1920, 1080, 88, 69, 0);
        Fill(620, 730, 520, 130, 22, 3, 2);
        Fill(1260, 730, 570, 130, 88, 87, 90);
        check("resultButtonsNeedHeader", Choice() == ResultChoice.None);
        Fill(0, 0, 1920, 180, 5, 9, 76);
        check("dimResultRetry", Choice() == ResultChoice.Retry);
        Fill(620, 730, 520, 130, 88, 87, 90);
        check("unselectedResultsDoNotRestart", Choice() == ResultChoice.None);
        Fill(1260, 730, 570, 130, 22, 3, 2);
        check("dimResultsFinish", Choice() == ResultChoice.Finish);
        Fill(620, 730, 520, 130, 86, 140, 94);
        check("resultsNeedNeutralButton", Choice() == ResultChoice.None);
    }

    private static void CheckTransitions(Action<string, bool> check, DateTimeOffset at)
    {
        var filter = new AttemptFilter();
        DateTimeOffset? See(double t, CourseSignal signal, bool black = false,
            bool fading = false, ResultChoice choice = ResultChoice.None, params HudTransition[] events) =>
            filter.Observe(new(new(signal, 1, false), default, null, Choice: choice, Fading: fading),
                at.AddSeconds(t), black, events);
        HudTransition Change(double t, HudTransitionKind kind) => new(at.AddSeconds(t), kind);

        See(0, CourseSignal.Death);
        check("suspendAfterXIsOneDeath", See(1, CourseSignal.Suspend) == at &&
            See(1.5, CourseSignal.Suspend) == null);
        See(3, CourseSignal.Death);
        check("oldXDoesNotChargeLaterSuspension", See(15, CourseSignal.Suspend) == null);

        See(20, CourseSignal.PauseMenu);
        See(20.4, CourseSignal.Playing);
        See(20.8, CourseSignal.Unknown, black: true);
        check("unpauseThenPipeIsNotRestart", See(22, CourseSignal.Playing,
            events: [Change(20.8, HudTransitionKind.Move)]) == null);

        See(25, CourseSignal.PauseMenu);
        See(25.4, CourseSignal.Playing, fading: true);
        See(25.8, CourseSignal.Unknown, black: true);
        check("dimMenuDoesNotCancelRestart", See(27, CourseSignal.Playing,
            events: [Change(25.8, HudTransitionKind.Restart)]) == at.AddSeconds(25.8));

        See(28, CourseSignal.PauseMenu);
        See(28.1, CourseSignal.Unknown, black: true);
        var toolbar = new FrameEvidence(new(CourseSignal.Playing, 1, false), default, null,
            Clock: [255, 240, 219, 255]);
        check("desktopAfterPauseIsNotRestart", filter.Observe(toolbar, at.AddSeconds(28.5),
            false, [Change(28.1, HudTransitionKind.Restart)]) == null);
        check("discardedDesktopFadeCannotResurface", See(29, CourseSignal.Playing,
            events: [Change(28.1, HudTransitionKind.Move)]) == null);

        See(30, CourseSignal.Restart);
        See(30.4, CourseSignal.Exit);
        See(30.6, CourseSignal.Unknown, black: true);
        check("exitCancelsMenuSelection", See(32, CourseSignal.Playing,
            events: [Change(30.6, HudTransitionKind.Restart)]) == null);

        foreach (var kind in Enum.GetValues<HudTransitionKind>())
        {
            filter = new AttemptFilter();
            See(35, CourseSignal.Playing, choice: ResultChoice.Retry);
            See(35.5, CourseSignal.Playing, fading: true);
            See(36, CourseSignal.Unknown, black: true);
            var counted = See(38, CourseSignal.Playing, events: [Change(36, kind)]);
            bool resumed = kind is HudTransitionKind.CourseStart or HudTransitionKind.Restart or HudTransitionKind.Move;
            check("replayFromResultsDoesNotChargeDeath_" + kind, counted == null && filter.PlayAgain == resumed);
        }

        See(40, CourseSignal.Playing, choice: ResultChoice.Retry);
        See(40.2, CourseSignal.Playing, choice: ResultChoice.Finish);
        See(40.5, CourseSignal.Unknown, black: true);
        check("finishCancelsResultsRetry", See(42, CourseSignal.Playing,
            events: [Change(40.5, HudTransitionKind.CourseStart)]) == null && !filter.PlayAgain);
        See(44, CourseSignal.Playing, choice: ResultChoice.Retry);
        See(46, CourseSignal.Unknown, black: true);
        check("staleResultsRetryCannotStartCourse", See(48, CourseSignal.Playing,
            events: [Change(46, HudTransitionKind.Restart)]) == null && !filter.PlayAgain);
    }

    private static void CheckOwnership(Action<string, bool> check, DateTimeOffset at)
    {
        var tracker = new CourseTracker();
        var first = new CourseInfo("AAA-BBB-CCC", "A", "", "일반", null);
        tracker.Apply(CourseSignal.Start, at, first);
        tracker.Apply(CourseSignal.Start, at.AddSeconds(1));
        tracker.Apply(CourseSignal.HudRestart, at.AddSeconds(2));
        check("unknownCardDoesNotChangePreviousCount", tracker.Current?.Deaths == 0);
        tracker.Apply(CourseSignal.Start, at.AddSeconds(3), first with { Code = "DDD-EEE-FFF" });
        check("newIdentityDiscardsUnknownDeath", tracker.Data.Runs.All(r => r.Deaths == 0));
        tracker.Apply(CourseSignal.Clear, at.AddSeconds(4));
        tracker.Apply(CourseSignal.PlayAgain, at.AddSeconds(6));
        check("clearedCourseGetsNewAttempt", tracker.Current is { Attempt: 2, Deaths: 0 } &&
            tracker.Data.Runs.Count == 3 && tracker.Data.Runs[1].ClearedAt.HasValue);
        tracker.Apply(CourseSignal.HudRestart, at.AddSeconds(5));
        check("delayedFadeCannotCrossAttemptBoundary", tracker.Current?.Deaths == 0);
    }

    private static void CheckInterruptedFade(Action<string, bool> check, DateTimeOffset at)
    {
        var pause = new FadeCues();
        var menu = new FrameEvidence(new(CourseSignal.PauseMenu, 1, false), default, null);
        pause.Observe(menu, at);
        pause.EnterFade(at.AddSeconds(.4));
        pause.Observe(new(new(CourseSignal.Playing, 1, false), default, null, Clock: [0, 1, 0]),
            at.AddSeconds(2.3));
        pause.Observe(menu, at.AddSeconds(2.4));
        check("blackCutBetweenPausedFramesIsNotDeath", !pause.Take(at.AddSeconds(.4)));

        DateTimeOffset? BeforeAlbum(bool endless, int marks, double duration,
            bool alreadySettled = false, double gap = .5)
        {
            var filter = new AttemptFilter();
            var start = new FrameEvidence(new(CourseSignal.Start, 1, endless), default, FirstCode);
            var x = new FrameEvidence(new(CourseSignal.Death, 1, false), default, null);
            var dark = new FrameEvidence(new(CourseSignal.Unknown, 1, false), default, null);
            filter.Observe(start, at, false, []);
            var fade = at.AddSeconds(8);
            for (int i = marks; i > 0; --i)
                filter.Observe(x, fade.AddSeconds(-gap - (i - 1) * .5), false, []);
            filter.Observe(dark, fade, true, []);
            if (alreadySettled)
                filter.Observe(new(new(CourseSignal.Playing, 1, false), default, null),
                    fade.AddSeconds(1), false, [new(fade, HudTransitionKind.Restart)]);
            return filter.EnterPlayback(fade.AddSeconds(duration));
        }

        check("albumCoversNormalRespawn", BeforeAlbum(false, 5, 2) == at.AddSeconds(8));
        check("oneFrameBetweenLastXAndBlack", BeforeAlbum(false, 5, 2, gap: 1) == at.AddSeconds(8));
        check("oldXDoesNotChargeAlbum", BeforeAlbum(false, 5, 2, gap: 2) == null);
        check("albumWithoutLiveXDoesNotCount", BeforeAlbum(false, 0, 2) == null);
        check("albumAfterBriefXDoesNotCount", BeforeAlbum(false, 1, 2) == null);
        check("albumAfterShortFadeDoesNotCount", BeforeAlbum(false, 5, .5) == null);
        check("albumAfterRealRespawnNeverChargesTwice", BeforeAlbum(false, 5, 2, true) == null);
        check("albumInEndlessStillWaitsForRetryCard", BeforeAlbum(true, 5, 2) == null);
    }

    private static void CheckFrozenTimer(Action<string, bool> check, DateTimeOffset at)
    {
        DateTimeOffset? Replay(HudTransitionKind kind, bool ticking = true, bool endless = false,
            int heldFrames = 5)
        {
            byte[] first = [0, 0, 255, 255, 0, 0, 255, 255];
            byte[] second = [0, 0, 255, 255, 255, 255, 0, 0];
            var filter = new AttemptFilter();
            var start = new FrameEvidence(new(CourseSignal.Start, 1, endless), default, FirstCode);
            var dark = new FrameEvidence(new(CourseSignal.Unknown, 1, false), default, null);
            var playing = new FrameEvidence(new(CourseSignal.Playing, 1, false), default, null,
                Clock: first);
            filter.Observe(start, at, false, []);
            filter.Observe(playing, at.AddSeconds(2), false, []);
            if (ticking) playing = playing with { Clock = second };
            for (int i = 0; i < heldFrames; i++)
                filter.Observe(playing, at.AddSeconds(2.5 + i * .5), false, []);

            var fade = at.AddSeconds(2.5 + heldFrames * .5);
            filter.Observe(dark, fade, true, []);
            return filter.Observe(playing, fade.AddSeconds(1), false, [new(fade, kind)]);
        }

        check("frozenTimerAndHudResetConfirmFall", Replay(HudTransitionKind.Restart) != null);
        check("frozenTimerCannotTurnPipeIntoDeath", Replay(HudTransitionKind.Move) == null);
        check("frozenTimerCannotTurnEntryIntoDeath", Replay(HudTransitionKind.CourseStart) == null);
        check("timerNeedsObservedTick", Replay(HudTransitionKind.Restart, ticking: false) == null);
        check("briefClockPauseDoesNotArm", Replay(HudTransitionKind.Restart, heldFrames: 3) == null);
        check("endlessWaitsForCardInsteadOfTimer", Replay(HudTransitionKind.Restart, endless: true) == null);
    }

    private static void CheckAlbumAndCadence(Action<string, bool> check, DateTimeOffset at)
    {
        var album = new SwitchPlayback();
        check("albumControlsCanDisappearBriefly", album.Observe(true, false, at) &&
            album.Observe(false, false, at.AddMilliseconds(500)));
        check("albumClosingBlackIsIgnored", album.Observe(false, true, at.AddSeconds(1)) &&
            !album.Observe(false, false, at.AddSeconds(1.1)));
        check("albumWithoutClosingBlackEventuallyResumes", album.Observe(true, false, at.AddSeconds(2)) &&
            !album.Observe(false, false, at.AddSeconds(3.5)));

        var cadence = new CaptureCadence(500, true);
        var playing = new CaptureResult(new(CourseSignal.Playing, 1, false), false, false, false, null, null);
        var x = playing with { Detection = new(CourseSignal.Death, 1, false) };
        check("shortFadeModeIsOptIn", new CaptureCadence(500, false).Next(x, at) == 500);
        check("shortFadeBurstExpires", cadence.Next(x, at) == 100 &&
            cadence.Next(playing, at.AddSeconds(1)) == 100 && cadence.Next(playing, at.AddSeconds(2)) == 500);
        var card = playing with { Detection = new(CourseSignal.Start, 1, false) };
        cadence.Next(card, at.AddSeconds(2.5));
        check("dimTitleStartsShortFadeBurst",
            cadence.Next(card with { HeldCard = true }, at.AddSeconds(2.8)) == 100);
        cadence.Next(x, at.AddSeconds(3));
        check("albumStopsBurst", cadence.Next(playing with { Playback = true }, at.AddSeconds(3.5)) == 500);

        var black = playing with { Dark = true };
        cadence.Next(x, at.AddSeconds(5));
        cadence.Next(black, at.AddSeconds(5.1));
        cadence.Next(playing, at.AddSeconds(6.1));
        check("burstKeepsFullHudWindow", cadence.Next(playing, at.AddSeconds(7.5)) == 100 &&
            cadence.Next(playing, at.AddSeconds(7.6)) == 500);
        cadence.Next(x, at.AddSeconds(10));
        cadence.Next(black, at.AddSeconds(10.1));
        check("blackInputDoesNotKeepBurstAlive", cadence.Next(black, at.AddSeconds(12)) == 500 &&
            cadence.Next(playing, at.AddSeconds(13)) == 500);
        var map = playing with { MapVisible = true };
        check("shortMapCanSupplySeveralReadings", cadence.Next(map, at.AddSeconds(14)) == 100 &&
            cadence.Next(map, at.AddSeconds(14.5)) == 100);
        check("idleMapReturnsToConfiguredInterval", cadence.Next(map, at.AddSeconds(16)) == 500);
        check("fixedRateIgnoresMap", new CaptureCadence(500, false).Next(map, at) == 500);
    }
}
