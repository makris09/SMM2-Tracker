using System.IO;
using System.Text.Json;
using System.Threading.Channels;
using Smm2ChallengeTracker.App.Models;

namespace Smm2ChallengeTracker.App.Services;

public sealed class CourseTrackingService
{
    private readonly object _sync = new();
    private CourseTracker _tracker;
    private CourseSignalFilter _signalFilter = new();
    private readonly CourseVision _vision = new();
    private readonly Func<GameFrame, CourseConnectionSettings, CancellationToken, Task<int?>> _scoreReader;
    private readonly string _path;
    private CancellationTokenSource? _stop;
    private Task? _run;
    private DateTimeOffset? _lastFrameAt;
    private double _processingMs, _confidence;
    private string _error = "", _source = "", _detected = "대기";
    private int _pending;
    private int _pendingScore;
    private int _pendingClock;
    private bool _tracking;
    private int _intervalMs = 500;
    private string _clearOcrError = "";
    private sealed record Observation(CourseSignal Signal, DateTimeOffset At, GameFrame? Frame = null)
    {
        public GameFrame? LatestFrame { get; set; } = Frame;
        public DateTimeOffset? RetryAfter { get; set; }
        public bool EndlessSeen { get; set; }
        public bool Applied { get; set; }
        public string? RunId { get; set; }
    }
    public CourseTrackingService(string path) : this(path, null) { }
    internal CourseTrackingService(string path, Func<GameFrame, CourseConnectionSettings, CancellationToken, Task<int?>>? scoreReader)
    {
        _scoreReader = scoreReader ?? _vision.ReadEndlessClearsAsync;
        _path = path;
        CourseTrackingData? data = null;
        if (File.Exists(path))
        {
            try { data = JsonSerializer.Deserialize<CourseTrackingData>(File.ReadAllText(path)); }
            catch (JsonException) when (File.Exists(path + ".bak"))
            { data = JsonSerializer.Deserialize<CourseTrackingData>(File.ReadAllText(path + ".bak")); }
        }
        _tracker = new CourseTracker(data);
    }
    public int LifePointCount { get { lock (_sync) return _tracker.Data.LifePoints.Count; } }
    public List<LifePoint> ReadLifePoints()
    {
        lock (_sync) return _tracker.Data.LifePoints.ToList();
    }
    public void SaveNote(string id, string note)
    {
        lock (_sync)
        {
            var run = _tracker.Data.Runs.Single(r => r.Id == id);
            var old = run.Note;
            run.Note = note;
            try { SaveLocked(); } catch { run.Note = old; throw; }
        }
    }
    public List<CourseRun> ReadPlayHistory()
    {
        lock (_sync) return _tracker.Data.Runs.Select(r => CopyRun(r, DateTimeOffset.UtcNow)).ToList();
    }
    private CourseRun CopyRun(CourseRun run, DateTimeOffset now, bool includeNote = true)
    {
        var copy = run.Copy();
        if (run.Id == _tracker.Data.CurrentId) copy.ElapsedSeconds = _tracker.Elapsed(now);
        if (!includeNote) copy.Note = "";
        return copy;
    }
    public object Snapshot()
    {
        lock (_sync)
        {
            var now = DateTimeOffset.UtcNow; var copy = _tracker.Data;
            return new { ServerTime = now, Tracking = _tracking, IsRunning = _tracker.Running,
                IsCourseActive = _tracker.IsCourseActive, OverlayDirections = new Dictionary<string, string>(copy.OverlayDirections),
                OverlayFontPoints = new Dictionary<string, double>(copy.OverlayFontPoints),
                OverlayLayout = copy.OverlayLayout.Select(x => x.Copy()).ToList(),
                OverlayWidth = copy.OverlayWidth, OverlayHeight = copy.OverlayHeight,
                Activity = _pending > 0 ? "맵 정보 읽는 중" : _tracker.Activity,
                Pending = _pending > 0, Course = _tracker.Current is { } current ? CopyRun(current, now, false) : null,
                RecentRuns = copy.Runs.TakeLast(12).Reverse().Select(r => CopyRun(r, now, false)).ToList(),
                TotalClears = copy.Runs.Count(x => x.ClearedAt.HasValue),
                TotalDeaths = copy.Runs.Sum(x => x.Deaths),
                IsEndless = copy.IsEndless, EndlessClears = copy.EndlessClears,
                EndlessClearsKnown = copy.EndlessClearsUpdatedAt.HasValue,
                EndlessLives = copy.EndlessLives, EndlessLivesSource = copy.EndlessLivesSource,
                EndlessLivesUpdatedAt = copy.EndlessLivesUpdatedAt, LivesAwaitingObservation = copy.LivesAwaitingObservation,
                EndlessHistory = copy.EndlessHistory.TakeLast(100).Reverse().ToList(),
                EndlessClearsSource = copy.EndlessClearsSource, EndlessClearsUpdatedAt = copy.EndlessClearsUpdatedAt,
                ClearOcrPending = copy.ClearOcrPending, ClearOcrError = _clearOcrError,
                LastFrameAt = _lastFrameAt, ProcessingMs = _processingMs, Confidence = _confidence,
                Detected = _detected, Error = _error, Source = _source, IntervalMs = _intervalMs };
        }
    }
    public async Task StartAsync(ObsWebSocketClient obs, CourseConnectionSettings settings)
    {
        if (settings.CaptureIntervalMs is < 100 or > 10000) throw new ArgumentException("캡쳐 간격은 0.1~10초로 입력하세요.");
        await StopAsync();
        if (string.IsNullOrWhiteSpace(settings.ImagePath) && (!obs.Connected || string.IsNullOrWhiteSpace(settings.SourceName)))
            throw new InvalidOperationException("OBS 연결 후 캡처보드 소스를 선택하세요.");
        var options = JsonSerializer.Deserialize<CourseConnectionSettings>(JsonSerializer.Serialize(settings))!;
        lock (_sync) _intervalMs = options.CaptureIntervalMs;
        _stop = new CancellationTokenSource(); var token = _stop.Token;
        lock (_sync) { _tracker.Resume(DateTimeOffset.UtcNow); _tracking = true; _error = ""; _source = options.ImagePath.Length > 0 ? "이미지: " + Path.GetFileName(options.ImagePath) : options.SourceName; }
        _run = Task.Run(() => RunAsync(obs, options, token));
    }
    public async Task StopAsync()
    {
        if (_stop is not null)
        {
            await _stop.CancelAsync();
            if (_run is not null) { try { await _run; } catch (OperationCanceledException) { } }
            _stop.Dispose(); _stop = null; _run = null;
        }
        lock (_sync) { _tracking = false; _pending = 0; _pendingScore = 0; _tracker.Stop(DateTimeOffset.UtcNow); SaveLocked(); }
    }
    private async Task RunAsync(ObsWebSocketClient obs, CourseConnectionSettings options, CancellationToken token)
    {
        var events = Channel.CreateBounded<Observation>(new BoundedChannelOptions(32) { SingleReader = true, SingleWriter = true });
        var consumer = ConsumeAsync(events.Reader, options, token);
        var last = CourseSignal.Unknown;
        Observation? startObservation = null;
        var lastSave = DateTimeOffset.UtcNow;
        var lastScoreFrame = DateTimeOffset.MinValue;
        var lastClockFrame = DateTimeOffset.MinValue;
        try
        {
            using var hudDetector = new HudDeathDetector(options.CaptureIntervalMs);
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(options.CaptureIntervalMs));
            do
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                byte[] bytes;
                if (options.ImagePath.Length > 0) bytes = await File.ReadAllBytesAsync(options.ImagePath, token);
                else
                {
                    var result = await obs.RequestAsync("GetSourceScreenshot",
                        new { sourceName = options.SourceName, imageFormat = "jpg", imageWidth = 1920, imageHeight = 1080, imageCompressionQuality = 95 }, token);
                    var data = result.GetProperty("imageData").GetString()!;
                    bytes = Convert.FromBase64String(data[(data.IndexOf(',') + 1)..]);
                }
                var at = DateTimeOffset.UtcNow;
                var frame = GameFrame.Decode(bytes);
                foreach (var restart in hudDetector.Observe(frame, at))
                    if (!events.Writer.TryWrite(new Observation(CourseSignal.HudRestart, restart)))
                        throw new IOException("사망 감지 결과 처리 지연");
                var resultDetection = _vision.Detect(frame);
                var signal = resultDetection.Signal;
                var retryStart = false;
                if (signal == CourseSignal.Start && startObservation is not null && last == CourseSignal.Start)
                    lock (_sync)
                    {
                        startObservation.LatestFrame = frame;
                        retryStart = startObservation.RetryAfter <= at;
                        startObservation.EndlessSeen |= resultDetection.Endless;
                        // A clear life display may appear after the first successful OCR.
                        // Correct this same start episode without applying Start/death twice.
                        if (startObservation.Applied && startObservation.EndlessSeen && _tracker.Current?.Mode != "어마챌" &&
                            _tracker.Data.CurrentId == startObservation.RunId)
                        {
                            _tracker.ObserveEndless(CourseVision.ReadLives(frame), null, at, "시작 화면 OCR");
                        }
                    }
                lock (_sync)
                {
                    _lastFrameAt = at; _processingMs = clock.Elapsed.TotalMilliseconds;
                    _confidence = resultDetection.Score; _detected = signal.ToString();
                }
                signal = _signalFilter.Filter(signal, hudDetector.IsDark, at);
                if (signal is CourseSignal.Death or CourseSignal.Restart) signal = CourseSignal.Unknown;
                var scoreScreen = signal is CourseSignal.EndlessMap or CourseSignal.EndlessLobby;
                bool sampleClock;
                lock (_sync)
                {
                    sampleClock = signal == CourseSignal.Playing && _tracker.Current is { TimeLimit: null } &&
                        _pendingClock == 0 && (at - lastClockFrame).TotalMilliseconds >= 650;
                    if (sampleClock) { _pendingClock++; lastClockFrame = at; }
                }
                bool scoreReady; lock (_sync) scoreReady = !scoreScreen || _pendingScore == 0;
                if (scoreReady && signal != CourseSignal.Unknown && (sampleClock || retryStart || signal != last || signal == CourseSignal.Fade ||
                    (scoreScreen && (at - lastScoreFrame).TotalSeconds >= 1)))
                {
                    if (signal == CourseSignal.Start) lock (_sync) _pending++;
                    var observation = new Observation(signal, retryStart ? startObservation!.At : at, sampleClock || signal is CourseSignal.Start or CourseSignal.EndlessMap or CourseSignal.EndlessLobby ? frame : null)
                    { EndlessSeen = resultDetection.Endless };
                    if (scoreScreen) { lastScoreFrame = at; lock (_sync) _pendingScore = 1; }
                    startObservation = signal == CourseSignal.Start ? observation : null;
                    if (!events.Writer.TryWrite(observation))
                        throw new IOException("인식 사건 처리 지연: 추적을 중지했습니다. OCR 설정을 확인하세요.");
                    last = signal;
                }
                if ((at - lastSave).TotalSeconds >= 5) { lock (_sync) SaveLocked(); lastSave = at; }
                if (consumer.IsFaulted) await consumer;
            } while (await timer.WaitForNextTickAsync(token));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            lock (_sync) { _error = ex.Message; _tracker.Stop(_lastFrameAt ?? DateTimeOffset.UtcNow, "영상 연결 확인 필요"); }
        }
        finally
        {
            events.Writer.TryComplete();
            try { await consumer; } catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) { lock (_sync) _error = ex.Message; }
            lock (_sync)
            {
                _tracking = false; _pending = 0; _pendingScore = 0; _pendingClock = 0;
                _tracker.Stop(_lastFrameAt ?? DateTimeOffset.UtcNow, _error.Length > 0 ? "영상 연결 확인 필요" : "추적 중지");
                SaveLocked();
            }
        }
    }
    private async Task ConsumeAsync(ChannelReader<Observation> reader, CourseConnectionSettings options, CancellationToken token)
    {
        await foreach (var observation in reader.ReadAllAsync(token))
        {
            CourseInfo? info = null;
            bool detectedEndless;
            int? clearCount = null;
            int? livesCount = null;
            bool checkClears = false;
            if (observation.Signal == CourseSignal.Playing && observation.Frame is { } clockFrame)
            {
                try
                {
                    var seconds = await CourseVision.ReadClockAsync(clockFrame, options, token);
                    lock (_sync)
                    {
                        if (seconds.HasValue) _tracker.ObserveClock(seconds.Value);
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                catch (Exception ex) { lock (_sync) _error = "제한시간 OCR: " + ex.Message; }
                finally { lock (_sync) _pendingClock--; }
            }
            if (observation.Signal is CourseSignal.EndlessMap or CourseSignal.EndlessLobby)
            {
                try
                {
                    lock (_sync) checkClears = _tracker.ShouldReadEndlessClears;
                    if (checkClears) clearCount = await _scoreReader(observation.Frame!, options, token);
                    livesCount = await _vision.ReadEndlessLivesAsync(observation.Frame!, options, token);
                    lock (_sync) _clearOcrError = livesCount.HasValue ? "" : "목숨 OCR 확인 중 (직전 값 유지)";
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                catch (Exception ex) { lock (_sync) _clearOcrError = ex.Message; }
            }
            if (observation.Signal == CourseSignal.Start)
            {
                for (var attempt = 0; attempt < 3; attempt++)
                {
                    GameFrame frame;
                    lock (_sync) { frame = observation.LatestFrame!; detectedEndless = observation.EndlessSeen; }
                    try { info = await _vision.ReadCourseAsync(frame, detectedEndless, options, token); lock (_sync) _error = ""; break; }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                    catch (Exception ex) { lock (_sync) _error = ex.Message; }
                    if (attempt < 2) await Task.Delay(500, token);
                }
            }
            lock (_sync)
            {
                if (observation.Signal == CourseSignal.Start)
                {
                    if (info is not null && observation.EndlessSeen && info.Mode != "어마챌")
                        info = info with { Mode = "어마챌", Lives = CourseVision.ReadLives(observation.LatestFrame!) };
                }
                _tracker.Apply(observation.Signal, observation.At, info);
                if (observation.Signal == CourseSignal.Start)
                {
                    // The mode indicator remains available even if the map code was unreadable.
                    if (info is null) _tracker.Data.IsEndless = observation.EndlessSeen;
                    observation.RunId = _tracker.Data.CurrentId;
                    observation.Applied = info is not null;
                    if (info is null) observation.RetryAfter = DateTimeOffset.UtcNow.AddSeconds(1);
                }
                if (observation.Signal is CourseSignal.EndlessMap or CourseSignal.EndlessLobby)
                {
                    if (_tracker.Data.IsEndless)
                    {
                        if (checkClears) _tracker.ObserveEndlessClearScreen(clearCount, observation.At);
                        _tracker.ObserveEndless(livesCount, null, observation.At, "코스 이동 화면 OCR");
                        if (checkClears && _tracker.ShouldReadEndlessClears)
                            _clearOcrError = "어마챌 클리어 수 재확인 중 (직전 값 유지)";
                    }
                    _pendingScore = 0;
                }
                if (observation.Signal == CourseSignal.Start) _pending = Math.Max(0, _pending - 1);
                if (observation.Signal != CourseSignal.Playing) SaveLocked();
            }
        }
    }
    public void SetEndlessClears(int value)
    {
        lock (_sync) { _tracker.SetEndlessClears(value, DateTimeOffset.UtcNow, fromOcr: false); SaveLocked(); }
    }
    public void SetOverlayDirection(string key, string direction)
    {
        if (key is not ("course-time" or "course-code" or "course-deaths" or "course-title" or "course-creator") ||
            direction is not ("left" or "right" or "up" or "down" or "fade" or "none"))
            throw new ArgumentException("지원하지 않는 오버레이 또는 이동 방향입니다.");
        lock (_sync)
        {
            var previous = _tracker.Data.OverlayDirections;
            _tracker.Data.OverlayDirections = new(previous) { [key] = direction };
            try { SaveLocked(); }
            catch { _tracker.Data.OverlayDirections = previous; throw; }
        }
    }
    public void SetOverlayFontPoints(string key, double points)
    {
        if (!key.StartsWith("course-", StringComparison.Ordinal) || !double.IsFinite(points) || points < 0 || points > 600)
            throw new ArgumentException("글자 크기는 0(자동) 또는 1~600pt로 입력하세요.");
        lock (_sync)
        {
            var previous = _tracker.Data.OverlayFontPoints;
            _tracker.Data.OverlayFontPoints = new(previous) { [key] = points };
            try { SaveLocked(); } catch { _tracker.Data.OverlayFontPoints = previous; throw; }
        }
    }
    public void SetOverlayLayout(IEnumerable<CourseOverlayElement> elements, int width = 1920, int height = 1080)
    {
        var next = JsonSerializer.Deserialize<List<CourseOverlayElement>>(JsonSerializer.Serialize(elements))!;
        var kinds = new[] { "time", "code", "clears", "deaths", "title", "creator", "status", "mode", "attempt", "lives", "note", "source" }.Select(x => "course-" + x).ToHashSet();
        if (width is < 320 or > 7680 || height is < 180 or > 4320 || next.Count > 30 || next.Select(x => x.Id).Distinct().Count() != next.Count || next.Any(x =>
            string.IsNullOrWhiteSpace(x.Id) || x.Id.Length > 64 || !kinds.Contains(x.Kind) ||
            new[] { x.X, x.Y, x.Width, x.Height, x.FontPoints }.Any(v => !double.IsFinite(v)) ||
            x.X < 0 || x.Y < 0 || x.Width < 16 || x.Height < 16 || x.X + x.Width > width || x.Y + x.Height > height ||
            x.FontPoints < 1 || x.FontPoints > 600))
            throw new ArgumentException("지정한 해상도 안에 최대 30개, 글자 크기는 1~600pt로 설정하세요. 해상도 범위: 320×180~7680×4320.");
        lock (_sync)
        {
            var previous = _tracker.Data.OverlayLayout; var previousWidth = _tracker.Data.OverlayWidth; var previousHeight = _tracker.Data.OverlayHeight;
            _tracker.Data.OverlayLayout = next; _tracker.Data.OverlayWidth = width; _tracker.Data.OverlayHeight = height;
            try { SaveLocked(); } catch { _tracker.Data.OverlayLayout = previous; _tracker.Data.OverlayWidth = previousWidth; _tracker.Data.OverlayHeight = previousHeight; throw; }
        }
    }
    public async Task ResetAsync()
    {
        await StopAsync();
        lock (_sync)
        {
            var backupDirectory = Path.Combine(Path.GetDirectoryName(_path)!, "backups");
            Directory.CreateDirectory(backupDirectory);
            File.Copy(_path, Path.Combine(backupDirectory,
                $"course-before-reset-{DateTimeOffset.Now:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.json"));
            var previous = _tracker;
            _tracker = new CourseTracker(new CourseTrackingData { OverlayDirections = new(previous.Data.OverlayDirections), OverlayFontPoints = new(previous.Data.OverlayFontPoints), OverlayLayout = previous.Data.OverlayLayout, OverlayWidth = previous.Data.OverlayWidth, OverlayHeight = previous.Data.OverlayHeight });
            try { SaveLocked(); }
            catch { _tracker = previous; throw; }
            _signalFilter = new();
            _lastFrameAt = null; _processingMs = _confidence = 0;
            _error = _source = _clearOcrError = ""; _detected = "대기";
        }
    }
    public void CorrectCurrent(CourseInfo info)
    {
        lock (_sync)
        {
            if (_tracking) throw new InvalidOperationException("정보 보정은 추적 중지 후 실행하세요.");
            var current = _tracker.Current;
            if (current is null) throw new InvalidOperationException("보정할 맵 기록이 없습니다. 시작 화면에서 맵 코드를 먼저 인식하세요.");
            if (CourseVision.ParseCode(info.Code) != current.Code) throw new InvalidOperationException("맵 코드는 기록 식별자이므로 변경할 수 없습니다.");
            current.Title = info.Title; current.Creator = info.Creator;
            _error = ""; SaveLocked();
        }
    }
    private void SaveLocked()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(_tracker.Checkpoint(DateTimeOffset.UtcNow), new JsonSerializerOptions { WriteIndented = true }));
        if (File.Exists(_path)) File.Copy(_path, _path + ".bak", true);
        File.Move(temp, _path, true);
    }
}
