using Smm2ChallengeTracker.App.Models;

namespace Smm2ChallengeTracker.App.Services;

// Associate an action with the start of its fade. The DLL may report it
// several samples later, including on the first frame of the next fade.
internal sealed class FadeCues
{
    private readonly HashSet<DateTimeOffset> _armed = new();
    private DateTimeOffset? _pause;
    private DateTimeOffset? _pauseFade;
    private DateTimeOffset? _firstX;
    private DateTimeOffset? _lastX;
    private DateTimeOffset? _deathFade;

    public void Reset()
    {
        _armed.Clear();
        _pause = _pauseFade = null;
        _firstX = _lastX = _deathFade = null;
    }

    public void Observe(FrameEvidence frame, DateTimeOffset at)
    {
        switch (frame.Detection.Signal)
        {
            case CourseSignal.Death:
                if (!_lastX.HasValue || (at - _lastX.Value).TotalSeconds > .8)
                    _firstX = at;
                _lastX = at;
                break;
            case CourseSignal.PauseMenu:
            case CourseSignal.Restart:
                // A cut back to the same paused game isn't a retry.
                if (_pauseFade is { } fade) _armed.Remove(fade);
                _pauseFade = null;
                _pause = at;
                break;
            case CourseSignal.Playing when !frame.Fading:
                // A partial wipe may briefly expose the bottom of a menu.
                if (frame.Clock is { Length: > 0 } clock && clock.All(pixel => pixel < 24)) break;
                _pauseFade = null;
                _pause = null;
                break;
        }
    }

    public void EnterFade(DateTimeOffset at)
    {
        _pauseFade = _deathFade = null;
        if (_lastX is { } death && (at - death).TotalSeconds <= 3.6)
        {
            _armed.Add(at);
            // At 500 ms the final X can disappear one sample before black.
            if (_firstX is { } first && (death - first).TotalSeconds >= 1.2 &&
                (at - death).TotalSeconds <= 1.1)
                _deathFade = at;
        }
        else if (_pause is { } pause && (at - pause).TotalSeconds <= 1.05)
        {
            _armed.Add(at);
            _pauseFade = at;
        }
        _firstX = _lastX = _pause = null;
    }

    public bool Take(DateTimeOffset fade) => _armed.Remove(fade);

    public DateTimeOffset? BeforeSuspend(DateTimeOffset at) =>
        _lastX is { } death && (at - death).TotalSeconds <= 10 ? death : null;

    // An immediate Switch recording can cover the entire respawn. Only a
    // sustained live X followed by a long, unresolved fade qualifies here.
    public DateTimeOffset? BeforePlayback(DateTimeOffset at) =>
        _deathFade is { } fade && _armed.Contains(fade) &&
        (at - fade).TotalSeconds is >= 1.5 and <= 3.5 ? fade : null;
}
