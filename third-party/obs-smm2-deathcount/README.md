# OBS SMM2 Deathcount 0.2.0

The Tracker builds the supplied Detector core as a local DLL. The supplied license accompanies the DLL.

Build the detector with `scripts/build-death-detector.ps1` and 64-bit MinGW g++. The bridge supplies 1080p BGRA frames, adjusts the sample windows to the capture interval, and returns the timestamp of each restart.

Run `python scripts/check-death-detector.py work/video-replay` with Pillow installed to count restarts in the saved replay frames.
