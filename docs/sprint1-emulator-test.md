# Sprint 1 day-one emulator test

The sprint plan's emulator gate: before building on them, prove what the PICO Emulator actually
gives a Unity OpenXR app. The test is built into the app. The **Throw Lab** scene
(`DiscGolf/Assets/_Project/Scenes/Sprint1_ThrowLab.unity`) shows a diagnostics panel to the left of
the view, logs the same report to logcat every 5 s with the tag `[DISX_DIAG]`, and writes
`disx_diag.json` to the app's persistent data folder.

## How to run it

```powershell
# 1. Generate the scene and settings, then build (Unity closed, or use the DiscGolf menu in the Editor)
& "D:\Unity\Editors\6000.3.25f1\6000.3.25f1\Editor\Unity.exe" -batchmode -quit -projectPath DiscGolf -executeMethod DiscGolf.EditorTools.DiscGolfSetup.SetupAll -logFile Logs\setup.log
& "D:\Unity\Editors\6000.3.25f1\6000.3.25f1\Editor\Unity.exe" -batchmode -quit -projectPath DiscGolf -executeMethod DiscGolf.EditorTools.DiscGolfSetup.BuildPico -logFile Logs\build-pico.log

# 2. Emulator
pico-cli emulator start --avd Pico_Emulator_6_3
pico-cli app install Builds\PICO-DISX-pico.apk
pico-cli app launch com.ruscellaimmersive.picodisx

# 3. Evidence
pico-cli app logcat com.ruscellaimmersive.picodisx    # look for [DISX_DIAG]
pico-cli files pull /sdcard/Android/data/com.ruscellaimmersive.picodisx/files/disx_diag.json .
```

## What to check, and how

| # | Question | How the app answers it | Pass when |
|---|---|---|---|
| 1 | Does the APK install and start XR? | Panel line **XR**: running, loader, OpenXR runtime name | `XR running`, loader `OpenXRLoader` |
| 2 | Does webcam hand tracking pass joints to Unity? | Turn on emulator **Settings > Labs > Hand Tracking** (eye-hand mode), hold a hand 20-60 cm from the webcam. Panel line **Hands** counts valid joints per hand | `PASS: joints reached Unity` (up to 26/26) |
| 3 | Does controller input arrive? | Switch the emulator to controller mode and press buttons. **Input devices** lists each device with its layout and the last button pressed | Controllers listed, button names update |
| 4 | What shows when passthrough is requested? | The app asks for PICO video see-through 0.5 s after start. **Passthrough** shows the runtime's answer. Look at the view: black, the emulator's environment, or the sky backdrop. Press **B** (or left **X**) to cycle Auto / Passthrough / Backdrop | Recorded either way; the backdrop must always look right |
| 5 | Does the microphone work? | The app asks for mic permission and records from the first device. Speak: the **Mic** level bar moves | `PASS: sound heard` |
| 6 | Does the network work? | Requests to `google.com/generate_204` and `api.anthropic.com` | Any HTTP status (even 404) |
| 7 | Can a judge throw? | Caddie mode: point (controller ray, hand ray or head gaze), press and pull back, release. **Throw** shows the result | Disc flies and lands, distance shown |

## Results

| # | Result (date, emulator version) | Notes |
|---|---|---|
| 1 | PASS, 2026-12-04, PICO Emulator 6.3 (AVD Pico_Emulator_6_3) | `XR running`, loader OpenXRLoader, runtime "Pico XRRuntime() 6608.16384.0", extensions hand_interaction and FB_passthrough present. Head starts at (0, 1.65, 0). Device model reads `Pico swan_oversea_x86_64`, which the app uses to detect the emulator. |
| 2 | PASS, 2026-12-04 (Tim's webcam) | With emulator Setting > Labs > Hand Tracking on, Unity got 26/26 joints. Control is rough: the gaze dot and pinch move the Caddie arc, but aiming and power are hard to place precisely with a single webcam. Judges will need a forgiving Caddie mode (smoothing, aim assist). |
| 3 | PASS | Controller mode sends `PICO4UltraTouchControllerOpenXR` (left and right). Eye-hand mode sends `HandInteractionOpenXR` with pinchTouched / pinchReady. Note: hand-interaction devices also match `<XRController>` bindings, so the controller source now ignores them. `pico-cli input --source controller` was refused ("controller operation mode does not match request"); eye-hand injection works. |
| 4 | PASS: emulator shows its virtual living room | `IsPassthroughSupported=True`; with video see-through on, the course draws over the emulator's room (see `sprint1/emulator-passthrough-auto.png`). The styled sky backdrop works when cycled (B / left X). |
| 5 | NOT WORKING YET | Permission granted and `Android audio input` opens, but peak stayed 0.000 even with Tim talking. Likely the emulator isn't passing the PC mic through (Android emulators have a host-audio-input switch, off by default). Next: find that switch in the PICO Emulator, or treat voice as headset-only. |
| 6 | PASS | google.com/generate_204 HTTP 204 in 82 ms, api.anthropic.com HTTP 404 in 182 ms (reachable). |
| 7 | PASS | Caddie mode is the emulator default. Pinch-and-drag with the eye-hand ray threw twice; last: "Caddie Backhand with Midrange: 29.8 m in 1.4 s, 5.2 m from target" (see `sprint1/emulator-caddie-throw.png`). Watch out: a long eye-hand drag can open the PICO home menu; short drags are fine. |

## Controls in the Throw Lab

| Action | Keyboard / mouse (Editor, emulator) | Controller | Hands |
|---|---|---|---|
| Caddie throw | Left click (or Space): press, drag back like a slingshot. Drag length is power, the sideways part is curve. Release to throw | Right trigger, same motion with the ray | Pinch, same motion |
| Hold to charge (head gaze only, no controller or hands) | - | - | Hold the press without moving your head |
| Backhand / forehand | F | Right B | (detected from the throw) |
| Next disc | Tab | Right A | Reach into the bag at your hip |
| Real throw | - | Hold grip near the bag, swing, let go | Make a fist near the bag, swing, open the hand |
| Passthrough / backdrop | B | Left X | - |
| Throw input mode (Auto, Hands, Controller, Caddie) | M | Left Y | - |
| Difficulty (Easy, Medium, Hard): putting help near the basket, shown as a blue ring | G | Left grip | - |
| Hide panel | H | Left stick click | - |
