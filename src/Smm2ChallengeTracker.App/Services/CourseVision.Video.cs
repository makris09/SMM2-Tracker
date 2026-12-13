using System.Text.RegularExpressions;
using Smm2ChallengeTracker.App.Models;

namespace Smm2ChallengeTracker.App.Services;

public sealed partial class CourseVision
{
    // References are extracted from the user's fixed 1920x1080 capture, not OCR text.
    private readonly byte[] _videoClear = Reference("video-course-clear.png").Gray(.245, .43, .52, .15);
    private readonly byte[] _mainHeading = Reference("video-main-menu.png").Gray(.39, .415, .21, .07);
    private readonly byte[] _mainCourseButton = Reference("video-main-menu.png").Gray(.275, .27, .10, .05);
    private readonly byte[] _endlessHeading = Reference("video-endless-lobby.png").Gray(.08, .025, .35, .075);
    private readonly byte[] _videoRing = Reference("video-endless-map.png").Gray(.166, .062, .039, .071, 32, 32);
    private readonly byte[] _videoMapCross = Reference("video-endless-map.png").Gray(.074, .079, .022, .040, 24, 24);
    private readonly byte[] _suspendMessage = Reference("video-endless-suspend.png").Gray(.398, .485, .21, .065);
    private readonly byte[] _pauseHeader = Reference("video-pause-menu.png").Gray(.70, .035, .24, .08);
    private readonly byte[] _videoRestart = Reference("video-pause-menu.png").Gray(.657, .590, .315, .092).Select(x => (byte)(255 - x)).ToArray();
    private readonly byte[] _pauseLeft = Reference("video-pause-menu.png").Gray(.707, .034, .103, .074, 96, 36);
    private readonly byte[] _deathShape = NormalizeGlyph(RedMask(Reference("video-death.png")), 960, new Glyph(261, 265, 278, 283, 0));
    private readonly byte[] _deathShapeAlternate = NormalizeGlyph(RedMask(Reference("video-endless-death.png")), 960, new Glyph(505, 421, 522, 438, 0));

    private static double ColorRatio(GameFrame frame, double x, double y, double w, double h, Func<byte, byte, byte, bool> predicate)
    {
        var hits = 0;
        for (var row = 0; row < 24; row++) for (var col = 0; col < 60; col++)
        {
            var sx = Math.Clamp((int)((x + (col + .5) / 60 * w) * frame.Width), 0, frame.Width - 1);
            var sy = Math.Clamp((int)((y + (row + .5) / 24 * h) * frame.Height), 0, frame.Height - 1);
            var i = (sy * frame.Width + sx) * 4;
            if (predicate(frame.Pixels[i + 2], frame.Pixels[i + 1], frame.Pixels[i])) hits++;
        }
        return hits / 1440.0;
    }
    private bool IsEndlessLobby(GameFrame frame) => Correlation(_endlessHeading, frame.Gray(.08, .025, .35, .075)) >= .88;
    private CourseDetection? DetectVideoScene(GameFrame frame)
    {
        var suspended = Correlation(_suspendMessage, frame.Gray(.398, .485, .21, .065));
        if (suspended >= .88 && ColorRatio(frame, .17, .32, .65, .12, (r,g,b) => r > 100 && Math.Abs(r-g) < 30 && Math.Abs(g-b) < 30) > .90)
            return new(CourseSignal.Suspend, suspended, true);
        var main = Correlation(_mainHeading, frame.Gray(.39, .415, .21, .07));
        if (main >= .88 && Correlation(_mainCourseButton, frame.Gray(.275, .27, .10, .05)) >= .82)
            return new(CourseSignal.MainMenu, main, false);
        if (IsEndlessLobby(frame)) return new(CourseSignal.EndlessLobby, .90, true);
        var ring = Correlation(_videoRing, frame.Gray(.166, .062, .039, .071, 32, 32));
        if (ring >= .86 && Correlation(_videoMapCross, frame.Gray(.074, .079, .022, .040, 24, 24)) >= .80)
            return new(CourseSignal.EndlessMap, ring, true);
        var clear = Correlation(_videoClear, frame.Gray(.245, .43, .52, .15));
        if (clear >= .88) return new(CourseSignal.Clear, clear, false);
        // Detect the card structure rather than matching another course's title.
        var yellow = ColorRatio(frame, .055, .085, .89, .21, (r,g,b) => r > 80 && g > 60 && b < g * .45 && r > g * .9);
        var dark = ColorRatio(frame, .06, .36, .32, .57, (r,g,b) => r < 30 && g < 30 && b < 30);
        if (yellow >= .83 && dark >= .90)
        {
            // The objective text can extend into the dark field. A second
            // cue is required when part of the background is covered.
            bool lives = HasLifeIndicator(frame);
            if (dark >= .95 || lives) return new(CourseSignal.Start, yellow, lives);
        }
        var death = DeathScore(frame);
        return death >= .82 ? new(CourseSignal.Death, death, false) : null;
    }
    private static byte[] RedMask(GameFrame frame)
    {
        var mask = new byte[960 * 540];
        for (var y = 0; y < 540; y++) for (var x = 0; x < 960; x++)
        {
            var sx = Math.Min(frame.Width - 1, (int)((x + .5) * frame.Width / 960));
            var sy = Math.Min(frame.Height - 1, (int)((y + .5) * frame.Height / 540));
            var i = (sy * frame.Width + sx) * 4;
            if (frame.Pixels[i + 2] > 150 && frame.Pixels[i + 1] < 90 && frame.Pixels[i] < 90) mask[y * 960 + x] = 255;
        }
        return mask;
    }
    private double DeathScore(GameFrame frame)
    {
        var red = RedMask(frame);
        foreach (var glyph in WhiteComponents(red, 960, 540))
        {
            // Current death X is 36x37 pixels at 1080p. Past deaths are about 22px.
            // Do not scale small crosses up to the template.
            if (glyph.Width is < 17 or > 20 || glyph.Height is < 17 or > 21) continue;
            var candidate = NormalizeGlyph(red, 960, glyph);
            var score = Math.Max(Correlation(_deathShape, candidate), Correlation(_deathShapeAlternate, candidate));
            if (score < .82)
            {
                // An uncompressed X has thinner strokes than the JPEG
                // references. Check the diagonals and their white gaps.
                score = StrokeScore(frame, glyph);
                if (score < .95) continue;
            }
            var whites = 0;
            for (var n = 0; n < 16; n++)
            {
                var angle = n * Math.PI / 8;
                var x = (glyph.Left + glyph.Right) / 2.0 + Math.Cos(angle) * 17;
                var y = (glyph.Top + glyph.Bottom) / 2.0 + Math.Sin(angle) * 17;
                var sx = Math.Clamp((int)(x / 960 * frame.Width), 0, frame.Width - 1);
                var sy = Math.Clamp((int)(y / 540 * frame.Height), 0, frame.Height - 1);
                var i = (sy * frame.Width + sx) * 4;
                var r = frame.Pixels[i + 2]; var g = frame.Pixels[i + 1]; var b = frame.Pixels[i];
                if (r > 175 && g > 175 && b > 175 && Math.Abs(r-g) < 40 && Math.Abs(g-b) < 40) whites++;
            }
            // Allow a small occlusion on the rim only when the full-sized
            // cross still matches. Historic (smaller) crosses cannot qualify.
            if (whites >= 13) return score;
        }
        return 0;
    }
    private static double StrokeScore(GameFrame frame, Glyph glyph)
    {
        int cx = glyph.Left + glyph.Right + 1, cy = glyph.Top + glyph.Bottom + 1;
        if (cx < 16 || cy < 16 || cx >= 1904 || cy >= 1064) return 0;
        int Offset(int x, int y) => ((y * frame.Height / 1080) * frame.Width + x * frame.Width / 1920) * 4;
        var p = frame.Pixels;
        int hits = 0;
        for (int dx = -1; dx <= 1; dx += 2)
        for (int dy = -1; dy <= 1; dy += 2)
        foreach (int distance in (ReadOnlySpan<int>)[5, 9, 12])
        {
            int i = Offset(cx + dx * distance, cy + dy * distance);
            if (p[i + 2] > 150 && p[i + 1] < 95 && p[i] < 95) hits++;
        }
        if (hits < 11) return 0;
        bool White(int i) => p[i] > 175 && p[i + 1] > 175 && p[i + 2] > 175;
        foreach (int distance in (ReadOnlySpan<int>)[-15, -10, 10, 15])
        {
            if (White(Offset(cx + distance, cy))) hits++;
            if (White(Offset(cx, cy + distance))) hits++;
        }
        return hits / 20.0;
    }
    public Task<int?> ReadEndlessLivesAsync(GameFrame frame, CourseConnectionSettings settings, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Task.FromResult(EndlessMapReader.ReadMapLives(frame, IsEndlessLobby(frame)));
    }

    private static GameFrame TitleTextFrame(GameFrame frame)
    {
        // The avatar may protrude above the divider at the far right. Mask that
        // decoration while keeping the title region across the entire yellow card.
        var pixels = (byte[])frame.Pixels.Clone();
        var background = ((int)(frame.Height * .09) * frame.Width + (int)(frame.Width * .06)) * 4;
        for (var y = (int)(frame.Height * .19); y < (int)(frame.Height * .225); y++)
        for (var x = (int)(frame.Width * .89); x < (int)(frame.Width * .947); x++)
        {
            var target = (y * frame.Width + x) * 4;
            for (var channel = 0; channel < 3; channel++) pixels[target + channel] = frame.Pixels[background + channel];
        }
        return new(frame.Width, frame.Height, pixels);
    }
}
