using Smm2ChallengeTracker.App.Models;

namespace Smm2ChallengeTracker.App.Services;

internal readonly record struct CaptureResult(CourseDetection Detection, bool Dark, bool Playback,
    bool HeldCard, DateTimeOffset? Restart, MapResult? Map, string? EarlyCode = null,
    bool TimerStopped = false, bool MapVisible = false);

// Shared by OBS capture and offline replay. Only one frame at a time enters
// this stage. Slow title/life OCR never participates in classifying a fade.
internal sealed class CaptureSession : IDisposable
{
    private int _intervalMs;
    private readonly CourseVision _vision;
    private readonly SwitchPlayback _playback = new();
    private readonly MapConfirmation _maps = new();
    private readonly AttemptFilter _attempts = new();
    private HudDeathDetector _hud;
    private string? _earlyCode;

    public CaptureSession(CourseVision vision, int intervalMs)
    {
        _vision = vision;
        _intervalMs = intervalMs;
        _hud = new(intervalMs);
    }

    public CaptureResult Observe(GameFrame frame, DateTimeOffset at)
    {
        var wasPlayingBack = _playback.Active;
        if (_playback.Suppress(frame, at))
        {
            DateTimeOffset? interrupted = null;
            if (!wasPlayingBack)
            {
                // A pending fade into the album must not surface after resume.
                _hud.Dispose();
                _hud = new(_intervalMs);
                interrupted = _attempts.EnterPlayback(at);
                _maps.Reset();
                _earlyCode = null;
            }
            return new(new(CourseSignal.Unknown, 0, false), false, true, false, interrupted, null);
        }
        var transitions = _hud.ObserveTransitions(frame, at);
        var evidence = FrameEvidence.Read(_vision, frame);
        var restart = _attempts.Observe(evidence, at, _hud.IsDark, transitions);
        var map = _maps.Observe(evidence.Digits, at, evidence.Detection.Signal == CourseSignal.EndlessMap);
        var detection = _attempts.PlayAgain ? new CourseDetection(CourseSignal.PlayAgain, 1, false) : evidence.Detection;
        // A notification can cover the code between two OCR retries. Keep
        // a checksum-verified sample only for this uninterrupted title.
        if (detection.Signal != CourseSignal.Start || _hud.IsDark)
            _earlyCode = null;
        else
            _earlyCode ??= evidence.VerifiedCode;
        return new(detection, _hud.IsDark, false, _attempts.HeldCard, restart, map,
            _earlyCode, _attempts.TimerStoppedAt(at), evidence.Digits.Visible);
    }

    public void SetInterval(int intervalMs)
    {
        if (_intervalMs == intervalMs) return;
        _intervalMs = intervalMs;
        _hud.SetInterval(intervalMs);
    }

    public void Dispose() => _hud.Dispose();
}
