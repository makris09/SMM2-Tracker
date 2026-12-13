using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Smm2ChallengeTracker.App.Models;

namespace Smm2ChallengeTracker.App.Services;

public sealed record GameFrame(int Width, int Height, byte[] Pixels)
{
    // Convert a point on the 1920 × 1080 HUD to its BGRA byte offset in this frame.
    internal int PixelOffset(int x, int y)
    {
        int column = x * Width / 1920;
        int row = y * Height / 1080;
        return (row * Width + column) * 4;
    }

    public static GameFrame Decode(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var source = new FormatConvertedBitmap(decoder.Frames[0], PixelFormats.Bgra32, null, 0);
        var pixels = new byte[source.PixelWidth * source.PixelHeight * 4];
        source.CopyPixels(pixels, source.PixelWidth * 4, 0);
        return new(source.PixelWidth, source.PixelHeight, pixels);
    }
    public byte[] Gray(double x, double y, double w, double h, int width = 240, int height = 60)
    {
        var result = new byte[width * height];
        for (var row = 0; row < height; row++)
        for (var col = 0; col < width; col++)
        {
            var sx = Math.Clamp((int)((x + (col + .5) / width * w) * Width), 0, Width - 1);
            var sy = Math.Clamp((int)((y + (row + .5) / height * h) * Height), 0, Height - 1);
            var i = (sy * Width + sx) * 4;
            result[row * width + col] = (byte)((Pixels[i + 2] * 299 + Pixels[i + 1] * 587 + Pixels[i] * 114) / 1000);
        }
        return result;
    }
    public double RedSelectionRatio(double x, double y, double w, double h)
    {
        var hits = 0; var count = 0;
        for (var row = 0; row < 30; row++)
        for (var col = 0; col < 80; col++)
        {
            var sx = Math.Clamp((int)((x + col / 80.0 * w) * Width), 0, Width - 1);
            var sy = Math.Clamp((int)((y + row / 30.0 * h) * Height), 0, Height - 1);
            var i = (sy * Width + sx) * 4;
            var r = Pixels[i + 2]; var g = Pixels[i + 1]; var b = Pixels[i];
            if (r >= 8 && r > g * 1.5 && r > b * 1.4) hits++;
            count++;
        }
        return (double)hits / count;
    }
    public void SaveCrop(string path, double x, double y, double w, double h, int scale = 1)
    {
        var bitmap = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Bgra32, null, Pixels, Width * 4);
        var rect = new Int32Rect((int)(x * Width), (int)(y * Height),
            Math.Max(1, (int)(w * Width)), Math.Max(1, (int)(h * Height)));
        BitmapSource crop = new CroppedBitmap(bitmap, rect);
        if (scale != 1) crop = new TransformedBitmap(crop, new ScaleTransform(scale, scale));
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(crop));
        using var file = File.Create(path); encoder.Save(file);
    }
    public void SaveTextCrop(string path, double x, double y, double w, double h)
    {
        var width = Math.Max(1, (int)(Width * w) * 2);
        var height = Math.Max(1, (int)(Height * h) * 2);
        var gray = Gray(x, y, w, h, width, height);
        var minimum = gray.Min(); var range = gray.Max() - minimum;
        if (range > 0) for (var i = 0; i < gray.Length; i++) gray[i] = (byte)((gray[i] - minimum) * 255 / range);
        var bitmap = BitmapSource.Create(width, height, 192, 192, PixelFormats.Gray8, null, gray, width);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(path); encoder.Save(file);
    }
}
public sealed record CourseDetection(CourseSignal Signal, double Score, bool Endless);
public sealed partial class CourseVision
{
    // Only derived templates are shared. Never retain a full reference or a live frame.
    private static readonly byte[] _startTemplate, _clearTemplate, _exitTemplate, _exitCaptureTemplate;
    private static readonly byte[] _restartTemplate, _livesTemplate, _scoreRing, _mapLifeCross;
    private static readonly byte[] _videoClear, _mainHeading, _mainCourseButton, _endlessHeading;
    private static readonly byte[] _videoRing, _videoMapCross, _suspendMessage, _pauseHeader;
    private static readonly byte[] _videoRestart, _pauseLeft, _deathShape, _deathShapeAlternate;

    static CourseVision()
    {
        var start = Reference("course-start.png");
        _startTemplate = start.Gray(.05, .07, .90, .24);
        var cross = start.Gray(.501, .622, .023, .042, 40, 40);
        var largest = WhiteComponents(cross, 40, 40, out var threshold).MaxBy(x => x.Area)!;
        _livesTemplate = NormalizeGlyph(cross, 40, largest, threshold);
        _clearTemplate = Reference("course-clear.png").Gray(.245, .43, .52, .15);

        // The older stream crop and the fixed capture source have different button appearances.
        var menu = Reference("pause-menu.png");
        _exitTemplate = menu.Gray(.657, .718, .315, .092);
        _exitCaptureTemplate = Reference("pause-menu-exit-20260922.png").Gray(.657, .718, .315, .092);
        _restartTemplate = InvertedRestart(menu);
        var map = Reference("endless-map.jpeg");
        _scoreRing = map.Gray(.166, .062, .039, .071, 32, 32);
        _mapLifeCross = map.Gray(.074, .079, .022, .040, 24, 24);

        var main = Reference("video-main-menu.png");
        _mainHeading = main.Gray(.39, .415, .21, .07);
        _mainCourseButton = main.Gray(.275, .27, .10, .05);
        var route = Reference("video-endless-map.png");
        _videoRing = route.Gray(.166, .062, .039, .071, 32, 32);
        _videoMapCross = route.Gray(.074, .079, .022, .040, 24, 24);
        var pause = Reference("video-pause-menu.png");
        _pauseHeader = pause.Gray(.70, .035, .24, .08);
        _videoRestart = InvertedRestart(pause);
        _pauseLeft = pause.Gray(.707, .034, .103, .074, 96, 36);
        _videoClear = Reference("video-course-clear.png").Gray(.245, .43, .52, .15);
        _endlessHeading = Reference("video-endless-lobby.png").Gray(.08, .025, .35, .075);
        _suspendMessage = Reference("video-endless-suspend.png").Gray(.398, .485, .21, .065);
        _deathShape = DeathTemplate("video-death.png", new Glyph(261, 265, 278, 283, 0));
        _deathShapeAlternate = DeathTemplate("video-endless-death.png", new Glyph(505, 421, 522, 438, 0));
    }

    private static byte[] InvertedRestart(GameFrame frame) =>
        frame.Gray(.657, .590, .315, .092).Select(x => (byte)(255 - x)).ToArray();

    private static byte[] DeathTemplate(string file, Glyph glyph)
    {
        var mask = RedMask(Reference(file));
        return NormalizeGlyph(mask, 960, glyph, mask.Max() * .60);
    }

    public static GameFrame Reference(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Smm2ChallengeTracker.App.Assets." + name)
            ?? throw new FileNotFoundException("기준 이미지가 없습니다: " + name);
        using var bytes = new MemoryStream(); stream.CopyTo(bytes);
        return GameFrame.Decode(bytes.ToArray());
    }
    public static double Correlation(byte[] a, byte[] b)
    {
        if (a.Length != b.Length || a.Length == 0) return 0;
        var ma = a.Average(x => (double)x);
        var mb = b.Average(x => (double)x);
        double va = 0, vb = 0, cov = 0;
        for (var i = 0; i < a.Length; i++)
        {
            var da = a[i] - ma;
            var db = b[i] - mb;
            va += da * da;
            vb += db * db;
            cov += da * db;
        }
        if (va / a.Length < 4 || vb / b.Length < 4) return 0;
        return cov / Math.Sqrt(va * vb);
    }
    public CourseDetection Detect(GameFrame frame)
    {
        var video = DetectVideoScene(frame);
        if (video is not null) return video;
        var ring = Correlation(_scoreRing, frame.Gray(.166, .062, .039, .071, 32, 32));
        if (ring >= .80 && Correlation(_mapLifeCross, frame.Gray(.074, .079, .022, .040, 24, 24)) >= .70)
            return new(CourseSignal.EndlessMap, ring, true);
        var start = Correlation(_startTemplate, frame.Gray(.05, .07, .90, .24));
        if (start >= .82)
        {
            var life = HasLifeIndicator(frame);
            return new(CourseSignal.Start, start, life);
        }
        var restartButton = frame.Gray(.657, .590, .315, .092);
        var restart = Math.Max(Correlation(_restartTemplate, restartButton), Correlation(_videoRestart, restartButton));
        var exitButton = frame.Gray(.657, .718, .315, .092);
        var exit = Math.Max(Correlation(_exitTemplate, exitButton), Correlation(_exitCaptureTemplate, exitButton));
        if (restart >= .70 && frame.RedSelectionRatio(.66, .60, .30, .07) > .5)
            return new(CourseSignal.Restart, restart, false);
        if (exit >= .75 && frame.RedSelectionRatio(.66, .73, .30, .07) > .5)
            return new(CourseSignal.Exit, exit, false);
        var clear = Correlation(_clearTemplate, frame.Gray(.245, .43, .52, .15));
        if (clear >= .82) return new(CourseSignal.Clear, clear, false);
        var pause = Correlation(_pauseHeader, frame.Gray(.70, .035, .24, .08));
        if (pause >= .86) return new(CourseSignal.PauseMenu, pause, false);
        var header = Correlation(_pauseLeft, frame.Gray(.707, .034, .103, .074, 96, 36));
        if (header >= .90) return new(CourseSignal.PauseMenu, header, false);
        var gray = frame.Gray(0, 0, 1, 1, 80, 45);
        var mean = gray.Average(x => (double)x);
        var variance = gray.Average(x => Math.Pow(x - mean, 2));
        return new(mean < 8 || variance < 16 ? CourseSignal.Unknown : CourseSignal.Playing,
            Math.Max(start, Math.Max(clear, Math.Max(exit, restart))), false);
    }
    // Search only the central start-card life display. A tight glyph template is
    // independent of translation/scale; require a tall numeral to its right so
    // a cross alone (or a character's bright pixels) is not sufficient evidence.
    private sealed record Glyph(int Left, int Top, int Right, int Bottom, int Area)
    {
        public int Width => Right - Left + 1;
        public int Height => Bottom - Top + 1;
    }
    private static List<Glyph> WhiteComponents(byte[] gray, int width, int height, out double threshold)
    {
        var result = new List<Glyph>();
        var peak = gray.Max();
        threshold = peak * .60;
        if (peak < 20) return result;
        var visited = new bool[gray.Length];
        var queue = new Queue<int>();
        for (var origin = 0; origin < gray.Length; origin++)
        {
            if (visited[origin] || gray[origin] <= threshold) continue;
            var left = origin % width;
            var right = left;
            var top = origin / width;
            var bottom = top;
            var area = 0;
            queue.Enqueue(origin);
            visited[origin] = true;
            while (queue.Count > 0)
            {
                var pixel = queue.Dequeue();
                var x = pixel % width;
                var y = pixel / width;
                area++;
                left = Math.Min(left, x);
                right = Math.Max(right, x);
                bottom = Math.Max(bottom, y);
                // The first pixel in raster order is on the top row of this component.
                for (var ny = Math.Max(0, y - 1); ny <= Math.Min(height - 1, y + 1); ny++)
                for (var nx = Math.Max(0, x - 1); nx <= Math.Min(width - 1, x + 1); nx++)
                {
                    var next = ny * width + nx;
                    if (visited[next] || gray[next] <= threshold) continue;
                    visited[next] = true;
                    queue.Enqueue(next);
                }
            }
            if (area >= 4) result.Add(new(left, top, right, bottom, area));
        }
        return result;
    }
    private static byte[] NormalizeGlyph(byte[] gray, int width, Glyph glyph, double threshold)
    {
        var result = new byte[24 * 24];
        for (var y = 0; y < 24; y++) for (var x = 0; x < 24; x++)
        {
            var sx = glyph.Left + Math.Min(glyph.Width - 1, (int)((x + .5) * glyph.Width / 24));
            var sy = glyph.Top + Math.Min(glyph.Height - 1, (int)((y + .5) * glyph.Height / 24));
            result[y * 24 + x] = gray[sy * width + sx] > threshold ? (byte)255 : (byte)0;
        }
        return result;
    }
    private bool HasLifeIndicator(GameFrame frame)
    {
        // Includes digit alignment changes and moderate capture/layout offsets.
        const int width = 400, height = 240;
        var gray = frame.Gray(.40, .44, .34, .34, width, height);
        var components = WhiteComponents(gray, width, height, out var threshold);
        foreach (var cross in components)
        {
            if (cross.Width < 6 || cross.Height < 6 || cross.Width > 48 || cross.Height > 48 ||
                cross.Width < cross.Height * .65 || cross.Width > cross.Height * 1.5) continue;
            if (Correlation(_livesTemplate, NormalizeGlyph(gray, width, cross, threshold)) < .72) continue;
            if (components.Any(digit => digit.Left > cross.Right && digit.Left - cross.Right < cross.Width * 5 &&
                digit.Height >= cross.Height * 1.7 && digit.Height <= cross.Height * 6 &&
                digit.Width >= 3 && digit.Width <= digit.Height * 1.5 &&
                digit.Top < cross.Top && digit.Bottom >= cross.Bottom - cross.Height * .5 &&
                digit.Bottom <= cross.Bottom + cross.Height * 2)) return true;
        }
        return false;
    }
    public async Task<int?> ReadEndlessClearsAsync(GameFrame frame, CourseConnectionSettings settings, CancellationToken token)
    {
        // Only the digits to the right of the upper-left circle, never lives or high score.
        var compact = IsEndlessLobby(frame);
        var text = compact ? await OcrAsync(frame, settings, .240, .245, .12, .06, true, token, digits: true)
            : await OcrAsync(frame, settings, .208, .045, .125, .096, true, token, digits: true);
        return Regex.IsMatch(text, @"^\d{1,6}$") && int.TryParse(text, out var value) ? value : null;
    }
    // The code and fixed game digits work without a separate text engine.
    // Preserve command names on PATH as well as absolute Tesseract paths.
    internal static bool HasTextReader(CourseConnectionSettings settings) =>
        PaddleReader.Installed || (!string.IsNullOrWhiteSpace(settings.TesseractPath) &&
        (!Path.IsPathRooted(settings.TesseractPath) || File.Exists(settings.TesseractPath)));

    public async Task<CourseInfo> ReadCourseAsync(GameFrame frame, bool endless,
        CourseConnectionSettings settings, CancellationToken token, string? earlyCode = null)
    {
        var course = await ReadIdentityAsync(frame, endless, settings, token, earlyCode);
        if (!settings.UseWizul && !HasTextReader(settings)) return course;
        var names = await new CourseNameReader().ReadAsync(course.Code, frame, settings, token);
        return course with { Title = names.Title, Creator = names.Creator };
    }

    internal static async Task<CourseInfo> ReadIdentityAsync(GameFrame frame, bool endless,
        CourseConnectionSettings settings, CancellationToken token, string? earlyCode = null)
    {
        token.ThrowIfCancellationRequested();
        var code = HudDeathDetector.ReadCode(frame);
        if (code.Length == 0 && !string.IsNullOrEmpty(earlyCode) && HudDeathDetector.ValidCode(earlyCode))
            code = ParseCode(earlyCode);
        int? lives = endless ? ReadLives(frame) : null;
        if (!HasTextReader(settings))
        {
            if (code.Length == 0)
                throw new InvalidOperationException("맵 코드를 읽지 못했습니다. 캡처 화면과 글자 인식 설정을 확인하세요.");
            return new(code, "", "", endless ? "어마챌" : "일반", lives);
        }
        if (code.Length == 0)
        {
            var original = await OcrAsync(frame, settings, .06, .235, .28, .06, true, token);
            var enlarged = await OcrAsync(frame, settings, .06, .235, .28, .06, true, token, scale: 2);
            var contrast = await OcrAsync(frame, settings, .055, .228, .29, .074, true, token,
                enhanceText: true);
            code = ConfirmCode(original, enlarged, contrast);
            if (!HudDeathDetector.ValidCode(code))
                throw new InvalidOperationException("맵 코드를 읽지 못해 다시 확인하고 있습니다.");
        }
        return new(code, "", "", endless ? "어마챌" : "일반", lives);
    }

    internal static async Task<(string Title, string Creator)> ReadNamesAsync(GameFrame frame,
        CourseConnectionSettings settings, CancellationToken token)
    {
        // All title lines above the divider. The name ends BEFORE the flag (.835)
        // and avatar; its left edge varies with name length.
        var title = await OcrAsync(TitleTextFrame(frame), settings, .055, .088, .89, .133, false, token, pageSegmentation: "6", enhanceText: true);
        title = Regex.Replace(title, @"\s*\r?\n\s*", " ").Trim();
        var creator = await OcrAsync(frame, settings, .50, .242, .332, .055, false, token, enhanceText: true);
        return (title, creator);
    }
    public static int? ReadLives(GameFrame frame) => EndlessMapReader.ReadCardLives(frame);

    public static string ParseCode(string text)
    {
        var clean = Regex.Replace(text.ToUpperInvariant(), @"[\s\-‐‑‒–—−]", "");
        return Regex.IsMatch(clean, @"\A[A-HJ-NP-Y0-9]{9}\z") ? clean[..3] + "-" + clean[3..6] + "-" + clean[6..] : "";
    }
    internal static string ConfirmCode(string original, string enlarged, string contrast) =>
        new[] { original, enlarged, contrast }.Select(ParseCode)
            .Where(code => code.Length > 0).GroupBy(code => code)
            .FirstOrDefault(group => group.Count() >= 2)?.Key ?? "";

    private static async Task<string> OcrAsync(GameFrame frame, CourseConnectionSettings settings,
        double x, double y, double w, double h, bool code, CancellationToken token, bool digits = false, string pageSegmentation = "7", bool enhanceText = false, int scale = 1)
    {
        var temp = Path.Combine(Path.GetTempPath(), "smm2-course-" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            if (enhanceText) frame.SaveTextCrop(temp, x, y, w, h);
            else frame.SaveCrop(temp, x, y, w, h, scale);
            var languages = settings.Languages.Split(new[] { '+', ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(x => x.Equals("jpn", StringComparison.OrdinalIgnoreCase) ? "jpn" : x).Distinct().ToList();
            // Japanese first prevents a Latin/Korean-first model from interpreting kana as Latin glyphs.
            if (languages.Remove("jpn")) languages.Insert(0, "jpn");
            if (PaddleReader.Installed)
            {
                var supported = languages.Where(x => x is "eng" or "jpn" or "kor").ToArray();
                var text = await PaddleReader.ReadAsync(temp, code ? ["eng"] :
                    supported.Length > 0 ? supported : ["jpn", "kor"], token);
                return digits ? Regex.Replace(text, @"[^0-9]", "") : text.Trim();
            }
            var info = new ProcessStartInfo(settings.TesseractPath)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
                StandardErrorEncoding = System.Text.Encoding.UTF8
            };
            var language = code ? "eng" : string.Join("+", languages);
            foreach (var arg in new[] { temp, "stdout", "-l", language, "--psm", pageSegmentation })
                info.ArgumentList.Add(arg);
            if (code)
            {
                info.ArgumentList.Add("-c");
                info.ArgumentList.Add(digits
                    ? "tessedit_char_whitelist=0123456789"
                    : "tessedit_char_whitelist=ABCDEFGHJKLMNPQRSTUVWXY0123456789-");
            }

            using var process = Process.Start(info) ?? throw new IOException("Tesseract를 시작하지 못했습니다.");
            var stdout = process.StandardOutput.ReadToEndAsync(token);
            var stderr = process.StandardError.ReadToEndAsync(token);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch
            {
                if (!process.HasExited) process.Kill(true);
                throw;
            }
            var output = (await stdout).Trim();
            var error = await stderr;
            if (process.ExitCode != 0) throw new IOException("OCR 언어 모델과 경로를 확인하세요. " + error);
            return output;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
