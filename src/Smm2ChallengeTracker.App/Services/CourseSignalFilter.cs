using Smm2ChallengeTracker.App.Models;

namespace Smm2ChallengeTracker.App.Services;

// Survives tracking stop/resume so a held event cannot count twice.
internal sealed class CourseSignalFilter
{
    private bool _deathLatched, _restartLatched;
    private int _playingFrames;
    private bool _black;
    private DateTimeOffset _lastDeath;
    public CourseSignal Filter(CourseSignal signal, bool blackFrame, DateTimeOffset? timestamp = null)
    {
        var enteredBlack = blackFrame && !_black;
        _black = blackFrame;
        if (blackFrame)
        {
            _playingFrames = 0;
            return enteredBlack ? CourseSignal.Fade : CourseSignal.Unknown;
        }
        var at = timestamp ?? DateTimeOffset.UtcNow;
        // Re-arm only after five seconds AND an observed frame without the X.
        // A black transition or a briefly missed X must not count the same death twice.
        if (signal != CourseSignal.Death && (at - _lastDeath).TotalSeconds >= 5)
            _deathLatched = false;
        if (signal == CourseSignal.Playing)
        {
            _playingFrames++;
            if (_playingFrames >= 2) _restartLatched = false;
            return _playingFrames >= 2 ? signal : CourseSignal.Unknown;
        }
        _playingFrames = 0;
        if (signal is CourseSignal.Start or CourseSignal.MainMenu or CourseSignal.Clear or CourseSignal.Suspend or CourseSignal.Exit)
            _restartLatched = false;
        if (signal == CourseSignal.Death)
        { if (_deathLatched) return CourseSignal.Unknown; _deathLatched = true; _lastDeath = at; }
        if (signal == CourseSignal.Restart)
        { if (_restartLatched) return CourseSignal.Unknown; _restartLatched = true; }
        return signal;
    }
}
