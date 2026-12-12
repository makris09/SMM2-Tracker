"""Count HUD restart events in saved, timestamped replay frames."""
from ctypes import CDLL, c_int, c_int64, c_void_p
from pathlib import Path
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
frames = sorted(Path(sys.argv[1]).glob("*.jpg"))
if len(frames) < 2:
    raise ValueError("Expected timestamped JPG replay frames.")
interval = round((float(frames[1].stem) - float(frames[0].stem)) * 1000)
handle = detector.dc_create(interval)
if not handle:
    raise RuntimeError("Could not initialize the death detector.")
count = 0
try:
    for frame in frames:
        with Image.open(frame) as image:
            pixels = image.resize((1920, 1080)).convert("RGBA").tobytes("raw", "BGRA")
        if not detector.dc_push(handle, pixels, round(float(frame.stem) * 1000) + 1):
            raise RuntimeError(f"Could not process {frame}.")
        while event := detector.dc_take_restart(handle):
            print(f"Restart at {(event - 1) / 1000:.3f}s")
            count += 1
finally:
    detector.dc_destroy(handle)
print(f"Frames: {len(frames)}, sample interval: {interval} ms, HUD restarts: {count}")
