using Smm2ChallengeTracker.App.Models;

namespace Smm2ChallengeTracker.App.Services;

internal enum ResultChoice { None, Retry, Finish }

// The game runs one frame sequence. Keep geometry and timestamps independent
// of OCR completion, including when OCR takes longer than a capture interval.
internal readonly record struct FrameEvidence(CourseDetection Detection, MapDigits Digits, byte[]? CardCode,
    ResultChoice Choice = ResultChoice.None, bool WhiteScreen = false,
    bool Skipping = false, int? CardLives = null, bool Fading = false, byte[]? Clock = null,
    byte[]? CardTitle = null, string? VerifiedCode = null)
{
    public static FrameEvidence Read(CourseVision vision, GameFrame frame)
    {
        var detection = vision.Detect(frame);
        var digits = EndlessMapReader.Read(frame);
        var signature = detection.Signal == CourseSignal.Start
            ? frame.Gray(.060, .234, .27, .062, 172, 22) : null;
        var code = signature == null ? "" : HudDeathDetector.ReadCode(frame);
        return new(detection, digits, signature,
            detection.Signal == CourseSignal.Playing ? ReadResultChoice(frame) : ResultChoice.None,
            IsWhiteScreen(frame),
            HasSkipBadge(frame),
            signature == null ? null : CourseVision.ReadLives(frame),
            signature != null
                ? !Matches(frame, 640, 265, 920, 310, (b, g, r) => g >= 140)
                : detection.Signal == CourseSignal.Playing &&
                  Matches(frame, 180, 120, 1540, 1000, (b, g, r) => b < 60 && g < 60 && r < 60, 94),
            detection.Signal == CourseSignal.Playing
                ? frame.Gray(.90, .0463, .0625, .04074, 36, 12) : null,
            signature == null ? null : frame.Gray(.28, .096, .44, .117, 196, 24),
            code.Length != 0 ? code : null);
    }

    // The first "3" in the skip countdown has a gold border, a green
    // interior and white lettering. It is visible even over the death X.
    private static bool HasSkipBadge(GameFrame frame)
    {
        var p = frame.Pixels;
        int Offset(int x, int y) => (y * frame.Height / 1080 * frame.Width + x * frame.Width / 1920) * 4;
        bool Green(int i) => p[i] < 55 && p[i + 1] > 125 && p[i + 2] < 115;
        bool Gold(int i) => p[i] < 80 && p[i + 1] > 155 && p[i + 2] > 195;
        int center = Offset(768, 492);
        return Green(Offset(741, 492)) && Green(Offset(768, 528)) &&
            Gold(Offset(768, 444)) && Gold(Offset(768, 539)) &&
            p[center] > 182 && p[center + 1] > 182 && p[center + 2] > 182;
    }

    // A normal course can start again directly from the results, without
    // another title card. The two button colors reverse on "Finish".
    private static ResultChoice ReadResultChoice(GameFrame frame)
    {
        // At 2 Hz the selected button can appear only during fade-out.
        // Require both header bands and the neutral button opposite the red one.
        if (!Matches(frame, 130, 236, 1450, 360, (b, g, r) => r >= 60 && g >= 44 && r > g && g > b * 3) ||
            !Matches(frame, 200, 42, 1490, 141, (b, g, r) => b >= 24 && b > g * 1.5 && b > r * 1.7))
            return ResultChoice.None;

        static bool Selected(byte b, byte g, byte r) => r >= 16 && r > g * 1.7 && r > b * 1.7;
        static bool Light(byte b, byte g, byte r)
        {
            int low = Math.Min(b, Math.Min(g, r));
            return low >= 60 && Math.Max(b, Math.Max(g, r)) - low < 40;
        }

        if (Matches(frame, 645, 758, 1120, 835, Selected) && Matches(frame, 1280, 758, 1810, 835, Light))
            return ResultChoice.Retry;
        if (Matches(frame, 645, 758, 1120, 835, Light) && Matches(frame, 1280, 758, 1810, 835, Selected))
            return ResultChoice.Finish;
        return ResultChoice.None;
    }

    // An abrupt switch to a desktop window can resemble a changed HUD.
    private static bool IsWhiteScreen(GameFrame frame) =>
        Matches(frame, 180, 120, 1540, 1000, (b, g, r) => Math.Min(b, Math.Min(g, r)) >= 235, 94);

    private static bool Matches(GameFrame frame, int x, int y, int right, int bottom,
        Func<byte, byte, byte, bool> predicate, int percent = 75)
    {
        var pixels = frame.Pixels;
        var misses = 100 - percent;
        for (int row = 0; row < 5; row++)
        for (int col = 0; col < 20; col++)
        {
            int px = (x + (2 * col + 1) * (right - x) / 40) * frame.Width / 1920;
            int py = (y + (2 * row + 1) * (bottom - y) / 10) * frame.Height / 1080;
            int i = (py * frame.Width + px) * 4;
            if (!predicate(pixels[i], pixels[i + 1], pixels[i + 2]) && --misses < 0) return false;
        }
        return true;
    }
}
