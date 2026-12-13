# OBS SMM2 Deathcount 0.2.0 for SMM2 Tracker

The tracker loads `smm2-death-detector.dll` from the application directory.
The DLL is built from the modified detector, code reader and tracker bridge
in this directory. The supplied [license](LICENSE) accompanies the DLL.
Keep the host and the DLL from the same build together.

Run `./scripts/build-death-detector.ps1` at the repository root with
64-bit MinGW g++ or an x64 Visual Studio developer shell. Both use C++17.
The code templates are stored in `code_templates.h`. No training step is
required to build the detector.

The host supplies 1920 × 1080 BGRA frames and timestamps in 100 ns ticks.
The bridge adjusts the search windows to the current sampling interval.
A transition refers to the start of its fade. Both `dc_take_transition`
and `dc_take_restart` consume the same queue. Choose one API per instance.

Use `python scripts/check-death-detector.py work/video-replay` with Pillow
to inspect HUD restarts in timestamped JPEGs. To check the final count use
`./scripts/verify-video-update.ps1 -Published -Replay`. The tracker also
checks the preceding action, retries, skips and Switch playback. Those
decisions are made in C# after the native detector reports a transition.
