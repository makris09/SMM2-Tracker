param([Parameter(Mandatory)][string]$DecodedFrame)
# First decoded 1080x1920 Pixilart frame. The sharp 14x14 drawing occupies
# x=0..1079, y=420..1499, centered on a transparent 16x16 canvas.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$assets = Join-Path (Split-Path $PSScriptRoot -Parent) 'src/Smm2ChallengeTracker.App/Assets'
$source = [Drawing.Bitmap]::new((Resolve-Path -LiteralPath $DecodedFrame).Path)
$cutout = [Drawing.Bitmap]::new(16,16,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
try {
    if ($source.Width -ne 1080 -or $source.Height -ne 1920) { throw 'Unexpected source dimensions.' }
    # Inclusive foreground spans, traced from the sharp drawing over the blurred backdrop.
    $spans = @(
        @(0,0,5,8), @(1,1,2,2), @(1,1,4,9), @(1,1,11,11), @(2,4,0,13),
        @(5,5,2,11), @(6,7,3,10), @(8,8,2,11), @(9,12,1,12), @(13,13,2,11)
    )
    foreach ($span in $spans) {
        for ($y=$span[0]; $y -le $span[1]; $y++) {
            for ($x=$span[2]; $x -le $span[3]; $x++) {
                $sx = [int][Math]::Floor(($x + 0.5) * 1080 / 14)
                $sy = 420 + [int][Math]::Floor(($y + 0.5) * 1080 / 14)
                $cutout.SetPixel($x+1,$y+1,$source.GetPixel($sx,$sy))
            }
        }
    }
    $cutout.Save((Join-Path $assets 'mario-death-cutout.png'),[Drawing.Imaging.ImageFormat]::Png)
} finally { $cutout.Dispose(); $source.Dispose() }
