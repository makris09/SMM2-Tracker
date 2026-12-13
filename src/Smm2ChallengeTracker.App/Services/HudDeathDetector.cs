using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Smm2ChallengeTracker.App.Services;

// Values match dc::Kind in the native detector.
internal enum HudTransitionKind { Menu, CourseStart, Restart, Move, CourseEnd }
internal readonly record struct HudTransition(DateTimeOffset At, HudTransitionKind Kind);

internal sealed class HudDeathDetector : IDisposable
{
    internal const string LibraryName = "smm2-death-detector.dll";
    private IntPtr _handle;
    public bool IsDark { get; private set; }

    public HudDeathDetector(int intervalMs)
    {
        if (!File.Exists(Path.Combine(AppContext.BaseDirectory, LibraryName)))
            throw new FileNotFoundException($"사망 감지기 파일이 없습니다. {LibraryName}");
        _handle = Create(intervalMs);
        if (_handle == IntPtr.Zero) throw new InvalidOperationException("사망 감지기를 시작하지 못했습니다.");
    }

    public IReadOnlyList<DateTimeOffset> Observe(GameFrame frame, DateTimeOffset at) =>
        ObserveTransitions(frame, at).Where(t => t.Kind == HudTransitionKind.Restart).Select(t => t.At).ToArray();

    public IReadOnlyList<HudTransition> ObserveTransitions(GameFrame frame, DateTimeOffset at)
    {
        ObjectDisposedException.ThrowIf(_handle == IntPtr.Zero, this);
        var pixels = CapturePixels(frame);
        var result = Push(_handle, pixels, at.UtcTicks);
        if (result == 0) throw new InvalidOperationException("사망 감지 프레임을 처리하지 못했습니다.");
        IsDark = result == 2;
        var transitions = new List<HudTransition>();
        while (true)
        {
            var ticks = TakeTransition(_handle, out var kind);
            if (ticks == 0) return transitions;
            transitions.Add(new(new DateTimeOffset(ticks, TimeSpan.Zero), kind));
        }
    }

    // OBS supplies this size directly. A replay or a test image can be
    // smaller, but the native reader and detector use the same coordinates.
    private static byte[] CapturePixels(GameFrame frame)
    {
        const int width = 1920, height = 1080;
        if (frame.Width == width && frame.Height == height) return frame.Pixels;

        var source = BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Bgra32,
            null, frame.Pixels, frame.Width * 4);
        var scale = new ScaleTransform((double)width / frame.Width, (double)height / frame.Height);
        var scaled = new TransformedBitmap(source, scale);
        var pixels = new byte[width * height * 4];
        scaled.CopyPixels(pixels, width * 4, 0);
        return pixels;
    }

    public void SetInterval(int intervalMs)
    {
        ObjectDisposedException.ThrowIf(_handle == IntPtr.Zero, this);
        ChangeInterval(_handle, intervalMs);
    }

    // The card detector has already checked the layout. A code is useful
    // only when all nine glyphs and the embedded course checksum agree.
    internal static string ReadCode(GameFrame frame)
    {
        var pixels = CapturePixels(frame);
        var bytes = new byte[9];
        return ReadCard(pixels, pixels.Length, bytes, bytes.Length) == 1
            ? CourseVision.ParseCode(System.Text.Encoding.ASCII.GetString(bytes)) : "";
    }

    internal static bool ValidCode(string code)
    {
        var bytes = System.Text.Encoding.ASCII.GetBytes(code.Replace("-", ""));
        return bytes.Length == 9 && CheckCard(bytes, bytes.Length) == 1;
    }

    public void Dispose()
    {
        if (_handle == IntPtr.Zero) return;
        Destroy(_handle);
        _handle = IntPtr.Zero;
    }

    [DllImport(LibraryName, EntryPoint = "dc_create", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr Create(int intervalMs);
    [DllImport(LibraryName, EntryPoint = "dc_set_interval", CallingConvention = CallingConvention.Cdecl)]
    private static extern void ChangeInterval(IntPtr handle, int intervalMs);
    [DllImport(LibraryName, EntryPoint = "dc_read_code", CallingConvention = CallingConvention.Cdecl)]
    private static extern int ReadCard(byte[] pixels, int size, [Out] byte[] code, int capacity);
    [DllImport(LibraryName, EntryPoint = "dc_valid_code", CallingConvention = CallingConvention.Cdecl)]
    private static extern int CheckCard(byte[] code, int size);
    [DllImport(LibraryName, EntryPoint = "dc_destroy", CallingConvention = CallingConvention.Cdecl)]
    private static extern void Destroy(IntPtr handle);
    [DllImport(LibraryName, EntryPoint = "dc_push", CallingConvention = CallingConvention.Cdecl)]
    private static extern int Push(IntPtr handle, byte[] pixels, long ticks);
    [DllImport(LibraryName, EntryPoint = "dc_take_transition", CallingConvention = CallingConvention.Cdecl)]
    private static extern long TakeTransition(IntPtr handle, out HudTransitionKind kind);
}
