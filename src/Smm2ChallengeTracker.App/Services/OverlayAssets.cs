using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Smm2ChallengeTracker.App.Services;

internal static class OverlayAssets
{
    private static readonly Lazy<BitmapSource> Icon = new(LoadDeathIcon);
    internal static BitmapSource DeathIcon => Icon.Value;

    internal static Stream OpenMarioSprite() =>
        typeof(OverlayAssets).Assembly.GetManifestResourceStream("Smm2ChallengeTracker.App.Assets.mario-death-cutout.png")
            ?? throw new InvalidOperationException("사망 아이콘이 없습니다.");

    private static BitmapSource LoadDeathIcon()
    {
        using var stream = OpenMarioSprite();
        var frame = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        // Exclude the one-dot canvas margin so the ink aligns with the counter.
        var ink = new CroppedBitmap(frame, new Int32Rect(1, 1, 14, 14));
        ink.Freeze();
        return ink;
    }
}
