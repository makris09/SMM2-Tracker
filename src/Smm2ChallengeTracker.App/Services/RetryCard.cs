using Smm2ChallengeTracker.App.Models;

namespace Smm2ChallengeTracker.App.Services;

// Endless shows a short repeat of the same title after death. Normal entries
// last several seconds. A replay can interrupt and then resume either one.
internal sealed class RetryCard
{
    private const double MaxRetrySeconds = 2.6;
    private const double CompareSeconds = .35;
    private FrameEvidence? _previous;
    private int? _previousLives;
    private DateTimeOffset? _playingSince;
    private DateTimeOffset? _skip;
    private bool _hasPlayed;
    private bool _retryCounted;

    private DateTimeOffset? _start;
    private DateTimeOffset _last;
    private FrameEvidence? _best;
    private int? _lives;
    private bool _mayRepeat;
    private bool _same;

    public bool Held { get; private set; }
    public bool AwaitingPlay => _retryCounted && !_hasPlayed;

    public void Interrupt()
    {
        // A replay can also interrupt the card before its closing fade.
        if (_start != null && _mayRepeat && _same && !_retryCounted)
            _hasPlayed = true;
        Held = false;
        _start = null;
        _skip = null;
        _playingSince = null;
    }

    public void Reset()
    {
        _hasPlayed = false;
        _retryCounted = false;
        _previous = null;
        _previousLives = null;
    }

    public DateTimeOffset? Observe(FrameEvidence frame, DateTimeOffset at, bool dark)
    {
        Held = false;
        var signal = frame.Detection.Signal;
        if (frame.Skipping) _skip = at;
        if (!dark && signal == CourseSignal.Start && frame.CardCode != null)
            return Read(frame, at);

        if (_start is { } start)
        {
            double gap = (at - _last).TotalSeconds;
            // The last dim frame of a card often resembles gameplay. It
            // must not arm another attempt when the Switch album opens.
            if (!dark && gap <= .55 && signal is CourseSignal.Playing or CourseSignal.Unknown)
            {
                Held = _same;
                return null;
            }
            _start = null;
            _skip = null;
            if (dark && _same && gap <= 1.1 && (at - start).TotalSeconds <= MaxRetrySeconds)
            {
                // Returning from the album can show the tail of the very
                // same card. Neither start a normal run nor deduct twice.
                if (_retryCounted) return null;
                _retryCounted = true;
                _previousLives = _lives ?? (_previousLives > 0 ? _previousLives - 1 : null);
                // Charge the previous attempt. At exactly "start" the new one owns the event.
                return start.AddTicks(-1);
            }

            _retryCounted = false;
            _previous = _best;
            _previousLives = _lives;
        }

        if (!dark && signal == CourseSignal.Playing)
        {
            _playingSince ??= at;
            if ((at - _playingSince.Value).TotalSeconds >= .3) _hasPlayed = true;
        }
        else _playingSince = null;
        if (!dark && signal == CourseSignal.Death) _hasPlayed = true;
        return null;
    }

    // When a notification covers part of the code, require both a
    // partial match and an almost identical title.
    private static bool SameImage(FrameEvidence previous, FrameEvidence frame)
    {
        double code = CourseVision.Correlation(previous.CardCode!, frame.CardCode!);
        if (code >= .75) return true;
        return code >= .4 && previous.CardTitle != null && frame.CardTitle != null &&
            CourseVision.Correlation(previous.CardTitle, frame.CardTitle) >= .95;
    }

    private static bool BetterReference(FrameEvidence current, FrameEvidence candidate)
    {
        if ((current.VerifiedCode == null) != (candidate.VerifiedCode == null))
            return candidate.VerifiedCode != null;
        return candidate.Detection.Score > current.Detection.Score;
    }

    private DateTimeOffset? Read(FrameEvidence frame, DateTimeOffset at)
    {
        if (!_start.HasValue)
        {
            _start = at;
            if (_hasPlayed) _retryCounted = false;
            _mayRepeat = (_hasPlayed || _retryCounted) && _previous.HasValue;
            _same = false;
            _best = null;
            _lives = null;
            _hasPlayed = false;
            _playingSince = null;
        }
        _last = at;
        if (_best is not { } best || BetterReference(best, frame))
            _best = frame;
        if (_mayRepeat && _previous is { } previous)
        {
            // A verified code takes precedence over any earlier visual match.
            if (previous.VerifiedCode != null && _best.Value.VerifiedCode != null)
                _same = previous.VerifiedCode == _best.Value.VerifiedCode;
            else if (!_same)
                _same = SameImage(previous, frame);
        }
        _lives ??= frame.CardLives;
        double age = (at - _start.Value).TotalSeconds;
        Held = frame.Fading || (_mayRepeat && age < (_same ? MaxRetrySeconds : CompareSeconds));

        // The skip countdown can hide the X. Compare the confirmed lives
        // before switching courses, so the old course gets the death.
        if (!_mayRepeat || _same || _previousLives == null || _skip is not { } skip ||
            (at - skip).TotalSeconds > 15) return null;
        if (!_lives.HasValue && age < 1.6)
        {
            Held = true;
            return null;
        }
        _skip = null;
        return _lives == _previousLives - 1 ? skip : null;
    }
}
