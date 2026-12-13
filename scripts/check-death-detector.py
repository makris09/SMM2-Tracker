"""Inspect the native HUD alone. Use --video-replay for the full tracker."""
from ctypes import CDLL, c_int, c_int64, c_void_p
from math import isfinite
from pathlib import Path
from statistics import median_high
import sys

from PIL import Image

root = Path(__file__).resolve().parent.parent
detector = CDLL(str(root / "runtime-package" / "smm2-death-detector.dll"))
detector.dc_create.argtypes = [c_int]
detector.dc_create.restype = c_void_p
detector.dc_destroy.argtypes = [c_void_p]
detector.dc_destroy.restype = None
detector.dc_push.argtypes = [c_void_p, c_void_p, c_int64]
detector.dc_push.restype = c_int
detector.dc_take_restart.argtypes = [c_void_p]
detector.dc_take_restart.restype = c_int64
if len(sys.argv) != 2:
    raise SystemExit("Usage: check-death-detector.py <timestamped-jpegs>")

frames = sorted(
    (float(path.stem), path)
    for path in Path(sys.argv[1]).iterdir()
    if path.suffix.lower() in {".jpg", ".jpeg"}
)
if len(frames) < 2:
    raise ValueError("Expected at least two timestamped JPEG frames.")
if any(not isfinite(t) or t < 0 for t, _ in frames):
    raise ValueError("Timestamps must be finite, non-negative seconds.")
gaps = [b[0] - a[0] for a, b in zip(frames, frames[1:])]
if min(gaps) <= 0:
    raise ValueError("Duplicate timestamps in replay frames.")
interval = max(1, min(10000, round(median_high(gaps) * 1000)))
handle = detector.dc_create(interval)
if not handle:
    raise RuntimeError("Could not initialize the death detector.")
count = 0
try:
    for seconds, frame in frames:
        with Image.open(frame) as image:
            pixels = image.resize((1920, 1080)).convert("RGBA").tobytes("raw", "BGRA")
        if not detector.dc_push(handle, pixels, round(seconds * 10_000_000) + 1):
            raise RuntimeError(f"Could not process {frame}.")
        while event := detector.dc_take_restart(handle):
            print(f"Restart at {(event - 1) / 10_000_000:.3f}s")
            count += 1
finally:
    detector.dc_destroy(handle)
print(f"Frames: {len(frames)}, sample interval: {interval} ms, HUD restarts: {count}")
