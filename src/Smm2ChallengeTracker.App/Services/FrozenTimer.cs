using Smm2ChallengeTracker.App.Models;

namespace Smm2ChallengeTracker.App.Services;

// Some offline courses show no red X when Mario falls off screen. The clock
// ticks normally, then stops for several seconds before the screen fades.
// This is only a cue. A separate native HUD restart must confirm the fade.
internal sealed class FrozenTimer
{
    private byte[]? _digits;
    private DateTimeOffset _since;
    private DateTimeOffset _lastSeen;
    private bool _ticked;
    private bool _watching;

    public void Reset(bool watch = false)
    {
        _watching = watch;
        EndScene();
    }

    public void EndScene()
    {
        _digits = null;
        _ticked = false;
    }

    public bool StoppedAt(DateTimeOffset at) =>
        _ticked && (_lastSeen - _since).TotalSeconds is >= 2 and <= 6 &&
        (at - _lastSeen).TotalSeconds <= .9;

    public void Observe(FrameEvidence frame, DateTimeOffset at)
    {
        if (!_watching) return;
        if (frame.Detection.Signal != CourseSignal.Playing)
        {
            EndScene();
            return;
        }
        if (frame.Clock is not { } digits || !HasContrast(digits)) return;

        if (_digits == null || (at - _lastSeen).TotalSeconds > .9)
        {
            _ticked = false;
            _digits = digits;
            _since = at;
        }
        else if (CourseVision.Correlation(_digits, digits) < .98)
        {
            _ticked = true;
            _digits = digits;
            _since = at;
        }
        _lastSeen = at;
    }

    private static bool HasContrast(byte[] digits)
    {
        int white = 0, dark = 0;
        foreach (var pixel in digits)
        {
            if (pixel > 205) white++;
            if (pixel < 95) dark++;
        }
        return white >= digits.Length / 8 && dark >= digits.Length / 8;
    }
}
