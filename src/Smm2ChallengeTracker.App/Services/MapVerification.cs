using System.IO;
using System.Text.Json;
using Smm2ChallengeTracker.App.Models;

namespace Smm2ChallengeTracker.App.Services;

internal static class MapVerification
{
    // Keep the repository's reference digits and replace only the field color.
    // No personal recordings or stored tracker data are required for this test.
    internal static GameFrame PurpleTestMap()
    {
        var frame = CourseVision.Reference("video-endless-map.png");
        var p = frame.Pixels;
        for (int y = 0; y < frame.Height; y++)
        for (int x = 0; x < frame.Width; x++)
        {
            if (x < 550 && y < 160) continue;
            int i = (y * frame.Width + x) * 4;
            p[i] = 152; p[i + 1] = 66; p[i + 2] = 92;
        }
        return frame;
    }

    internal static void CheckUpgrade(Action<string, bool> check, string path, DateTimeOffset at)
    {
        var saved = new CourseTrackingData
        {
            IsEndless = true,
            EndlessClears = 49191,
            EndlessClearsUpdatedAt = at,
            EndlessClearsSource = "클리어 +1 (화면 확인 대기)",
            ClearOcrPending = true,
            EndlessHistory = [new(at, 15, 49191, "클리어 후 화면 OCR", null)]
        };
        File.WriteAllText(path, JsonSerializer.Serialize(saved));
        var service = new CourseTrackingService(path);
        var broadcast = JsonSerializer.SerializeToElement(service.OverlaySnapshot());
        check("legacyPendingScoreOnlyShownToOperator",
            service.MapReview().Warning.Contains("49191클") &&
            !broadcast.GetProperty("EndlessClearsKnown").GetBoolean() &&
            broadcast.GetProperty("EndlessClears").GetInt32() != 49191 &&
            broadcast.GetProperty("EndlessHistory").GetArrayLength() == 0);

        service.SetEndlessClears(491);
        var reopened = new CourseTrackingService(path);
        var corrected = JsonSerializer.SerializeToElement(reopened.OverlaySnapshot());
        check("correctingLegacyScorePersists", reopened.MapReview().Warning == "" &&
            corrected.GetProperty("EndlessClearsKnown").GetBoolean() &&
            corrected.GetProperty("EndlessClears").GetInt32() == 491 &&
            !corrected.GetProperty("ClearOcrPending").GetBoolean());
    }

    internal static void Run(Action<string, bool> check, DateTimeOffset at)
    {
        var field = PurpleTestMap();
        var digits = EndlessMapReader.Read(field);
        check("fixedDigitsReadCorner", digits.Visible && digits.Center == null && digits.Corner == 342);
        check("lobbyIsNotAConfirmation", !EndlessMapReader.Read(CourseVision.Reference("video-endless-lobby.png")).Visible);
        check("otherDifficultyDoesNotOverwrite", !EndlessMapReader.Read(CourseVision.Reference("video-endless-map.png")).Visible);
        for (int y = 58; y < 158; y++) Array.Clear(field.Pixels, (y * field.Width + 503) * 4, 54 * 4);
        check("hiddenLastDigitIsNotShorterScore", !EndlessMapReader.Read(field).Corner.HasValue);

        check("routeLivesUseFixedDigits",
            EndlessMapReader.ReadMapLives(CourseVision.Reference("video-endless-map.png"), false) == 86);
        check("lobbyLivesUseFixedDigits",
            EndlessMapReader.ReadMapLives(CourseVision.Reference("video-endless-lobby.png"), true) == 87);
        check("missingLifeDisplayIsNotZero",
            EndlessMapReader.ReadMapLives(CourseVision.Reference("video-main-menu.png"), false) == null);

        var gate = new MapConfirmation();
        MapResult? Frame(double t, int? center, int? corner) => gate.Observe(new(true, center, corner), at.AddSeconds(t));
        check("sameTimestampDoesNotVote", Enumerable.Range(0, 8).All(_ => Frame(0, 5088, null) == null));
        gate.Reset();
        check("waitForSecondPosition", Frame(1, 508, null) == null && Frame(1.5, 508, null) == null &&
            Frame(2, null, 508) == null && Frame(2.5, null, 508) is { Value: 508, Both: true });
        check("continuousMapCanOnlyConfirmOnce", Frame(3, null, 508) == null && Frame(3.5, null, 508) == null);
        Frame(6, 508, null); Frame(6.5, 508, null); Frame(7, null, 5088);
        check("mapConflictIsNotAClear", Frame(7.5, null, 5088) is { Conflict: true, Value: null });
        for (var i = 0; i < 5; i++) Frame(10 + i * .5, null, 529);
        check("reentryWithOnlyCorner", Frame(12.5, null, 529) is { Value: 529, Both: false });

        var partial = new CourseTracker();
        partial.ObserveMap(new(at, 492, Partial: true), at.AddSeconds(2));
        check("shortMapCannotSeedUnknownTotal", !partial.Data.EndlessClearsUpdatedAt.HasValue);
        partial.ObserveMap(new(at, 491, Both: true), at);
        partial.ObserveMap(new(at.AddSeconds(3), 492, Partial: true), at.AddSeconds(4));
        check("shortMapCanConfirmOneVisibleStep", partial.Data.EndlessClears == 492);
        partial.ObserveMap(new(at.AddSeconds(5), 494, Partial: true), at.AddSeconds(6));
        check("shortMapCannotSkipNumbers", partial.Data.EndlessClears == 492 && partial.MapWarning.Length > 0);

        var tracker = new CourseTracker();
        tracker.ObserveMap(new(at, 508, Both: true), at);
        void Result(int t, int? value, bool both = true) =>
            tracker.ObserveMap(new(at.AddSeconds(t), value, both), at.AddSeconds(t + 1));
        Result(1, 5088); Result(4, 5088);
        check("repeatedExtraDigitHeld", tracker.Data.EndlessClears == 508 && tracker.SuggestedClears == 5088);
        check("staleReviewCannotApplyAnotherReading", !tracker.ResolveMap(509, true, at.AddSeconds(6)));
        check("keepDoesNotOverwriteOriginalSource", tracker.ResolveMap(5088, false, at.AddSeconds(6)) &&
            tracker.MapWarning == "" && tracker.Data.EndlessClears == 508 &&
            tracker.Data.EndlessClearsSource == "어마챌 지도 확인");
        check("dismissedReadingCannotBeApplied", !tracker.ResolveMap(5088, true, at.AddSeconds(6)));
        Result(7, 0);
        check("newRunZeroNeedsCorrection", tracker.Data.EndlessClears == 508 && tracker.SuggestedClears == 0);
        Result(10, null);
        check("missingMapKeepsLastConfirmed", tracker.Data.EndlessClears == 508 && tracker.MapWarning.Length > 0);
        Result(13, 510);
        check("oneSkippedValueWaits", tracker.Data.EndlessClears == 508);
        Result(16, 511);
        check("twoIndependentMapsRecoverSmallGap", tracker.Data.EndlessClears == 511 && tracker.MapWarning == "");
        Result(19, 513); Result(22, 514, false);
        check("singlePositionCannotResync", tracker.Data.EndlessClears == 511);
        tracker.SetEndlessClears(0, at.AddSeconds(26));
        Result(25, 1);
        check("oldObservationCannotUndoManualReset", tracker.Data.EndlessClears == 0 && tracker.MapWarning == "");

        var legacy = new CourseTrackingData
        {
            IsEndless = true,
            EndlessClears = 5088,
            EndlessClearsSource = "클리어 후 화면 OCR",
            EndlessClearsUpdatedAt = at
        };
        var imported = new CourseTracker(legacy);
        check("legacyAutoReadHeldWithoutErasingHistory",
            !imported.HasConfirmedClears && imported.Data.EndlessClears == 5088);
        imported.ObserveMap(new(at.AddSeconds(1), 508, Partial: true), at.AddSeconds(2));
        check("shortMapCannotValidateLegacyValue", !imported.HasConfirmedClears);
        imported.ObserveMap(new(at.AddSeconds(4), 508, Both: true), at.AddSeconds(6));
        var restored = new CourseTracker(imported.Checkpoint(at.AddSeconds(7)));
        check("freshMapRepairsLegacyExtraDigit", restored.HasConfirmedClears &&
            restored.Data.EndlessClears == 508 && restored.MapWarning == "");
        restored.ObserveMap(new(at.AddSeconds(9), 5088, Both: true), at.AddSeconds(11));
        check("confirmedMapSurvivesRestart", restored.Data.EndlessClears == 508 &&
            restored.SuggestedClears == 5088);
        check("operatorCanAcceptReviewedNumber", restored.ResolveMap(5088, true, at.AddSeconds(12)) &&
            restored.Data.EndlessClears == 5088 && restored.Data.EndlessClearsSource == "수동" &&
            restored.SuggestedClears == null);
        var manual = new CourseTracker(new CourseTrackingData
        {
            EndlessClears = 507, EndlessClearsSource = "수동", EndlessClearsUpdatedAt = at
        });
        check("keepManualValueAcrossUpgrade", manual.HasConfirmedClears && manual.Data.EndlessClears == 507);

        var filter = new AttemptFilter();
        var signature = Enumerable.Range(0, 200).Select(x => (byte)x).ToArray();
        DateTimeOffset? Visit(double t, CourseSignal scene, bool black = false, params HudTransition[] events) =>
            filter.Observe(new(new(scene, 1, false), default, scene == CourseSignal.Start ? signature : null),
                at.AddSeconds(t), black, events);
        Visit(0, CourseSignal.Start); Visit(3, CourseSignal.Start);
        check("longInitialCardIsNotDeath", Visit(4, CourseSignal.Unknown, true) == null);
        Visit(5, CourseSignal.Playing); Visit(6, CourseSignal.Unknown, true);
        check("doorNeedsMoreThanHudChange", Visit(7, CourseSignal.Playing, false,
            new HudTransition(at.AddSeconds(6), HudTransitionKind.Restart)) == null);
        Visit(8, CourseSignal.Death); Visit(9, CourseSignal.Unknown, true);
        Visit(9.5, CourseSignal.Start); Visit(10, CourseSignal.Start);
        check("shortCardCountsOnce", Visit(10.5, CourseSignal.Unknown, true).HasValue &&
            Visit(11, CourseSignal.Playing, false, new HudTransition(at.AddSeconds(9), HudTransitionKind.Restart)) == null);
        Visit(12, CourseSignal.Death); Visit(13, CourseSignal.Unknown, true); filter.Interrupt();
        check("replayClearsPendingFade", Visit(14, CourseSignal.Playing, false,
            new HudTransition(at.AddSeconds(13), HudTransitionKind.Restart)) == null);
        Visit(15, CourseSignal.Restart); Visit(16, CourseSignal.Unknown, true);
        check("firstRealRestartAfterReplayCounts", Visit(17, CourseSignal.Playing, false,
            new HudTransition(at.AddSeconds(16), HudTransitionKind.Move)).HasValue);
    }
}
