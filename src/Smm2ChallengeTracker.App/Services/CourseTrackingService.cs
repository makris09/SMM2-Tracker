using System.IO;
using System.Text.Json;
using System.Threading.Channels;
using Smm2ChallengeTracker.App.Models;

namespace Smm2ChallengeTracker.App.Services;

public sealed class CourseTrackingService
{
    private static readonly JsonSerializerOptions SaveOptions = new() { WriteIndented = true };
    private readonly object _sync = new();
    private CourseTracker _tracker;
    private CourseSignalFilter _signalFilter = new();
    private readonly CourseVision _vision = new();
    private readonly Func<GameFrame, CourseConnectionSettings, CancellationToken, Task<int?>> _livesReader;
    private readonly CourseNameReader.Ocr? _readNames;
    private readonly string _path;
    private CancellationTokenSource? _stop;
    private Task? _run;
    private DateTimeOffset? _lastFrameAt;
    private double _processingMs, _confidence;
    private string _error = "", _source = "", _detected = "대기";
    private int _pending;
    private int _pendingScore;
    private bool _recoveredFromBackup;
    private bool _tracking;
    private int _intervalMs = 500;
    private string _clearOcrError = "";
    private string _textNotice = "";
    private readonly HashSet<CourseRun> _pendingNames = new();

    private sealed record TextRequest(CourseRun Run, GameFrame Frame);

    internal string TextNotice
    {
        get { lock (_sync) return _textNotice; }
    }

    private sealed record Observation(CourseSignal Signal, DateTimeOffset At, GameFrame? Frame = null)
    {
        public MapResult? Map { get; init; }
        public string? EarlyCode { get; set; }
        public GameFrame? LatestFrame { get; set; } = Frame;
        public DateTimeOffset? RetryAfter { get; set; }
        public bool EndlessSeen { get; set; }
        public bool Applied { get; set; }
        public bool LivesRead { get; set; }
        public string? RunId { get; set; }
    }
    public CourseTrackingService(string path) : this(path, null) { }
    internal CourseTrackingService(string path,
        Func<GameFrame, CourseConnectionSettings, CancellationToken, Task<int?>>? livesReader,
        CourseNameReader.Ocr? readNames = null)
    {
        _livesReader = livesReader ?? _vision.ReadEndlessLivesAsync;
        _readNames = readNames;
        _path = path;
        CourseTrackingData? data = null;
        if (File.Exists(path))
        {
            try { data = ReadData(path); }
            catch (JsonException) when (File.Exists(path + ".bak"))
            {
                data = ReadData(path + ".bak");
                _recoveredFromBackup = true;
            }
        }
        _tracker = new CourseTracker(data);
    }

    private static CourseTrackingData ReadData(string path) =>
        JsonSerializer.Deserialize<CourseTrackingData>(File.ReadAllText(path))
            ?? throw new JsonException("플레이 기록이 비어 있습니다.");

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
        copy.NamesPending = _pendingNames.Contains(run);
        if (run.Id == _tracker.Data.CurrentId) copy.ElapsedSeconds = _tracker.Elapsed(now);
        if (!includeNote) copy.Note = "";
        return copy;
    }
    internal (string Warning, int? Suggestion) MapReview()
    {
        lock (_sync)
        {
            var data = _tracker.Data;
            if (!data.IsEndless) return ("", null);
            if (_tracker.MapWarning.Length > 0)
                return (_tracker.MapWarning, _tracker.SuggestedClears);
            if (!_tracker.HasConfirmedClears && data.EndlessClearsUpdatedAt.HasValue)
                return ($"이전 기록은 {data.EndlessClears}클입니다. 지도에서 다시 확인한 뒤 방송에 표시합니다.", null);
            return ("", null);
        }
    }
    public object Snapshot() => Snapshot(forOverlay: false);
    internal object OverlaySnapshot() => Snapshot(forOverlay: true);

    private object Snapshot(bool forOverlay)
    {
        lock (_sync)
        {
            var now = DateTimeOffset.UtcNow;
            var copy = _tracker.Data;
            // Never publish OCR diagnostics, file paths or correction prompts.
            var error = !forOverlay ? _error :
                !_tracking && _error.Length > 0 ? "영상 연결 확인" : "";
            return new { ServerTime = now, Tracking = _tracking, IsRunning = _tracker.Running,
                IsCourseActive = _tracker.IsCourseActive, OverlayDirections = new Dictionary<string, string>(copy.OverlayDirections),
                OverlayFontPoints = new Dictionary<string, double>(copy.OverlayFontPoints),
                OverlayLayout = copy.OverlayLayout.Select(x => x.Copy()).ToList(),
                OverlayWidth = copy.OverlayWidth, OverlayHeight = copy.OverlayHeight,
                OverlayFont = OverlayFonts.Resolve(copy.OverlayFont),
                Activity = _pending > 0 ? "맵 정보 읽는 중" : _tracker.Activity,
                Pending = _pending > 0, Course = _tracker.Current is { } current ? CopyRun(current, now, false) : null,
                RecentRuns = copy.Runs.TakeLast(12).Reverse().Select(r => CopyRun(r, now, false)).ToList(),
                TotalClears = copy.Runs.Count(x => x.ClearedAt.HasValue),
                TotalDeaths = copy.Runs.Sum(x => x.Deaths),
                IsEndless = copy.IsEndless,
                EndlessClears = forOverlay && !_tracker.HasConfirmedClears ? 0 : copy.EndlessClears,
                EndlessClearsKnown = _tracker.HasConfirmedClears,
                EndlessLives = copy.EndlessLives, EndlessLivesSource = copy.EndlessLivesSource,
                EndlessLivesUpdatedAt = copy.EndlessLivesUpdatedAt, LivesAwaitingObservation = copy.LivesAwaitingObservation,
                EndlessHistory = forOverlay ? [] : copy.EndlessHistory.TakeLast(100).Reverse().ToList(),
                EndlessClearsSource = copy.EndlessClearsSource, EndlessClearsUpdatedAt = copy.EndlessClearsUpdatedAt,
                ClearOcrPending = copy.ClearOcrPending, ClearOcrError = forOverlay ? "" : _clearOcrError,
                LastFrameAt = _lastFrameAt, ProcessingMs = _processingMs, Confidence = _confidence,
                Detected = _detected, Error = error, Source = _source, IntervalMs = _intervalMs };
        }
    }
    public async Task StartAsync(ObsWebSocketClient obs, CourseConnectionSettings settings)
    {
        if (settings.CaptureIntervalMs is < 100 or > 10000) throw new ArgumentException("캡처 간격은 0.1~10초로 입력하세요.");
        await StopAsync();
        if (string.IsNullOrWhiteSpace(settings.ImagePath) && (!obs.Connected || string.IsNullOrWhiteSpace(settings.SourceName)))
            throw new InvalidOperationException("OBS 연결 후 캡처보드 소스를 선택하세요.");
        var options = JsonSerializer.Deserialize<CourseConnectionSettings>(JsonSerializer.Serialize(settings))!;
        lock (_sync) _intervalMs = options.CaptureIntervalMs;
        _stop = new CancellationTokenSource();
        var token = _stop.Token;
        lock (_sync)
        {
            _tracker.Resume(DateTimeOffset.UtcNow);
            _tracking = true;
            _error = _textNotice = _clearOcrError = "";
            _source = options.ImagePath.Length > 0
                ? "이미지 " + Path.GetFileName(options.ImagePath)
                : options.SourceName;
        }
        _run = Task.Run(() => RunAsync(obs, options, token));
    }
    public async Task StopAsync()
    {
        if (_stop is { } stop)
        {
            var run = _run;
            try
            {
                await stop.CancelAsync();
                if (run != null) await run;
            }
            finally
            {
                lock (_sync)
                {
                    if (_stop == stop)
                    {
                        _stop = null;
                        _run = null;
                        stop.Dispose();
                    }
                }
            }
            // RunAsync saves after both consumers have stopped.
            return;
        }
        lock (_sync)
        {
            _tracking = false;
            _pending = _pendingScore = 0;
            _tracker.Stop(DateTimeOffset.UtcNow);
            SaveLocked();
        }
    }
    private async Task RunAsync(ObsWebSocketClient obs, CourseConnectionSettings options, CancellationToken token)
    {
        var events = Channel.CreateBounded<Observation>(new BoundedChannelOptions(32) { SingleReader = true, SingleWriter = true });
        var consumer = ConsumeAsync(events.Reader, options, token);
        var last = CourseSignal.Unknown;
        Observation? startObservation = null;
        var lastSave = DateTimeOffset.UtcNow;
        var lastScoreFrame = DateTimeOffset.MinValue;
        try
        {
            using var capture = new CaptureSession(_vision, options.CaptureIntervalMs);
            var cadence = new CaptureCadence(options.CaptureIntervalMs, options.DetectShortFades);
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
                var detected = capture.Observe(frame, at);
                int nextInterval = cadence.Next(detected, at);
                if (timer.Period.TotalMilliseconds != nextInterval)
                {
                    capture.SetInterval(nextInterval);
                    timer.Period = TimeSpan.FromMilliseconds(nextInterval);
                    lock (_sync) _intervalMs = nextInterval;
                }

                if (detected.Restart is { } restart && !events.Writer.TryWrite(new Observation(CourseSignal.HudRestart, restart)))
                    throw new IOException("사망 판정이 늦어져 캡처를 중지했습니다. 설정에서 캡처 간격을 늘려 주세요.");
                if (detected.Map is { } map && !events.Writer.TryWrite(new Observation(CourseSignal.Unknown, at) { Map = map }))
                    throw new IOException("지도를 읽는 데 시간이 걸려 캡처를 중지했습니다. 설정에서 캡처 간격을 늘려 주세요.");
                if (detected.Playback || detected.HeldCard)
                {
                    lock (_sync)
                    {
                        _lastFrameAt = at;
                        _processingMs = clock.Elapsed.TotalMilliseconds;
                        _confidence = detected.Detection.Score;
                        _detected = detected.Playback ? "스위치 앨범" : "재도전 카드";
                    }
                    if (detected.Playback)
                    {
                        startObservation = null;
                        last = CourseSignal.Unknown;
                    }
                    if (consumer.IsFaulted) await consumer;
                    continue;
                }
                var resultDetection = detected.Detection;
                var signal = resultDetection.Signal;
                var retryStart = false;
                if (signal == CourseSignal.Start && startObservation is not null && last == CourseSignal.Start)
                    lock (_sync)
                    {
                        startObservation.LatestFrame = frame;
                        startObservation.EarlyCode ??= detected.EarlyCode;
                        retryStart = startObservation.RetryAfter is { } retry &&
                            (retry <= at || startObservation.EarlyCode != null);
                        startObservation.EndlessSeen |= resultDetection.Endless;
                        // A clear life display may appear after the first successful OCR.
                        // Correct this same start episode without applying Start/death twice.
                        if (startObservation.Applied && startObservation.EndlessSeen && !startObservation.LivesRead &&
                            _tracker.Data.CurrentId == startObservation.RunId)
                        {
                            var lives = CourseVision.ReadLives(frame);
                            if (lives.HasValue || _tracker.Current?.Mode != "어마챌")
                                _tracker.ObserveLives(lives, at, "시작 화면 확인");
                            startObservation.LivesRead = lives.HasValue;
                            if (lives.HasValue) _clearOcrError = "";
                        }
                    }
                lock (_sync)
                {
                    _lastFrameAt = at;
                    _processingMs = clock.Elapsed.TotalMilliseconds;
                    _confidence = resultDetection.Score;
                    _detected = signal.ToString();
                }
                signal = _signalFilter.Filter(signal, detected.Dark, at);
                if (signal is CourseSignal.Death or CourseSignal.Restart) signal = CourseSignal.Unknown;
                var scoreScreen = signal is CourseSignal.EndlessMap or CourseSignal.EndlessLobby;
                bool scoreReady = true;
                if (scoreScreen)
                {
                    lock (_sync) scoreReady = _pendingScore == 0;
                }

                bool scoreDue = scoreScreen && (at - lastScoreFrame).TotalSeconds >= 1;
                bool changed = retryStart || signal != last || scoreDue;

                // A fade separates two start cards, but changes no stored state.
                if (signal == CourseSignal.Fade)
                {
                    last = signal;
                    startObservation = null;
                }
                else if (scoreReady && signal != CourseSignal.Unknown && changed)
                {
                    if (signal == CourseSignal.Start) lock (_sync) _pending++;
                    bool needsFrame = signal == CourseSignal.Start || scoreScreen;
                    var when = retryStart ? startObservation!.At : at;
                    var observation = new Observation(signal, when, needsFrame ? frame : null)
                    {
                        EndlessSeen = resultDetection.Endless || (retryStart && startObservation!.EndlessSeen),
                        EarlyCode = detected.EarlyCode
                    };
                    if (scoreScreen)
                    {
                        lastScoreFrame = at;
                        lock (_sync) _pendingScore = 1;
                    }
                    startObservation = signal == CourseSignal.Start ? observation : null;
                    if (!events.Writer.TryWrite(observation))
                        throw new IOException("화면 처리가 늦어져 캡처를 중지했습니다. 캡처 간격을 늘리거나 글자 인식 설정을 확인하세요.");
                    last = signal;
                }
                if ((at - lastSave).TotalSeconds >= 5) { lock (_sync) SaveLocked(); lastSave = at; }
                if (consumer.IsFaulted) await consumer;
            } while (await timer.WaitForNextTickAsync(token));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            lock (_sync)
            {
                _error = ex.Message;
                _tracker.Stop(_lastFrameAt ?? DateTimeOffset.UtcNow, "영상 연결 확인 필요");
            }
        }
        finally
        {
            events.Writer.TryComplete();
            try { await consumer; } catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) { lock (_sync) _error = ex.Message; }
            lock (_sync)
            {
                _tracking = false;
                _pending = _pendingScore = 0;
                _pendingNames.Clear();
                _tracker.Stop(_lastFrameAt ?? DateTimeOffset.UtcNow, _error.Length > 0 ? "영상 연결 확인 필요" : "캡처 중지");
                SaveLocked();
            }
        }
    }
    private async Task ConsumeAsync(ChannelReader<Observation> reader,
        CourseConnectionSettings options, CancellationToken token)
    {
        // Title and creator recognition can lag behind gameplay.
        // The gameplay queue must keep accepting deaths and map confirmations.
        var text = Channel.CreateBounded<TextRequest>(new BoundedChannelOptions(2)
        {
            SingleReader = true,
            SingleWriter = true
        });
        var textWorker = ReadTextAsync(text.Reader, options, token);
        try
        {
            await foreach (var observation in reader.ReadAllAsync(token))
                await ApplyAsync(observation, options, text.Writer, token);
        }
        finally
        {
            text.Writer.TryComplete();
            await textWorker;
        }
    }

    private async Task ApplyAsync(Observation observation, CourseConnectionSettings options,
        ChannelWriter<TextRequest> text, CancellationToken token)
    {
        if (observation.Map is { } map)
        {
            ObserveMap(map, observation.At);
            return;
        }

        bool scoreScreen = observation.Signal is CourseSignal.EndlessMap or CourseSignal.EndlessLobby;
        var lives = scoreScreen ? await ReadLivesAsync(observation.Frame!, options, token) : null;
        var start = observation.Signal == CourseSignal.Start;
        var info = start ? await ReadStartAsync(observation, options, token) : null;
        bool readNames = info != null && (options.UseWizul || CourseVision.HasTextReader(options));

        lock (_sync)
        {
            if (info != null && observation.EndlessSeen && info.Mode != "어마챌")
                info = info with { Mode = "어마챌", Lives = CourseVision.ReadLives(observation.LatestFrame!) };

            _tracker.Apply(observation.Signal, observation.At, info);
            if (start)
            {
                // A missing life display is not proof of leaving Endless.
                if (info == null && observation.EndlessSeen) _tracker.Data.IsEndless = true;
                observation.RunId = _tracker.Data.CurrentId;
                observation.Applied = info != null;
                observation.LivesRead = info?.Lives != null;
                if (observation.LivesRead) _clearOcrError = "";
                if (info == null) observation.RetryAfter = DateTimeOffset.UtcNow.AddSeconds(1);
                _pending = Math.Max(0, _pending - 1);
                _textNotice = "";
                if (readNames && _tracker.Current is { } run && !_pendingNames.Contains(run))
                {
                    if (text.TryWrite(new(run, observation.LatestFrame!)))
                        _pendingNames.Add(run);
                    else
                        _textNotice = "맵 정보 확인이 늦어져 맵 코드만 기록했습니다.";
                }
            }
            if (scoreScreen)
            {
                if (_tracker.Data.IsEndless)
                    _tracker.ObserveLives(lives, observation.At, "지도와 대기 화면 확인");
                _pendingScore = 0;
            }
            if (observation.Signal != CourseSignal.Playing) SaveLocked();
        }
    }

    private async Task<CourseInfo?> ReadStartAsync(Observation observation,
        CourseConnectionSettings options, CancellationToken token)
    {
        // The native code reader is synchronous. Limit the optional OCR
        // fallback across all retries, even if its worker has stalled.
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(token);
        budget.CancelAfter(TimeSpan.FromSeconds(3));
        for (var attempt = 0; attempt < 3; attempt++)
        {
            GameFrame frame;
            bool endless;
            string? earlyCode;
            lock (_sync)
            {
                frame = observation.LatestFrame!;
                endless = observation.EndlessSeen;
                earlyCode = observation.EarlyCode;
            }
            try
            {
                var info = await CourseVision.ReadIdentityAsync(frame, endless, options,
                    budget.Token, earlyCode);
                lock (_sync) _error = "";
                return info;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (OperationCanceledException)
            {
                lock (_sync) _error = "맵 코드 인식 시간이 초과됐습니다. 다음 시작 화면에서 다시 확인합니다.";
                break;
            }
            catch (Exception ex)
            {
                lock (_sync) _error = ex.Message;
            }
            if (attempt < 2 && !budget.IsCancellationRequested)
                await Task.Delay(500, token);
        }
        return null;
    }

    private async Task<int?> ReadLivesAsync(GameFrame frame,
        CourseConnectionSettings options, CancellationToken token)
    {
        try
        {
            var lives = await _livesReader(frame, options, token);
            lock (_sync) _clearOcrError = lives.HasValue ? "" : "목숨 수는 다음 화면에서 다시 확인합니다.";
            return lives;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            lock (_sync) _clearOcrError = ex.Message;
            return null;
        }
    }

    private async Task ReadTextAsync(ChannelReader<TextRequest> requests,
        CourseConnectionSettings options, CancellationToken token)
    {
        var reader = new CourseNameReader(_readNames);
        await foreach (var request in requests.ReadAllAsync(token))
        {
            (string Title, string Creator) names;
            try
            {
                names = await reader.ReadAsync(request.Run.Code, request.Frame, options, token);
                token.ThrowIfCancellationRequested();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception)
            {
                lock (_sync)
                {
                    _pendingNames.Remove(request.Run);
                    if (_tracker.Current == request.Run)
                        _textNotice = options.UseWizul
                            ? "맵 코드는 기록했습니다. Wizul 연결과 글자 인식 설정을 확인하세요."
                            : "맵 코드는 기록했습니다. 제목과 제작자 인식 설정을 확인하세요.";
                }
                continue;
            }

            // A late result belongs to the original run, even after a clear or retry.
            lock (_sync)
            {
                var run = request.Run;
                _pendingNames.Remove(run);
                var before = (run.Title, run.Creator);
                run.UpdateNames(names.Title, names.Creator);
                if (before == (run.Title, run.Creator)) continue;
                try { SaveLocked(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Keep the labels in memory for the next regular save.
                    _textNotice = "맵 정보를 저장하지 못했습니다. 다음 저장 때 다시 시도합니다.";
                }
            }
        }
    }

    internal void ObserveMap(MapResult map, DateTimeOffset at)
    {
        lock (_sync)
        {
            _tracker.ObserveMap(map, at);
            SaveLocked();
        }
    }

    internal bool ResolveMap(int candidate, bool accept)
    {
        lock (_sync)
        {
            if (!_tracker.ResolveMap(candidate, accept, DateTimeOffset.UtcNow)) return false;
            if (accept) SaveLocked();
            return true;
        }
    }

    public void SetEndlessClears(int value)
    {
        lock (_sync)
        {
            _tracker.SetEndlessClears(value, DateTimeOffset.UtcNow);
            SaveLocked();
        }
    }

    public void SetOverlayDirection(string key, string direction)
    {
        if (OverlayMetrics.Find(key)?.Animated != true ||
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
    internal static void ValidateLayout(List<CourseOverlayElement> items, int width, int height)
    {
        if (width is < 320 or > 7680 || height is < 180 or > 4320)
            throw new ArgumentException("해상도는 320×180부터 7680×4320까지 설정할 수 있습니다.");
        const string message = "요소는 화면 안에 최대 30개까지 배치하고 글자 크기는 1~600pt로 설정하세요.";
        if (items.Count > 30) throw new ArgumentException(message);
        var ids = new HashSet<string>();
        foreach (var item in items)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.Id) || item.Id.Length > 64 || !ids.Add(item.Id))
                throw new ArgumentException(message);
            if (OverlayMetrics.Find(item.Kind) == null || (item.Center && item.AlignRight))
                throw new ArgumentException(message);
            if (!double.IsFinite(item.FontPoints) || item.FontPoints is < 1 or > 600)
                throw new ArgumentException(message);

            // Positive bounds also reject NaN and infinite coordinates.
            bool fits = item.X >= 0 && item.Y >= 0 && item.Width >= 16 && item.Height >= 16 &&
                item.X + item.Width <= width && item.Y + item.Height <= height;
            if (!fits) throw new ArgumentException(message);
        }
    }

    public void SetOverlayLayout(IEnumerable<CourseOverlayElement> elements, int width = 1920, int height = 1080,
        string font = OverlayFonts.NotoSansKR)
    {
        var next = elements.Select(item => item.Copy()).ToList();
        ValidateLayout(next, width, height);
        lock (_sync)
        {
            var data = _tracker.Data;
            var previous = (data.OverlayLayout, data.OverlayWidth, data.OverlayHeight, data.OverlayFont);
            data.OverlayLayout = next;
            data.OverlayWidth = width;
            data.OverlayHeight = height;
            data.OverlayFont = OverlayFonts.Resolve(font);
            try
            {
                SaveLocked();
            }
            catch
            {
                (data.OverlayLayout, data.OverlayWidth, data.OverlayHeight, data.OverlayFont) = previous;
                throw;
            }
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
            _tracker = new CourseTracker(new CourseTrackingData
            {
                OverlayDirections = new(previous.Data.OverlayDirections),
                OverlayFontPoints = new(previous.Data.OverlayFontPoints),
                OverlayLayout = previous.Data.OverlayLayout,
                OverlayWidth = previous.Data.OverlayWidth,
                OverlayHeight = previous.Data.OverlayHeight,
                OverlayFont = previous.Data.OverlayFont
            });
            try { SaveLocked(); }
            catch { _tracker = previous; throw; }
            _signalFilter = new();
            _lastFrameAt = null; _processingMs = _confidence = 0;
            _error = _source = _clearOcrError = _textNotice = "";
            _detected = "대기";
        }
    }
    public void CorrectCurrent(CourseInfo info)
    {
        lock (_sync)
        {
            if (_tracking) throw new InvalidOperationException("캡처를 중지한 뒤 수정해 주세요.");
            var current = _tracker.Current;
            if (current is null) throw new InvalidOperationException("수정할 맵이 없습니다. 맵 시작 화면에서 코드를 먼저 읽어야 합니다.");
            if (CourseVision.ParseCode(info.Code) != current.Code) throw new InvalidOperationException("맵 코드는 변경할 수 없습니다.");
            if (string.IsNullOrWhiteSpace(info.Title) && string.IsNullOrWhiteSpace(info.Creator))
                throw new InvalidOperationException("수정할 맵 제목이나 제작자 이름을 입력하세요.");
            var oldTitle = current.Title;
            var oldCreator = current.Creator;
            current.UpdateNames(info.Title, info.Creator);
            try { SaveLocked(); }
            catch
            {
                current.Title = oldTitle;
                current.Creator = oldCreator;
                throw;
            }
            _textNotice = "";
        }
    }
    private void SaveLocked()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temp = _path + ".tmp";
        using (var stream = File.Create(temp))
            JsonSerializer.Serialize(stream, _tracker.Checkpoint(DateTimeOffset.UtcNow), SaveOptions);

        // After recovery the existing primary is corrupt. Never promote it to backup.
        if (File.Exists(_path))
            File.Replace(temp, _path, _recoveredFromBackup ? null : _path + ".bak");
        else
            File.Move(temp, _path);
        _recoveredFromBackup = false;
    }
}
