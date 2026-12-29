# Quest 3 device proof

## Deploy

Enable Quest developer mode, connect USB, authorize USB debugging in the headset, and
confirm one authorized device with Android SDK platform-tools `adb devices`. Build the app with
*AeroSim VR > Build > Build Release APK (Quest)*, then run:

```powershell
adb install -r Builds/Quest3/AeroSimVR.apk
adb shell monkey -p com.aerosimvr.simulator.menus -c android.intent.category.LAUNCHER 1
```

If adb is absent from PATH, use the copy under your Unity Editor's
Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools directory.

The release build (since 28 December 2026) is about a third of the size of the development build and still writes its log to
`adb logcat -s Unity`. *Build Development APK (Quest)* is for the profiler and the debugger; it installs as another app (`com.aerosimvr.simulator`).
The app opens in the main menu: *Start flight* = aircraft, weapons, light, guided or free, failure and how bad it is; *Missions* = the
briefing with island, weapons and enemies.

Guided flight: boarding the jet at any time, also straight away, after a skip or after a crash, shows the first cockpit step that is
still to do. Hold the right thumbstick click for 2 s to skip: on foot it goes to "Board the jet", in the cockpit it ends the guide.

### Failures

| Failure | Low | Medium | High |
|---|---|---|---|
| Engine | One engine stops | The other one also loses power and its afterburner | The other one catches fire: expect to glide |
| Hydraulics | One circuit lost, slower controls | The other circuit is weak, slow controls | The pressure drains away until the controls hardly move |
| Electrics | Screens flicker | Screens dark most of the time, no radar | All screens dark, no radar, slow controls |
| Controls | One aileron sticks where it is | One aileron runs to half: the jet rolls | One aileron runs to its stop and a rudder jams |

The failure comes about 30 seconds after take-off. To record on the headset: does every level still feel flyable, and does High feel serious enough?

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

The buttons depend on what the hand holds. Labels at the hands show the current meaning (menu: BUTTON HELP).

| Hand | Input | Action |
|---|---|---|
| Either | Grip near stick or throttle | Keep it squeezed: held until you open the hand. Tap it: held until the next press of the grip. Stick: hand travel and wrist tilt, twist = rudder. Throttle: slide; a buzz marks the afterburner |
| Either | Trigger with the glove's fingertip at a switch, lever or display | Press it. The finger settles on the switch it will press |
| **Holds the stick** | Trigger | Fire (in the air) |
| | A / X | Tap: next weapon. Hold: air-to-air / air-to-ground |
| | B / Y | Takes the target you look at (also switches air / ground); press again for the next one. In air-to-ground with the AGM-65 or a guided bomb and no contact near the middle of the view: the spot on the ground you look at |
| | Thumbstick, click | Trim, trim to zero |
| **Holds the throttle** | Trigger | Speed brake in the air, wheel brakes on the ground (above 25 m/s both) |
| | A / X | Flares and chaff in the air, nose-wheel steering on the ground |
| | B / Y | Flaps (both jets) |
| | Thumbstick, click | Rudder, speed brake stays out / in. Left out for landing with the throttle at idle, it brakes the wheels at half force after touchdown |
| **Empty hand** | Buttons, thumbstick | Nothing, except right B: recentre the view. Switches in the cockpit are still pressed with the fingertip |
| **Empty hand, parked, engines off, canopy open** | Hold A / X | Climb out. At a hangar a board then changes jet and weapons |
| Left | Menu button, short press | Pause: board with resume, camera, volume, button help |
| Either | CLIMB OUT on the pause board (parked jet) | Out of the cockpit; board again on the amber pad, or with A in a mission |
| Left | Menu button held 1 s | Back to the briefing |
| Either | Trigger on PAUSE or VIEW (behind the seat switches) | Pause, or next outside camera |
| Outside camera, empty hand | Thumbstick; B / Y | Turn around the jet and zoom; next camera |

**Release rings (bombs):** fly so that the diamond moves into the dotted middle circle. Only there the bomb leaves; anywhere else the trigger does nothing. In the circle it turns solid, the diamond is double and the HUD says `DROP`.
The diamond shows on which side the aim lies (top = straight ahead); when you are too late it leaves at the bottom (`CLOSE` or `NO LOCK`). `REL 12` = seconds to go. You can also hold the trigger early: the bomb leaves by itself when the diamond gets there.
A plain bomb without a target has no rings and falls where the pipper is.
**AIM-9X:** the diamond is where the seeker looks. It runs to the target while the circle fills; locked, a small ring shows the lead.
| On foot | Left stick, trigger, right stick, A / X | Walk, run, turn, board the jet you stand at |

Lights need BATT. The landing light also needs the gear down.

Cold start: BATT (the HUD and MFD switches on the up-front panel start ON, so the displays come up with it) → APU → at APU 100 % ENG 1 and ENG 2 (lift the covers) → APU off.
Seat: UP/DN and FWD/AFT rockers on the left console behind the throttle (press the forward half = up / forward).

### Sortie scene (first scene of the flight test APK)

Menu: point a controller at the board and pull the trigger. In the air the controls gain a combat layer:

| Input (airborne) | Action |
|---|---|
| Any large display, press the top strip (upper quarter) | Other page |
| Map, terrain or stores page, press below the top strip | Map range, or next weapon |
| Last quarter of aft stick | F-22A only: post-stall, nose up to about 60° AoA; release to recover |
| Engine switch off | Starves an engine fire |

Weapons are safe on the ground and while MASTER ARM is on SAFE (it starts on SAFE, and ARMED after an airborne start).
MASTER ARM and the A/A, A/G keys: under the up-front panel (F/A-18), at the foot of the right panel (F-22A).

| Cue | Meaning |
|---|---|
| Bar right of the seeker circle | Top = longest shot, thick part = target cannot run away, pointer = target |
| FAR, CLOSE, IN RNG, SHOOT, DROP | Outside the zone, too close, hits if it flies on, hits even if it runs, release the bomb (diamond in the middle circle); NO LOCK = turn the nose toward the aim |
| A12 / T5 | Seconds until the AIM-120 uses its own radar / until impact |
| MSL RDR | Radar missile: fly across its path (90 degrees), go down, chaff. Flares do nothing |
| MSL IR | Heat seeker: flares, throttle back, turn hard. Chaff does nothing |
| ROTATE | Tyres are too hot: lift off or slow down |

Practice range (flights from the airport): about 10 km straight ahead of the runway and 3 km to the left; three unarmed target jets circle in the area. Destroyed targets return after 45 s. Set MASTER ARM to ARM first.

Loadout: second board, right of the briefing; for flights from the main menu the row *Weapons* on the selection screen. Both share one choice per jet, which is kept.
To record on the headset (25 December, later): reach of the arm switch and keys, readability of the loadout board, frame time with four missiles in the air, a normal take-off without a burst tyre.

Radio (every flight, needs BATT): Ground answers about 3 s after battery on; with both engines running you ask for taxi, on the runway you get take-off clearance, after take-off a hand-over to the range (airport) or to
the controller (island), near the field landing clearance with a wheels-down reminder, after stopping a last call. Weapon, kill, fuel and emergency calls follow what happens. Other traffic talks now and then, quieter and without subtitle.

Editor keys: Enter = fly, Escape held = menu, numpad 1 fire, 3 flares, * weapon, / target, - mode, + master arm.

To record on the headset (new on 25 December): frame time on the main base, by day and night; visor boxes and look-to-choose; comfort of the outside
cameras; loudness; flicker of the ground when looking along the runway.
Also: frame time in the canyon, in the storm and with four fighters; readability of the HUD target
box and subtitles; comfort in the canyon and while walking; displays far from base (they must stay sharp).
