using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Smm2ChallengeTracker.App.Services;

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

    public IReadOnlyList<DateTimeOffset> Observe(GameFrame frame, DateTimeOffset at)
    {
        const int width = 1920, height = 1080;
        var pixels = frame.Pixels;
        if (frame.Width != width || frame.Height != height)
        {
            var source = BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Bgra32,
                null, pixels, frame.Width * 4);
            var scaled = new TransformedBitmap(source, new ScaleTransform((double)width / frame.Width, (double)height / frame.Height));
            pixels = new byte[width * height * 4];
            scaled.CopyPixels(pixels, width * 4, 0);
        }

        var result = Push(_handle, pixels, at.UtcTicks);
        if (result == 0) throw new InvalidOperationException("사망 감지 프레임을 처리하지 못했습니다.");
        IsDark = result == 2;
        var restarts = new List<DateTimeOffset>();
        for (var ticks = TakeRestart(_handle); ticks != 0; ticks = TakeRestart(_handle))
            restarts.Add(new DateTimeOffset(ticks, TimeSpan.Zero));
        return restarts;
    }

    public void Dispose()
    {
        if (_handle == IntPtr.Zero) return;
        Destroy(_handle);
        _handle = IntPtr.Zero;
    }

    [DllImport(LibraryName, EntryPoint = "dc_create", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr Create(int intervalMs);
    [DllImport(LibraryName, EntryPoint = "dc_destroy", CallingConvention = CallingConvention.Cdecl)]
    private static extern void Destroy(IntPtr handle);
    [DllImport(LibraryName, EntryPoint = "dc_push", CallingConvention = CallingConvention.Cdecl)]
    private static extern int Push(IntPtr handle, byte[] pixels, long ticks);
    [DllImport(LibraryName, EntryPoint = "dc_take_restart", CallingConvention = CallingConvention.Cdecl)]
    private static extern long TakeRestart(IntPtr handle);
}
