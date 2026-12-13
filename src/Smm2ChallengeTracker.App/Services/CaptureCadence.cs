using Smm2ChallengeTracker.App.Models;

namespace Smm2ChallengeTracker.App.Services;

// Some captures only stay black for ~0.2s. When requested, sample more
// often around a visible cue without continuously polling OBS at 10 Hz.
internal sealed class CaptureCadence(int intervalMs, bool enabled)
{
    private DateTimeOffset _until;
    private bool _titleVisible;
    private bool _wasDark;
    private bool _mapVisible;

    public int Next(CaptureResult result, DateTimeOffset at)
    {
        if (!enabled || intervalMs <= 100) return intervalMs;
        var signal = result.Detection.Signal;
        if (result.Playback)
        {
            _until = default;
            _titleVisible = false;
            _wasDark = false;
            _mapVisible = false;
            return intervalMs;
        }

        // The detector sizes its lookahead in samples. Shrinking a 15-frame
        // window to three mid-fade can discard the first readable HUD.
        if (_wasDark && !result.Dark && at <= _until)
        {
            var end = at.AddSeconds(1.5);
            if (_until < end) _until = end;
        }
        _wasDark = result.Dark;

        // A dimming title precedes the brief fade that establishes the HUD.
        bool titleFading = _titleVisible && result.HeldCard && signal == CourseSignal.Start;
        _titleVisible = signal == CourseSignal.Start && !result.HeldCard;
        // A scene switch can hide the map before its corner counter settles.
        // Only accelerate on entry. An idle map must not keep polling at 10 Hz.
        bool mapAppeared = result.MapVisible && !_mapVisible;
        _mapVisible = result.MapVisible;
        if (titleFading || mapAppeared || result.TimerStopped || signal is CourseSignal.Death or
            CourseSignal.PauseMenu or CourseSignal.Restart or CourseSignal.Clear)
            _until = at.AddSeconds(2);
        return at < _until ? 100 : intervalMs;
    }
}
