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
    private readonly GameFrame _start = Reference("course-start.png");
    private readonly GameFrame _clear = Reference("course-clear.png");
    private readonly GameFrame _menu = Reference("pause-menu.png");
    private readonly byte[] _startTemplate, _clearTemplate, _exitTemplate, _exitCaptureTemplate, _restartTemplate, _livesTemplate;
    private readonly byte[] _scoreRing, _mapLifeCross;
    public CourseVision()
    {
        _startTemplate = _start.Gray(.05, .07, .90, .24);
        _clearTemplate = _clear.Gray(.245, .43, .52, .15);
        _exitTemplate = _menu.Gray(.657, .718, .315, .092);
        // Keep the fixed capture-source ROI. The older reference is a separately
        // cropped stream screenshot; retain both verified button appearances.
        _exitCaptureTemplate = Reference("pause-menu-exit-20260922.png").Gray(.657, .718, .315, .092);
        _restartTemplate = _menu.Gray(.657, .590, .315, .092).Select(x => (byte)(255 - x)).ToArray();
        var cross = _start.Gray(.501, .622, .023, .042, 40, 40);
        _livesTemplate = NormalizeGlyph(cross, 40, WhiteComponents(cross, 40, 40).MaxBy(x => x.Area)!);
        var map = Reference("endless-map.jpeg");
        _scoreRing = map.Gray(.166, .062, .039, .071, 32, 32);
        _mapLifeCross = map.Gray(.074, .079, .022, .040, 24, 24);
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
        var ma = a.Average(x => (double)x); var mb = b.Average(x => (double)x);
        double va = 0, vb = 0, cov = 0;
        for (var i = 0; i < a.Length; i++) { var da = a[i] - ma; var db = b[i] - mb; va += da * da; vb += db * db; cov += da * db; }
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
    private static List<Glyph> WhiteComponents(byte[] gray, int width, int height)
    {
        var result = new List<Glyph>();
        var peak = gray.Max(); if (peak < 20) return result;
        var visited = new bool[gray.Length];
        var queue = new Queue<int>();
        for (var origin = 0; origin < gray.Length; origin++)
        {
            if (visited[origin] || gray[origin] <= peak * .60) continue;
            var left = origin % width; var right = left; var top = origin / width; var bottom = top; var area = 0;
            queue.Enqueue(origin); visited[origin] = true;
            while (queue.Count > 0)
            {
                var pixel = queue.Dequeue(); var x = pixel % width; var y = pixel / width; area++;
                left = Math.Min(left, x); right = Math.Max(right, x); top = Math.Min(top, y); bottom = Math.Max(bottom, y);
                for (var dy = -1; dy <= 1; dy++) for (var dx = -1; dx <= 1; dx++)
                {
                    var nx = x + dx; var ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                    var next = ny * width + nx;
                    if (visited[next] || gray[next] <= peak * .60) continue;
                    visited[next] = true; queue.Enqueue(next);
                }
            }
            if (area >= 4) result.Add(new(left, top, right, bottom, area));
        }
        return result;
    }
    private static byte[] NormalizeGlyph(byte[] gray, int width, Glyph glyph)
    {
        var result = new byte[24 * 24]; var peak = gray.Max();
        for (var y = 0; y < 24; y++) for (var x = 0; x < 24; x++)
        {
            var sx = glyph.Left + Math.Min(glyph.Width - 1, (int)((x + .5) * glyph.Width / 24));
            var sy = glyph.Top + Math.Min(glyph.Height - 1, (int)((y + .5) * glyph.Height / 24));
            result[y * 24 + x] = gray[sy * width + sx] > peak * .60 ? (byte)255 : (byte)0;
        }
        return result;
    }
    private bool HasLifeIndicator(GameFrame frame)
    {
        // Includes digit alignment changes and moderate capture/layout offsets.
        const int width = 400, height = 240;
        var gray = frame.Gray(.40, .44, .34, .34, width, height);
        var components = WhiteComponents(gray, width, height);
        foreach (var cross in components)
        {
            if (cross.Width < 6 || cross.Height < 6 || cross.Width > 48 || cross.Height > 48 ||
                cross.Width < cross.Height * .65 || cross.Width > cross.Height * 1.5) continue;
            if (Correlation(_livesTemplate, NormalizeGlyph(gray, width, cross)) < .72) continue;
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
    public async Task<CourseInfo> ReadCourseAsync(GameFrame frame, bool endless, CourseConnectionSettings settings, CancellationToken token)
    {
        var original = await OcrAsync(frame, settings, .06, .235, .28, .06, true, token);
        var enlarged = await OcrAsync(frame, settings, .06, .235, .28, .06, true, token, scale: 2);
        var contrast = await OcrAsync(frame, settings, .055, .228, .29, .074, true, token,
            enhanceText: true);
        var code = ConfirmCode(original, enlarged, contrast);
        if (code.Length == 0) throw new InvalidOperationException("맵 코드 미확정: 인식 결과가 두 번 일치하지 않았습니다.");
        // All title lines above the divider. The name ends BEFORE the flag (.835)
        // and avatar; its left edge varies with name length.
        var title = await OcrAsync(TitleTextFrame(frame), settings, .055, .088, .89, .133, false, token, pageSegmentation: "6", enhanceText: true);
        title = Regex.Replace(title, @"\s*\r?\n\s*", " ").Trim();
        var creator = await OcrAsync(frame, settings, .50, .242, .332, .055, false, token, enhanceText: true);
        int? lives = endless ? ReadLives(frame) : null;
        if (endless && lives is null)
        {
            var text = await OcrAsync(frame, settings, .530, .54, .17, .15, true, token, digits: true);
            if (int.TryParse(Regex.Replace(text, @"\D", ""), out var value) && value <= 999) lives = value;
        }
        return new(code, title, creator, endless ? "어마챌" : "일반", lives);
    }
    // The game uses block digits; recognize their seven stroke positions before OCR.
    // No specific life count is hardcoded, and ambiguous glyphs remain unknown.
    public static int? ReadLives(GameFrame frame)
    {
        const int width = 180, height = 100;
        var gray = frame.Gray(.532, .54, .17, .15, width, height);
        var peak = gray.Max(); if (peak < 20) return null;
        bool White(int x, int y) => gray[y * width + x] > peak * .65;
        var groups = new List<(int Start, int End)>(); int? begin = null;
        for (var x = 0; x <= width; x++)
        {
            var occupied = x < width && Enumerable.Range(0, height).Count(y => White(x, y)) >= 3;
            if (occupied && begin is null) begin = x;
            if (!occupied && begin.HasValue) { if (x - begin.Value >= 3) groups.Add((begin.Value, x - 1)); begin = null; }
        }
        if (groups.Count is < 1 or > 3) return null;
        var patterns = new[] { 0b1110111, 0b0010010, 0b1011101, 0b1011011, 0b0111010, 0b1101011, 0b1101111, 0b1010010, 0b1111111, 0b1111011 };
        var number = 0;
        foreach (var group in groups)
        {
            var rows = Enumerable.Range(0, height).Where(y => Enumerable.Range(group.Start, group.End - group.Start + 1).Any(x => White(x, y))).ToArray();
            if (rows.Length == 0) return null;
            var top = rows[0]; var h = rows[^1] - top + 1; var w = group.End - group.Start + 1;
            if (h < 25) return null;
            var bits = 0;
            foreach (var (cx, cy) in new[] { (.5,.08), (.15,.27), (.85,.27), (.5,.50), (.15,.73), (.85,.73), (.5,.92) })
            {
                var count = 0; var total = 0;
                for (var dy = -2; dy <= 2; dy++) for (var dx = -2; dx <= 2; dx++)
                {
                    var x = Math.Clamp(group.Start + (int)(cx * (w - 1)) + dx, group.Start, group.End);
                    var y = Math.Clamp(top + (int)(cy * (h - 1)) + dy, top, rows[^1]);
                    if (White(x, y)) count++; total++;
                }
                bits = (bits << 1) | (count > total * .45 ? 1 : 0);
            }
            var digit = w < h * .35 ? 1 : Array.IndexOf(patterns, bits);
            if (digit < 0) return null;
            number = number * 10 + digit;
        }
        return number;
    }
    public static async Task<int?> ReadClockAsync(GameFrame frame, CourseConnectionSettings settings, CancellationToken token)
    {
        // Isolate the three white HUD digits immediately to the right of the clock icon.
        const int width = 240, height = 88, padding = 12;
        var stride = width + 2 * padding;
        var pixels = new byte[stride * (height + 2 * padding) * 4];
        Array.Fill(pixels, (byte)255);
        int ink = 0;
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var sx = (int)((.9 + .0625 * x / width) * frame.Width);
            var sy = (int)((.0463 + .04074 * y / height) * frame.Height);
            var src = (sy * frame.Width + sx) * 4;
            var min = Math.Min(frame.Pixels[src], Math.Min(frame.Pixels[src+1], frame.Pixels[src+2]));
            var max = Math.Max(frame.Pixels[src], Math.Max(frame.Pixels[src+1], frame.Pixels[src+2]));
            if (min < 205 || max - min > 45) continue;
            var dst = ((y + padding) * stride + x + padding) * 4;
            pixels[dst] = pixels[dst+1] = pixels[dst+2] = 0;
            ink++;
        }
        if (ink < width * height / 25 || ink > width * height / 2) return null;
        var crop = new GameFrame(stride, height + 2 * padding, pixels);
        var text = await OcrAsync(crop, settings, 0, 0, 1, 1, true, token, digits: true);
        return text.Length is >= 1 and <= 3 && int.TryParse(text, out var value) && value <= 500 ? value : null;
    }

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
            var info = new ProcessStartInfo(settings.TesseractPath) { UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8, StandardErrorEncoding = System.Text.Encoding.UTF8 };
            foreach (var arg in new[] { temp, "stdout", "-l", code ? "eng" : string.Join("+", languages), "--psm", pageSegmentation }) info.ArgumentList.Add(arg);
            if (code) { info.ArgumentList.Add("-c"); info.ArgumentList.Add(digits ? "tessedit_char_whitelist=0123456789" : "tessedit_char_whitelist=ABCDEFGHJKLMNPQRSTUVWXY0123456789-"); }
            using var process = Process.Start(info) ?? throw new IOException("Tesseract를 시작하지 못했습니다.");
            var stdout = process.StandardOutput.ReadToEndAsync(token); var stderr = process.StandardError.ReadToEndAsync(token);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token); timeout.CancelAfter(TimeSpan.FromSeconds(5));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch { if (!process.HasExited) process.Kill(true); throw; }
            var output = (await stdout).Trim(); var error = await stderr;
            if (process.ExitCode != 0) throw new IOException("OCR 언어 모델/경로 확인: " + error);
            return output;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
