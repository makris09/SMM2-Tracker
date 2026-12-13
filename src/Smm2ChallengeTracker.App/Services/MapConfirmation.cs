namespace Smm2ChallengeTracker.App.Services;

internal readonly record struct MapResult(DateTimeOffset Since, int? Value, bool Both = false, bool Conflict = false, bool Partial = false);

// One scene can confirm one absolute value. Timestamped votes allow capture
// intervals of 100–500 ms without trusting repeated reads of a single capture.
internal sealed class MapConfirmation
{
    private sealed class Votes
    {
        private readonly Queue<DateTimeOffset> _times = new();
        public int? Candidate { get; private set; }
        public int? Strong { get; private set; }
        public bool Solo { get; private set; }

        public bool Add(int? value, DateTimeOffset at)
        {
            if (!value.HasValue) return true;
            if (Candidate.HasValue && Candidate != value) return false;
            Candidate = value;
            while (_times.Count > 0 && (at - _times.Peek()).TotalSeconds > 2.4) _times.Dequeue();
            _times.Enqueue(at);
            var span = (at - _times.Peek()).TotalSeconds;
            if (_times.Count >= 2 && span >= .35)
            {
                Strong = value;
                if (_times.Count >= 4 && span >= .80) Solo = true;
            }
            return true;
        }
    }

    private Votes _center = new(), _corner = new();
    private DateTimeOffset? _first;
    private DateTimeOffset _last, _lastInput;
    private bool _reported, _route;
    private int _frames;

    public MapResult? Observe(MapDigits digits, DateTimeOffset at, bool route = false)
    {
        if ((at - _lastInput).TotalMilliseconds < 75) return null;
        _lastInput = at;
        MapResult? closed = null;
        if (_first.HasValue && (at - _last).TotalSeconds > 1.25)
        {
            closed = Decide(true);
            Reset();
        }
        if (!digits.Visible) return closed;
        _first ??= at;
        _last = at;
        _frames++;
        _route |= route || digits.Center.HasValue || digits.Corner.HasValue;
        if (_reported) return closed;
        if (!_center.Add(digits.Center, at) || !_corner.Add(digits.Corner, at))
        {
            _reported = true;
            return new(_first.Value, null, Conflict: true);
        }
        return closed ?? Decide(false);
    }

    private MapResult? Decide(bool ended)
    {
        if (_first is not { } first || _reported) return null;
        var duration = (_last - first).TotalSeconds;
        var both = _center.Strong.HasValue && _corner.Strong.HasValue;
        if (both)
        {
            _reported = true;
            return _center.Strong == _corner.Strong
                ? new(first, _center.Strong, Both: true)
                : new(first, null, Conflict: true);
        }

        // Give the animation time to put the second copy in the corner.
        if (!ended && duration < 2.4) return null;
        if (_center.Candidate.HasValue && _corner.Candidate.HasValue &&
            _center.Candidate != _corner.Candidate)
        {
            _reported = true;
            return new(first, null, Conflict: true);
        }
        if (_center.Solo || _corner.Solo)
        {
            _reported = true;
            return new(first, _center.Strong ?? _corner.Strong);
        }
        if (ended && _route && duration >= .75 && _frames >= 3)
        {
            // A cut or obstruction can hide the second counter. Such a read
            // may only corroborate an already known count or its successor.
            return new(first, _center.Strong ?? _corner.Strong, Partial: true);
        }
        return null;
    }

    public void Reset()
    {
        _first = null;
        _route = _reported = false;
        _frames = 0;
        _center = new();
        _corner = new();
    }
}
