# SMM2 Tracker

[한국어](README.md) | **English**

[![Download for Windows x64](https://img.shields.io/badge/Download-Windows%20x64-166534?style=for-the-badge)](https://github.com/makris09/SMM2-Tracker/releases/latest)

SMM2 Tracker is a Windows app that tracks play time and deaths for each Super Mario Maker 2 course. It also reads lives and total clears in Endless Challenge. You can show any combination of these stats in OBS with a single Browser source.

## Download and run

**The Windows x64 package is ready to run. No build or separate .NET installation is required.**

1. In the [latest release](https://github.com/makris09/SMM2-Tracker/releases/latest), open **Assets** and download the file ending in `-Windows-x64.zip`. The `Source code (zip)` archive does not include the executable.
2. Extract the entire ZIP to a folder you can write to.
3. Run `Smm2ChallengeTracker.App.exe`. Keep `smm2-death-detector.dll` beside it. The tracker loads the DLL directly, so you can leave your OBS installation unchanged.

Developers can [build from source](#build-for-windows-x64).

## Choose a language

The tracker follows the Windows display language by default. It uses Korean on Korean systems and English on all others. This also applies when you upgrade from a version without a language setting.

To override the default, open **Settings → Language** (**설정 → 언어** in Korean), choose **English** or **한국어**, then restart the tracker. Select **Follow Windows** to switch back to automatic selection. This setting changes the app and overlay labels. Course titles, maker names, notes and OCR languages stay as they are.

## Before your first stream

1. In OBS, open **Tools → WebSocket Server Settings** and enable the server. In the tracker's **Settings**, enter the server address and password, then click **Load sources**.
2. Under **Game capture**, select the capture card's Video Capture Device. Use the full 16:9 game image. The tracker requests screenshots of this source from OBS. Chat and alerts on separate sources won't affect recognition. Anything already drawn over the game in the selected source can obscure the HUD or a fade to black.
3. Open **Overlay → Edit layout**. Add the elements you want, such as **Endless clears**, then click **Apply to OBS**. Back on the Overlay page, click **Copy URL**. Add a Browser source in OBS on the same PC, paste the URL and set the width and height to the dimensions shown in the tracker.
4. Go to **Dashboard → Start capture** before the course start screen appears. Check that the course ID appears and the timer starts. The tracker saves settings automatically.

**Wizul lookup is on by default.** The tracker sends course and maker IDs to an unofficial online service. To disable online lookup, turn it off under **Settings → Course titles and makers** before starting capture. See [course recognition](#course-recognition) for details.

Use the capture button on the Dashboard or at the bottom of the sidebar on other pages. In a narrow window, hover over a navigation icon to see its label. If you stop capture during a run, the last values dim and the Dashboard shows **Capture stopped** until capture resumes.

### Save an OBS password

By default, the password lasts only for the current session. On a personal PC, select **Remember on this PC** and click **Load sources** or **Start capture**. The tracker saves the password only if OBS requests authentication and accepts it.

Passwords are stored by server address in [Windows Credential Manager](https://learn.microsoft.com/en-us/windows/win32/api/wincred/ns-wincred-credentialw) for the current Windows account. They stay out of the settings file and overlay data. Leave this option off on shared accounts. To remove a saved password, enter the server address and click **Forget password**. The password on the OBS server stays the same.

### Adjust the capture interval

The default interval is 0.5 seconds. A short fade can fall between two captures. If the tracker misses restarts, enable **Detect brief transitions**. When the tracker sees cues such as a death marker, pause menu or map, it temporarily requests frames every 0.1 seconds. It can still miss a transition if it misses the cue.

For continuous sampling at a higher rate, try 0.2 or 0.1 seconds. Shorter intervals increase the number of screenshot requests. Check OBS Stats and the tracker's capture status with your usual scene before going live.

## How counts work

- **Deaths and restarts.** The tracker checks the screens before and after a fade, death markers, restart menus and timer changes. A fade during a door or pipe transition alone does not count as a death.
- **Endless Challenge.** The tracker also checks the brief retry screen. If you die and skip before respawning, the confirmed death belongs to the previous course. Skipping alone adds no deaths. A new course starts at zero.
- **Switch Album.** When the tracker recognizes the playback controls, it ignores deaths and maps in the recording. Hidden controls or other playback views can prevent detection.
- **Endless clears.** The tracker closes the course record first. It updates the total on stream after checking the count several times on the purple map. A life change or a clear message alone won't increment the total.
- **Uncertain readings.** The overlay keeps the last confirmed count, or shows `—` until the first confirmation. Automatically saved counts from older versions are checked again on the map. Manual corrections are retained.

If the total drops or jumps by two or more, an orange notice appears on the Dashboard. For example, if the overlay shows 508 and the map reads 512, choose **Keep 508** or **Use 512**. To enter a different value, click **Enter count…**, type the number and choose **Set count**. Changes appear on stream immediately. Only the operator sees the warning and controls.

After a missed map, the tracker can catch up automatically from a gap of two or three clears. The next map must show one more clear and the center and corner counts must agree on both maps. If a new challenge starts at a lower count, confirm it manually.

## History and layouts

**Play history** lets you search by course ID, title, maker, date, mode, result or note. Click a column heading to sort. Click **Refresh** during capture to load recent runs. Returning to an unfinished course resumes the previous run. Replaying a cleared course starts a new run.

Combine the **Cleared** and **Endless** filters or select a row to copy its course ID and edit its note. Notes save when you leave the field or select a different row. Narrow windows hide the maker and note columns. Hover over the title to see both. Open **Endless graph** to review lives by date or range of clears.

### Edit the overlay

New layouts and older layouts without a font setting use **Noto Sans KR**. Choose **Pretendard** in the editor and click **Apply to OBS** to change the overlay font. Presets include the font. Check the preview after switching fonts, as the width of titles and IDs can change. The desktop app uses Pretendard.

The sidebar collapses while editing and returns to its usual width when you leave.

- **Add element** places an item in free space when possible. A badge shows how many copies you have added. In a small window, use **＋ Add element** to open the list.
- The checkerboard shows transparency. Turn on **HUD** to see approximate positions for lives, coins, score and the timer. The guides appear only in the editor. Drag to move an item, or use the arrow keys for 1 px steps. Hold `Shift` for 10 px steps.
- The top item in **Layers** appears in front. Drag a layer or use the up and down arrows to reorder it.
- **Fit text** resizes the box as the text changes. **Right** keeps the right edge fixed as numbers grow. Choose **Custom** to set a fixed width and height, then use **Fill box** to fit the text once.
- **Undo** or `Ctrl+Z` reverses up to 50 edits. A single drag counts as one edit. While typing a number, undo affects only that input.
- The editor asks before overwriting a preset. To restore a deleted preset, click **Undo** within six seconds, before making another edit.

**Apply to OBS** is available when there are changes. The back arrow leaves your live layout unchanged. Choose **Resume editing** to continue before closing the app. Entry and exit effects save immediately. **Preview** plays only in the tracker.

Save frequently used layouts as presets, then switch between them on the Dashboard under **Layout presets**. Select a preset and click **Apply to OBS**. By default the tracker stores settings and history in the `data` folder next to the EXE. To test a new build separately, extract it to a different folder.

## Course recognition

The built-in detectors read course IDs, deaths, lives and clears. Configure title and maker lookup under **Settings → Course titles and makers**.

**Look up course titles and makers on Wizul** is enabled for new installations and upgrades from versions without this option. An explicit opt-out is preserved. Changes take effect the next time you start capture.

Wizul is an unofficial service at `cdn.wizulus.com`. The tracker sends the confirmed course ID and maker ID. The tracker sends neither screenshots nor OBS passwords to Wizul. The tracker reads the title from the course and the name from the maker profile. If it cannot read the profile, it uses the name stored with the course. This may differ from the current name after a rename.

While lookup is pending, the Dashboard shows a progress message. The overlay leaves each field blank until the value is ready. If both lookup and recognition fail, it shows **Title unavailable** or **Maker unavailable**.

If you disable lookup or the course cannot be found, the tracker can use an optional OCR engine to read names from the game screen. It can also use OCR to recheck an unreadable course ID. Online lookup works without an OCR installation.

- **Tesseract.** Install the English, Korean and Japanese language data. Check the executable path and OCR languages in Settings. The defaults are `C:\Program Files\Tesseract-OCR\tesseract.exe` and `jpn+kor+eng`.
- **PaddleOCR.** Create a virtual environment and register the interpreter path as shown below. The tracker prefers PaddleOCR when `ocr/python-path.txt` exists next to the EXE. The initial model download requires an internet connection. Adjust `runtime-package` if you put the app in a different folder.

```powershell
py -m venv work/venv
./work/venv/Scripts/python.exe -m pip install paddlepaddle==3.2.2 paddleocr==3.3.3 paddlex==3.3.13
(Resolve-Path ./work/venv/Scripts/python.exe).Path | Set-Content ./runtime-package/ocr/python-path.txt -Encoding utf8
```

## Build for Windows x64

Use PowerShell 7 and the .NET 9 SDK. For the native detector, use a 64-bit MinGW-w64 `g++` with C++17 support or run from a Visual Studio x64 Developer PowerShell with `cl.exe` available. From the repository root, run the following commands.

```powershell
./scripts/build-death-detector.ps1
dotnet publish ./src/Smm2ChallengeTracker.App/Smm2ChallengeTracker.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o runtime-package
./runtime-package/Smm2ChallengeTracker.App.exe
```

Build the app and DLL from the same revision. Keep the output folder together, including the detector and license files.

## Tests and contributions

Close the app before testing the published build. The scripts use isolated data under `work` and write reports to `docs/verification`. If Tesseract is installed elsewhere, set `SMM2_TEST_TESSERACT` to the executable path. Tests that depend on an external OCR engine are skipped when one is unavailable.

```powershell
./scripts/verify-video-update.ps1 -Published
./scripts/verify-video-update.ps1 -Published -Ui
./scripts/verify-video-update.ps1 -Published -Smoke
./scripts/publish-verified-update.ps1
node ./scripts/verify-course-overlay.cjs
```

For replay tests, place images named by timestamp in seconds, such as `0.jpg`, `0.5.jpg` and `1.jpeg`, in `work/video-replay`. Run `./scripts/verify-video-update.ps1 -Published -Replay`. The tracker processes images in timestamp order and rejects duplicate times. Replays test the saved images. Check OBS response times and missed captures separately.

| Area | Files |
| --- | --- |
| OBS requests and recognition | [CourseTrackingService](src/Smm2ChallengeTracker.App/Services/CourseTrackingService.cs), [CaptureSession](src/Smm2ChallengeTracker.App/Services/CaptureSession.cs), [CaptureCadence](src/Smm2ChallengeTracker.App/Services/CaptureCadence.cs) |
| Map reading and confirmation | [EndlessMapReader](src/Smm2ChallengeTracker.App/Services/EndlessMapReader.cs), [MapConfirmation](src/Smm2ChallengeTracker.App/Services/MapConfirmation.cs) |
| Deaths and playback | [AttemptFilter](src/Smm2ChallengeTracker.App/Services/AttemptFilter.cs), [RetryCard](src/Smm2ChallengeTracker.App/Services/RetryCard.cs), [SwitchPlayback](src/Smm2ChallengeTracker.App/Services/SwitchPlayback.cs) |
| Courses and history | [CourseVision](src/Smm2ChallengeTracker.App/Services/CourseVision.cs), [CourseTracker](src/Smm2ChallengeTracker.App/Services/CourseTracker.cs) |
| Native detector | [C++ core](third-party/obs-smm2-deathcount), [HudDeathDetector](src/Smm2ChallengeTracker.App/Services/HudDeathDetector.cs) |
| Overlay and layout editor | [Web](src/Smm2ChallengeTracker.App/Web), [Editor view](src/Smm2ChallengeTracker.App/CourseLayoutWindow.xaml), [Editor controls](src/Smm2ChallengeTracker.App/CourseLayoutWindow.cs) |
| Tests | [CourseVerification](src/Smm2ChallengeTracker.App/Services/CourseVerification.cs), [VideoReplayVerification](src/Smm2ChallengeTracker.App/Services/VideoReplayVerification.cs) |
| Display language | [UI text](src/Smm2ChallengeTracker.App/Ui.cs), [Overlay](src/Smm2ChallengeTracker.App/Web/course-overlay.html) |

Describe your changes and reproduction steps in the pull request. Keep OBS passwords, play history, original captures and machine-specific path files out of commits.

## Third-party components

- The detector is based on [obs-smm2-deathcount 0.2.0](third-party/obs-smm2-deathcount). Its [GPL v2 license](third-party/obs-smm2-deathcount/LICENSE) is included.
- [Noto Sans KR license](src/Smm2ChallengeTracker.App/Assets/NotoSansKR-OFL.txt) covers the default overlay font.
- [Pretendard 1.3.9](https://github.com/orioncactus/pretendard/releases/tag/v1.3.9) is bundled for the desktop UI and as an optional overlay font. See the [Pretendard license](src/Smm2ChallengeTracker.App/Assets/Pretendard-OFL.txt).
- Game images and icons belong to their respective rights holders. The tracker code itself has no separate public distribution license.
