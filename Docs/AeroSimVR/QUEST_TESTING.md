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

| Input | Action |
|---|---|
| Grip (either hand) near the stick or throttle | Grab it (the part lights up and buzzes when in reach). Stick: follows hand travel and wrist tilt, twist = rudder. Throttle: slide fore/aft; one buzz at the afterburner detent. |
| Trigger with the hand on a switch, button or rocker | Press it (toggle switches, covers, gear/flap levers, NWS, seat rockers) |
| Right thumbstick | Pitch / roll while the VR stick is not held; pitch trim while it is held |
| Left thumbstick | X: rudder and nose-wheel steering; Y: throttle up/down (while the VR throttle is not held) |
| Left thumbstick click | Speed brake out / in (works in the air and on the ground; HUD shows SPD BRK) |
| Left trigger (not on a switch) | Wheel brakes |
| Left X | Flaps: next detent (UP → 1/2 → FULL) |
| Left Y | Canopy open/close |
| Right A | Nose-wheel steering on/off |
| Right B | Recenter the view to the seat |

Cold start: BATT (the HUD and MFD switches on the up-front panel start ON, so the displays come up with it) → APU → at APU 100 % ENG 1 and ENG 2 (lift the covers) → APU off.
Seat: UP/DN and FWD/AFT rockers on the left console behind the throttle (press the forward half = up / forward).
