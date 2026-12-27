# Quest 3 device proof

## Deploy

Enable Quest developer mode, connect USB, authorize USB debugging in the headset, and
confirm one authorized device with Android SDK platform-tools `adb devices`. Build the APK
from the AeroSim VR menu, then run:

```powershell
adb install -r Builds/Quest3/AeroSimVR-Development.apk
adb shell monkey -p com.aerosimvr.simulator -c android.intent.category.LAUNCHER 1
```

If adb is absent from PATH, use the copy under your Unity Editor's
Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools directory.

## Record device acceptance

| Check | Expected behavior | Observed result |
| --- | --- | --- |
| Standalone launch | Runs with USB disconnected | Pending device test |
| Head tracking | Natural tracked position/rotation | Pending |
| Controllers | Both track; display reports HEAD/L/R OK | Pending |
| POWER | Aim/grip toggles color/state once per selection | Pending |
| Haptics | Selecting controller gives short pulse | Pending |
| Recenter | B aligns pilot to eye anchor; tracking continues | Pending |
| Comfort/reach | Controls reachable seated | Pending |
| Display | Text readable in both eyes | Pending |
| Exit/relaunch | App quits and reopens | Pending |

Use supported runtime refresh options to request/select 72 Hz for baseline profiling.
Application.targetFrameRate=72 alone does not select the display mode. The panel reports
runtime display refresh when available. Profile CPU/GPU frame times, dropped frames and
memory on device. Frame budget: 13.89 ms at 72 Hz; 90 Hz stretch budget: 11.11 ms.
Record headset/runtime versions, duration, p50/p95/p99 times and worst spikes.
Editor FPS is not a Quest benchmark.

This scene proves setup and input only. Repeat flight/crash/terrain acceptance when those
features exist. Do not mark their requirements complete from this fixture.

## Controls (Quest Touch, current build)

The buttons depend on what the hand holds. Labels at the hands show the current meaning (pause board: BUTTON HELP).

| Hand | Input | Action |
|---|---|---|
| Either | Grip near stick or throttle | Grab it. Stick: hand travel and wrist tilt, twist = rudder. Throttle: slide; a buzz marks the afterburner |
| Either | Trigger with the glove's fingertip at a switch, lever or display | Press it. The finger settles on the switch it will press |
| **Holds the stick** | Thumbstick, click | Trim, trim to zero |
| | Trigger, A / X, B / Y | Free |
| **Holds the throttle** | Trigger | Speed brake in the air, wheel brakes on the ground |
| | A / X | Nose-wheel steering on the ground |
| | B / Y | Flaps (both jets) |
| | Thumbstick, click | Rudder, speed brake stays out / in |
| **Left, empty** | Trigger, X, Y, click | Wheel brakes on the ground, flaps, canopy (on the ground only), speed brake |
| **Right, empty** | A, B | Nose-wheel steering on the ground, recentre the view |
| Left | Menu button, short press | Pause: board with resume, camera, volume, button help |
| Either | Trigger on PAUSE or VIEW (behind the seat switches) | Pause, or next outside camera |
| Outside camera, empty hand | Thumbstick; B / Y | Turn around the jet and zoom; next camera |
| Any large display | Trigger on the top strip; below it on a map | Other page; map range |
| F-22A, stick | Last bit of aft stick | Post-stall, nose up to about 60° AoA; release to recover |
| Engine switch | Off | Starves an engine fire |

Cold start: BATT (the HUD and MFD switches on the up-front panel start ON, so the displays come up with it) → APU → at APU 100 % ENG 1 and ENG 2 (lift the covers) → APU off.
Seat: UP/DN and FWD/AFT rockers on the left console behind the throttle (press the forward half = up / forward).
