using Smm2ChallengeTracker.App.Models;

namespace Smm2ChallengeTracker.App.Services;

// A fade alone also occurs at doors, pipes and console menus. Match each
// delayed HUD result to the exact fade that followed a game action.
internal sealed class AttemptFilter
{
    private readonly FadeCues _cues = new();
    private readonly RetryCard _card = new();
    private readonly FrozenTimer _timer = new();
    private DateTimeOffset? _timerFade;
    private bool _normalCourse;
    private DateTimeOffset? _retrySelection;
    private DateTimeOffset? _replayFade;
    private bool _black;
    private bool _pendingMap;

    public bool PlayAgain { get; private set; }
    public bool HeldCard => _card.Held || _pendingMap;
    public bool TimerStoppedAt(DateTimeOffset at) => _timer.StoppedAt(at);

    public DateTimeOffset? EnterPlayback(DateTimeOffset at)
    {
        // Endless has its own retry card, which may resume after playback.
        var interrupted = _normalCourse ? _cues.BeforePlayback(at) : null;
        Interrupt();
        return interrupted;
    }

    public void Interrupt()
    {
        _black = false;
        _pendingMap = false;
        PlayAgain = false;
        _card.Interrupt();
        _timer.Reset();
        ClearCues();
    }

    private void ClearCues()
    {
        _timerFade = null;
        _retrySelection = null;
        _replayFade = null;
        _cues.Reset();
    }

    public DateTimeOffset? Observe(FrameEvidence frame, DateTimeOffset at, bool dark,
        IReadOnlyList<HudTransition> transitions)
    {
        PlayAgain = false;
        if (frame.WhiteScreen)
        {
            Interrupt();
            return null;
        }

        var signal = frame.Detection.Signal;
        // A recording can show its first map just before the Switch controls
        // slide in. Keep the counted retry until a second map sample arrives.
        if (!dark && signal == CourseSignal.EndlessMap && _card.AwaitingPlay && !_pendingMap)
        {
            _pendingMap = true;
            return null;
        }
        _pendingMap = false;
        if (frame.Choice == ResultChoice.Retry) _retrySelection = at;
        if (frame.Choice == ResultChoice.Finish) _retrySelection = null;
        var restart = _card.Observe(frame, at, dark);
        if (dark && !_black) EnterFade(at);
        _black = dark;

        if (!dark)
        {
            if (signal == CourseSignal.Start)
            {
                ClearCues();
                if (!HeldCard || frame.Detection.Endless)
                {
                    _normalCourse = !frame.Detection.Endless;
                    _timer.Reset(watch: _normalCourse);
                }
                return restart;
            }
            if (signal is CourseSignal.MainMenu or CourseSignal.Clear or CourseSignal.Exit or
                CourseSignal.Suspend or CourseSignal.EndlessLobby or CourseSignal.EndlessMap)
            {
                // A real death can precede a suspension without a respawn.
                if (signal == CourseSignal.Suspend)
                    restart ??= _cues.BeforeSuspend(at);
                _normalCourse = false;
                _card.Reset();
                Interrupt();
                return restart;
            }
            _timer.Observe(frame, at);
            _cues.Observe(frame, at);
        }

        // Small desktop toolbar icons can look like HUD glyphs after a
        // scene switch. An entirely white clock has no digit outlines.
        if (transitions.Count > 0 && frame.Clock is { Length: > 0 } clock &&
            clock.All(pixel => pixel > 205))
        {
            ClearCues();
            return restart;
        }

        foreach (var transition in transitions)
        {
            if (transition.At == _replayFade)
            {
                // The results banner can resemble a HUD before the fade.
                // What matters here is that gameplay resumed after Retry.
                PlayAgain = !dark && transition.Kind is HudTransitionKind.CourseStart or
                    HudTransitionKind.Move or HudTransitionKind.Restart;
                if (PlayAgain)
                {
                    _normalCourse = true;
                    _timer.Reset(watch: true);
                }
                _replayFade = null;
                continue;
            }
            if (transition.At == _timerFade)
            {
                if (transition.Kind == HudTransitionKind.Restart)
                    restart ??= transition.At;
                _timerFade = null;
            }
            if (!_cues.Take(transition.At)) continue;
            if (transition.Kind is HudTransitionKind.Restart or HudTransitionKind.Move or HudTransitionKind.CourseStart)
                restart ??= transition.At;
        }
        return restart;
    }

    private void EnterFade(DateTimeOffset at)
    {
        _timerFade = _timer.StoppedAt(at) ? at : null;
        _timer.EndScene();
        // At 2 Hz one sample can show only the dimming results screen.
        if (_retrySelection is { } selected && (at - selected).TotalSeconds <= 1.1)
            _replayFade = at;
        _retrySelection = null;
        _cues.EnterFade(at);
    }
}
