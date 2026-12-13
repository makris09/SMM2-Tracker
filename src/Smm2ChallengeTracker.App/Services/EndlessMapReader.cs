using System.Buffers;
using System.Numerics;

namespace Smm2ChallengeTracker.App.Services;

// The big result animates into the smaller counter. A moving, incomplete number
// must not be interpreted as the shorter prefix, or as a second clear.
internal readonly record struct MapDigits(bool Visible, int? Center, int? Corner);

internal static class EndlessMapReader
{
    private readonly record struct Box(int Id, int X, int Y, int Width, int Height, int Area)
    {
        public int Right => X + Width;
        public int Mid => Y + Height / 2;
    }

    public static MapDigits Read(GameFrame frame)
    {
        // A full purple field reaching the left or bottom edge distinguishes
        // the route from a smaller preview in a lobby and from a purple level.
        if (!PurpleArea(frame, 20, 120, 1550, 1020, .35) ||
            !(PurpleArea(frame, 10, 180, 150, 920, .80) || PurpleArea(frame, 210, 1010, 1410, 1070, .80)))
            return default;
        return new(true, ReadNumber(frame, Center), ReadNumber(frame, Corner));
    }

    private static bool PurpleArea(GameFrame frame, int x0, int y0, int x1, int y1, double minimum)
    {
        var hits = 0;
        var p = frame.Pixels;
        for (int y = y0 + 5; y < y1; y += 10)
        for (int x = x0 + 5; x < x1; x += 10)
        {
            var i = frame.PixelOffset(x, y);
            int b = p[i], g = p[i + 1], r = p[i + 2];
            if (b - r > 30 && r - g > 9 && b > 90 && b - g > 56 && r is >= 59 and <= 149 && g is > 20 and < 105)
                hits++;
        }
        return hits >= minimum * ((x1 - x0) / 10) * ((y1 - y0) / 10);
    }

    // The title card, route and lobby draw the same digits at three scales.
    // Anchor to the multiplication sign, then read complete glyphs in order.
    private readonly record struct LivesRegion(
        int X, int Y, int Width, int Height, int DigitHeight, int Line, int CrossX, int CrossY, int CrossSize);

    private static readonly LivesRegion Card = new(
        X: 945, Y: 560, Width: 410, Height: 200, DigitHeight: 122, Line: 102, CrossX: 35, CrossY: 122, CrossSize: 33);
    private static readonly LivesRegion Lobby = new(
        X: 260, Y: 235, Width: 140, Height: 100, DigitHeight: 41, Line: 57, CrossX: 31, CrossY: 60, CrossSize: 22);
    private static readonly LivesRegion Map = new(
        X: 130, Y: 62, Width: 186, Height: 96, DigitHeight: 59, Line: 42, CrossX: 35, CrossY: 47, CrossSize: 32);

    public static int? ReadCardLives(GameFrame frame) => ReadLives(frame, Card);

    public static int? ReadMapLives(GameFrame frame, bool lobby) => ReadLives(frame, lobby ? Lobby : Map);

    private static int? ReadLives(GameFrame frame, LivesRegion region)
    {
        var (x, y, width, height, digitHeight, line, crossX, crossY, crossSize) = region;
        var labels = ArrayPool<int>.Shared.Rent(width * height);
        var queue = ArrayPool<int>.Shared.Rent(width * height);
        try
        {
            MarkWhite(frame, x, y, width, height, labels);
            var parts = Components(labels, queue, width, height);
            var cross = parts.FirstOrDefault(b =>
                Math.Abs(b.X + b.Width / 2 - crossX) <= crossSize * .35 &&
                Math.Abs(b.Mid - crossY) <= crossSize * .45 &&
                Math.Abs(b.Width - crossSize) <= crossSize * .22 &&
                Math.Abs(b.Height - crossSize) <= crossSize * .22);
            if (cross.Area == 0) return null;

            int value = 0;
            int count = 0;
            int end = cross.Right;
            foreach (var box in parts.OrderBy(b => b.X))
            {
                if (box.X < cross.Right || box.Height < digitHeight * .2) continue;
                var gap = box.X - end;
                if (Math.Abs(box.Height - digitHeight) > digitHeight * .10 ||
                    Math.Abs(box.Mid - line) > digitHeight * .14 ||
                    gap < digitHeight * .04 || gap > digitHeight * .59 ||
                    count >= 3 || (count > 0 && value == 0))
                    return null;
                int digit = Match(labels, width, box);
                if (digit < 0) return null;
                value = value * 10 + digit;
                count++;
                end = box.Right;
            }
            return count == 0 ? null : value;
        }
        finally
        {
            ArrayPool<int>.Shared.Return(labels);
            ArrayPool<int>.Shared.Return(queue);
        }
    }

    private static void MarkWhite(GameFrame frame, int sx, int sy, int width, int height, int[] labels)
    {
        var pixels = frame.Pixels;
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int i = frame.PixelOffset(sx + x, sy + y);
            labels[y * width + x] = pixels[i] >= 185 && pixels[i + 1] >= 185 && pixels[i + 2] >= 185 ? 1 : 0;
        }
    }

    private readonly record struct ScoreRegion(
        int X, int Y, int Width, int Height, int DigitHeight, int Line, int RingDiameter, int MinRingX, int MaxRingX, bool Centered);

    private static readonly ScoreRegion Center = new(
        X: 520, Y: 135, Width: 880, Height: 180, DigitHeight: 100, Line: 98,
        RingDiameter: 98, MinRingX: 70, MaxRingX: 395, Centered: true);
    private static readonly ScoreRegion Corner = new(
        X: 300, Y: 58, Width: 500, Height: 100, DigitHeight: 59, Line: 47,
        RingDiameter: 70, MinRingX: 12, MaxRingX: 43, Centered: false);

    private static int? ReadNumber(GameFrame frame, ScoreRegion region)
    {
        var (sx, sy, width, height, size, line, diameter, minRingX, maxRingX, centered) = region;
        var pixels = frame.Pixels;
        var labels = ArrayPool<int>.Shared.Rent(width * height);
        var queue = ArrayPool<int>.Shared.Rent(width * height);
        try
        {
            MarkWhite(frame, sx, sy, width, height, labels);
            var parts = Components(labels, queue, width, height);
            Box? ring = null;
            foreach (var box in parts)
            {
                if (Math.Abs(box.Mid - line) > size * .105 ||
                    Math.Abs(box.Height - diameter) >= diameter * .07 || Math.Abs(box.Width - diameter) >= diameter * .085 ||
                    box.Area < .14 * box.Width * box.Height || box.Area > .67 * box.Width * box.Height) continue;
                int i = frame.PixelOffset(sx + box.X + box.Width / 2, sy + box.Mid);
                int b = pixels[i], g = pixels[i + 1], r = pixels[i + 2];
                if (b <= 160 || g <= 130 || b - r <= 80 || g - r <= 45) continue;
                if (ring.HasValue) return null;
                ring = box;
            }
            if (ring is not { } marker || marker.X < minRingX || marker.X > maxRingX)
                return null;
            var pos = marker.Right;
            int value = 0, count = 0;
            foreach (var box in parts.OrderBy(b => b.X))
            {
                if (box.X < marker.Right || box.Height < .92 * size || box.Height > 1.065 * size ||
                    box.Width < .235 * size || box.Width > .81 * size || Math.Abs(box.Mid - line) > size * .08 ||
                    box.Area < .19 * box.Width * box.Height) continue;
                if (box.X - pos < .04 * size || box.X - pos > .63 * size || ++count > 6 || (count > 1 && value == 0))
                    return null;
                var digit = Match(labels, width, box);
                if (digit < 0) return null;
                value = value * 10 + digit;
                pos = box.Right;
            }
            if (count == 0 || (centered && Math.Abs((marker.X + pos) / 2 - width / 2) > 23)) return null;

            // Check both leftover white pixels and the space the next digit
            // would occupy. A black rectangle can hide the entire units digit.
            var tail = (int)Math.Round(.84 * size);
            if (pos + 3 + tail > width) return null;
            int ink = 0, background = 0;
            for (int y = 0; y < height; y++)
            for (int x = pos + 2; x < width; x++)
                if (labels[y * width + x] != 0 && ++ink > .035 * size * size) return null;
            for (int y = line - size / 3; y < line + size / 3; y++)
            for (int x = pos + 3; x < pos + 3 + tail; x++)
            {
                int i = frame.PixelOffset(sx + x, sy + y);
                int b = pixels[i], g = pixels[i + 1], r = pixels[i + 2];
                if (b - r > 25 && r - g > 5 && b > 60 && b - g > 45 && r < 181 && g < 126) background++;
            }
            return background >= .8 * tail * 2 * (size / 3) ? value : null;
        }
        finally
        {
            ArrayPool<int>.Shared.Return(labels);
            ArrayPool<int>.Shared.Return(queue);
        }
    }

    private static List<Box> Components(int[] labels, int[] queue, int width, int height)
    {
        var parts = new List<Box>();
        var id = 1;
        for (int index = 0; index < width * height; index++)
        {
            if (labels[index] != 1) continue;
            int left = index % width, right = left, top = index / width, bottom = top;
            labels[index] = ++id;
            queue[0] = index;
            int tail = 1;
            for (int head = 0; head < tail; head++)
            {
                int x = queue[head] % width, y = queue[head] / width;
                // Raster order guarantees the first pixel is already on the top row.
                left = Math.Min(left, x);
                right = Math.Max(right, x);
                bottom = Math.Max(bottom, y);
                for (int yy = Math.Max(0, y - 1); yy <= Math.Min(height - 1, y + 1); yy++)
                for (int xx = Math.Max(0, x - 1); xx <= Math.Min(width - 1, x + 1); xx++)
                {
                    int next = yy * width + xx;
                    if (labels[next] != 1) continue;
                    labels[next] = id;
                    queue[tail++] = next;
                }
            }
            if (tail >= 70) parts.Add(new(id, left, top, right - left + 1, bottom - top + 1, tail));
        }
        return parts;
    }

    private static int Match(int[] labels, int width, Box box)
    {
        Span<uint> shape = stackalloc uint[24];
        for (int y = 0; y < shape.Length; y++)
        {
            int line = (box.Y + (2 * y + 1) * box.Height / 48) * width;
            uint bits = 0;
            for (int x = 0; x < 16; x++)
            {
                int index = line + box.X + (2 * x + 1) * box.Width / 32;
                bits = (bits << 1) | (labels[index] == box.Id ? 1u : 0u);
            }
            shape[y] = bits;
        }
        double best = 1, next = 1;
        var digit = -1;
        for (int d = 0; d < Digits.Length; d++)
        {
            var diff = 0;
            for (int y = 0; y < shape.Length; y++)
                diff += BitOperations.PopCount(shape[y] ^ Digits[d][y]);
            double distance = diff / 384.0 + Math.Abs(box.Width / (double)box.Height - Ratios[d]) * .25;
            if (distance < best) { next = best; best = distance; digit = d; }
            else if (distance < next) next = distance;
        }
        return best <= .095 && next - best >= .040 ? digit : -1;
    }

    // White connected components, normalized to 16 x 24. High bit = left.
    // Width/height distinguishes narrow glyphs even after normalizing.
    private static readonly double[] Ratios = [0.71, 0.33, 0.66, 0.66, 0.66, 0.58, 0.66, 0.58, 0.66, 0.66];
    private static readonly ushort[][] Digits =
    [
        // 0
        [
            0x1ff8, 0x3ffc, 0x7ffe, 0xfffe, 0xf81f, 0xf00f, 0xf00f, 0xf00f,
            0xf00f, 0xf00f, 0xf00f, 0xf00f, 0xf00f, 0xf00f, 0xf00f, 0xf00f,
            0xf00f, 0xf00f, 0xf01f, 0xf81f, 0xfffe, 0x7ffc, 0x3ffc, 0x1ff8
        ],
        // 1
        [
            0xffff, 0xffff, 0xffff, 0xffff, 0x00ff, 0x00ff, 0x00ff, 0x00ff,
            0x00ff, 0x00ff, 0x00ff, 0x00ff, 0x00ff, 0x00ff, 0x00ff, 0x00ff,
            0x00ff, 0x00ff, 0x00ff, 0x00ff, 0x00ff, 0x00ff, 0x00ff, 0x00ff
        ],
        // 2
        [
            0x1ff8, 0x3ffc, 0x7ffe, 0xffff, 0xfc3f, 0xf81f, 0x000f, 0x000f,
            0x000f, 0x001f, 0x0fff, 0x1ffe, 0x7ffc, 0xfff8, 0xfc00, 0xf800,
            0xf000, 0xf000, 0xf000, 0xf000, 0xffff, 0xffff, 0xffff, 0xffff
        ],
        // 3
        [
            0x1ff8, 0x3ffc, 0x7ffe, 0xffff, 0xfc3f, 0xf81f, 0x000f, 0x000f,
            0x000f, 0x001f, 0x03ff, 0x03fe, 0x03fe, 0x03ff, 0x003f, 0x001f,
            0x000f, 0x000f, 0xf81f, 0xfc3f, 0xffff, 0x7ffe, 0x3ffc, 0x1ff8
        ],
        // 4
        [
            0x007c, 0x00fc, 0x00fc, 0x01fc, 0x03fc, 0x07fc, 0x1fbc, 0x3f3c,
            0x7f3c, 0xfe3c, 0xfc3c, 0xf83c, 0xf03c, 0xf03c, 0xf03c, 0xf03c,
            0xffff, 0xffff, 0xffff, 0xffff, 0x003c, 0x003c, 0x003c, 0x003c
        ],
        // 5
        [
            0xffff, 0xffff, 0xffff, 0xffff, 0xf800, 0xf800, 0xf800, 0xf800,
            0xf800, 0xf800, 0xfff0, 0xfff8, 0x7ffc, 0x3ffe, 0x003f, 0x001f,
            0x001f, 0x001f, 0x001f, 0x003f, 0xfffe, 0xfffc, 0xfff8, 0xfff0
        ],
        // 6
        [
            0x1ffc, 0x3ffc, 0x7ffc, 0xfffc, 0xfc00, 0xf800, 0xf000, 0xf000,
            0xf000, 0xf000, 0xfff0, 0xfff8, 0xfffe, 0xffff, 0xf03f, 0xf01f,
            0xf00f, 0xf00f, 0xf81f, 0xfc3f, 0xffff, 0x7ffe, 0x3ffc, 0x1ff8
        ],
        // 7
        [
            0xffff, 0xffff, 0xffff, 0xffff, 0x001f, 0x001f, 0x001f, 0x001f,
            0x001f, 0x001f, 0x001f, 0x003f, 0x007e, 0x01fc, 0x03f8, 0x07f0,
            0x0fe0, 0x1fc0, 0x3f80, 0x7e00, 0xfc00, 0xf800, 0xf000, 0xe000
        ],
        // 8
        [
            0x1ff8, 0x3ffc, 0x7ffe, 0xffff, 0xfc3f, 0xf81f, 0xf00f, 0xf00f,
            0xf00f, 0xf81f, 0xffff, 0x7ffe, 0x7ffe, 0xffff, 0xfc3f, 0xf81f,
            0xf00f, 0xf00f, 0xf81f, 0xfc3f, 0xffff, 0x7ffe, 0x3ffc, 0x1ff8
        ],
        // 9
        [
            0x1ff8, 0x3ffc, 0x7ffe, 0xffff, 0xfc3f, 0xf81f, 0xf00f, 0xf00f,
            0xf00f, 0xf81f, 0xffff, 0x7fff, 0x3fff, 0x1fff, 0x000f, 0x000f,
            0x000f, 0x000f, 0xf81f, 0xfc3f, 0xffff, 0x7ffe, 0x3ffc, 0x1ff8
        ],
    ];
}
