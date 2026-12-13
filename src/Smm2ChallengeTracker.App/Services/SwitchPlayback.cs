namespace Smm2ChallengeTracker.App.Services;

// Quick replay can open directly from a game, without ever showing HOME.
// The Switch transport controls remain visible when paused or scrubbing.
internal sealed class SwitchPlayback
{
    private static readonly (int X, int Y)[] Ring = Circle(13);
    private static readonly (int X, int Y)[] Label = Circle(5);
    private static readonly int[] Buttons = [1407, 1567, 1725];
    private DateTimeOffset _lastControls;
    private bool _exitBlack;
    public bool Active { get; private set; }

    public bool Suppress(GameFrame frame, DateTimeOffset at) =>
        Observe(HasControls(frame), Active && IsBlack(frame), at);

    internal bool Observe(bool controls, bool black, DateTimeOffset at)
    {
        if (controls)
        {
            _lastControls = at;
            _exitBlack = false;
            return Active = true;
        }
        if (!Active) return false;

        // Keep the closing fade out of the next detector. A slow capture can
        // miss the entire ~0.45s black interval. Require a sustained absence
        // of controls in that case instead of dropping a single bad sample.
        if (black)
        {
            _exitBlack = true;
            return true;
        }
        if (!_exitBlack && (at - _lastControls).TotalSeconds < 1.25) return true;
        Active = false;
        return false;
    }

    private static (int, int)[] Circle(int radius) => Enumerable.Range(0, 24).Select(i =>
        ((int)Math.Round(radius * Math.Cos(i * Math.PI / 12)), (int)Math.Round(radius * Math.Sin(i * Math.PI / 12)))).ToArray();

    private static int Offset(GameFrame frame, int x, int y) =>
        ((y * frame.Height / 1080) * frame.Width + x * frame.Width / 1920) * 4;

    private static bool White(GameFrame frame, int x, int y, int threshold = 182)
    {
        var i = Offset(frame, x, y);
        var p = frame.Pixels;
        return p[i] > threshold && p[i + 1] > threshold && p[i + 2] > threshold;
    }

    // The bottom bar slides up as the album opens. It can briefly show a
    // recorded map before the controls have reached their final position.
    internal static bool HasControls(GameFrame frame) =>
        HasControlsAt(frame, 0) || HasControlsAt(frame, 9);

    private static bool HasControlsAt(GameFrame frame, int offsetY)
    {
        // The same controller and player LEDs appear on HOME, in the album,
        // on photos and in video. Photos and paused end frames have no seek bar.
        var p = frame.Pixels;
        bool led = false;
        for (int x = 108; x <= 156; x += 16)
        {
            int i = Offset(frame, x, 987 + offsetY);
            if (p[i + 1] > 180 && p[i + 1] - p[i] > 100 && p[i + 1] - p[i + 2] > 55) led = true;
        }
        if (!led) return false;
        int controller = 0;
        for (int y = 1010; y < 1043; y += 2)
        for (int x = 103; x < 160; x += 2)
            if (White(frame, x, y + offsetY, 168)) controller++;
        if (controller is < 265 or > 400) return false;

        // X, B and A have bright outer rings with dark lettering.
        int rings = 0, centers = 0;
        foreach (var cx in Buttons)
        {
            foreach (var (dx, dy) in Ring)
                if (White(frame, cx + dx, 1018 + offsetY + dy, 168)) rings++;
            foreach (var (dx, dy) in Label)
                if (White(frame, cx + dx, 1018 + offsetY + dy, 168)) centers++;
        }
        if (rings >= 62 && centers <= 48) return true;

        if (offsetY != 0) return false;

        // Dark console menu footer. The controller alone is insufficient.
        int neutral = 0;
        for (int x = 220; x < 1220; x += 50)
        {
            var i = Offset(frame, x, 1041);
            if (p[i] is >= 12 and <= 50 && Math.Abs(p[i] - p[i + 1]) < 10 && Math.Abs(p[i] - p[i + 2]) < 10)
                neutral++;
        }
        return neutral >= 18;
    }

    private static bool IsBlack(GameFrame frame)
    {
        var p = frame.Pixels;
        var bright = 0;
        for (int y = 120; y < 960; y += 36)
        for (int x = 240; x < 1520; x += 32)
        {
            int i = Offset(frame, x, y);
            if ((p[i] > 30 || p[i + 1] > 30 || p[i + 2] > 30) && ++bright > 4) return false;
        }
        return true;
    }
}
