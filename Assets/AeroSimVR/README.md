# AeroSim VR — two flyable jets (drag-and-drop)

Two twin-engine fighters for Unity VR. Drop a prefab on some ground, press Play, and the pilot sits in the cockpit.
Each jet has a force-based flight model with fly-by-wire, a cold start (battery → APU → engines), a full cockpit worked with
tracked controllers, HUD, displays, helmet visor, outside cameras, lights, sound and a damage model with breakable parts.
This is the flying version: no weapons, no enemies, no missions, no scenery of its own.

| | F/A-18E-inspired | F-22A |
|---|---|---|
| Prefab | `Prefabs/Aircraft/FA18Inspired.prefab` | `Prefabs/Aircraft/F22Inspired.prefab` |
| Handling | conventional, 26° angle-of-attack limit, 7.5 g | thrust vectoring, controlled flight to about 60°, supercruise, 9 g |
| Cockpit | grey panel, gauges, two displays | six glass displays and a data readout |
| Special | wings fold on the ground | bay doors open and shut |
| Paints | **Ember Wake**, Splinter | **Starscream** (non-commercial fan paint), Void Shard |
| Triangles | about 38,000 | about 34,700 |
| Height of the prefab above the ground | 2.11 m | 2.18 m |

**Change the paint:** select the jet, component *Aircraft Livery*, field *Paint*. From a script: `GetComponent<AircraftLivery>().Selected = 1`.

## Requirements

| | Version tested |
|---|---|
| Unity | 6000.3 (Unity 6) or newer |
| Universal Render Pipeline | 17.x (materials are URP Lit) |
| Input System | 1.x (Active Input Handling: *Input System* or *Both*) |
| XR Interaction Toolkit | 3.x (the runtime uses its locomotion types; no samples needed) |
| XR Core Utils | comes with XR Interaction Toolkit |
| TextMesh Pro | in `com.unity.ugui` 2.x; the package includes the font and shaders it uses |
| Built-in modules | Physics, Vehicles, Terrain, Terrain Physics, Particle System, Audio |
| An XR plug-in | OpenXR (Meta Quest), or any XR provider, for the headset |

Meta Quest 3 standalone is the reference target (72 FPS, Vulkan, IL2CPP ARM64). 

## Install

**Option A — package:** *Assets › Import Package › Custom Package…* and pick `AeroSimVR_FA18InspiredJet.unitypackage` or
`AeroSimVR_F22InspiredJet.unitypackage` (both can go into one project).
Import everything (it brings the TextMesh Pro font/shaders it needs; if TMP Essentials are already in the project
Unity keeps the existing copies).

**Option B — folder:** copy the `AeroSimVR` folder into your project's `Assets`. The project tools inside it
(`Editor/*.cs`: Blender import, Quest build) compile only when OpenXR is installed. The jet itself, the runtime and
the portable tools (`Editor/Portable`) work without them. TMP Essentials must be imported (*Window › TextMeshPro ›
Import TMP Essential Resources*).

Then run **AeroSim VR › Verify Jet Install**. For each jet it checks shaders, the prefab and its
wiring, then runs a cold start and a take-off in a hidden scene, without touching your scene.

## Use

1. Make ground with a collider (a large Plane or Cube; a 3 km runway is plenty).
2. **AeroSim VR › Add FA18-Inspired Jet To Scene** or **Add F-22A Jet To Scene**: it stands on its wheels at once. (Or drag the prefab
   in and use the height from the table above.) One flyable jet per scene.
3. Press Play. The pilot is seated automatically by `CockpitPilotRig`:
   - if the scene has an XR Origin, it is moved into the cockpit (its locomotion and character controller are
     turned off and `CockpitHand` is added to its left/right controllers);
   - otherwise a minimal seated rig is built (head camera and two tracked controllers with glove markers), and other
     `MainCamera` cameras are switched off.
   To wire your own rig instead, assign it to `SeatAdjuster.origin` on the jet; the auto-seating then does nothing.
4. In the headset: press the right controller's **B** (or **R** on the keyboard in the Editor) to recenter onto the
   pilot's eye.

**Large worlds:** farther than a few kilometres from zero, displays start to flicker because positions round to millimetres. Add
`WorldOrigin` to any object and set its focus to the jet: it moves the world back while you fly. Objects marked *Batching Static* cannot move.

## Flying it

The jet spawns **cold and dark**. Start sequence (switches on the side panels, press with the trigger):

1. **BATT** on — HUD and MFDs come on (their switches start ON).
2. **APU** on — wait for 100 %.
3. Lift each engine guard, **ENG 1** and **ENG 2** on.
4. **APU** off once both engines run. **BRAKE** (parking brake) off, **NWS** on for steering.
5. Throttle up (grab the throttle, left hand), half flaps, lift the nose gently at ≈72 m/s. Stay below about 10° nose-up until
   the wheels are off: the tail touches the runway at about 13°.

| Control | How |
|---|---|
| Stick (right hand) | grab and move: pitch/roll; twist the wrist for rudder |
| Throttle (left hand) | grab and slide; past the detent = afterburner |
| Switches/buttons | point a finger and pull the trigger near them |
| Thumbsticks (fallback) | right stick pitch/roll, left stick rudder/throttle |
| Hand on the stick | thumbstick trims, its click clears the trim · trigger, A/X and B/Y are free for the project |
| Hand on the throttle | trigger speed brake (wheel brakes on the ground) · A/X nose-wheel steering on the ground · B/Y flaps · thumbstick rudder |
| Visor | flight path and horizon in every direction, speed, height, heading and G; off on the pause board |
| Displays | trigger on the top strip: other page; below it on a map: range |
| Pause, outside camera | PAUSE and VIEW behind the seat switches; a short press on the left menu button also pauses |
| Empty hands | left trigger wheel brakes · left X flaps · left Y canopy (on the ground) · left stick click speed brake · right A nose-wheel steering · right B recentre |
| Lights | left console: `EXT LT`, `LDG LT` (gear down only), `CKPT LT` off/dim/bright. Night glow follows `DayNight.Night` (0 day, 1 night), which your own sky can set |
| Seat | UP/DN and FWD/AFT rockers on the left console |

Flight control: flaps up = G-limited pitch-rate command (+7.5 g FCS, AoA limit +26°/−12°); flaps ½ or full =
approach mode (stick commands AoA around 8°). Gear transit 4 s; wings fold only on the ground.

**F-22A only — post-stall flight:** the last quarter of aft stick opens the limiter to about 60° angle of attack (below
≈¾ stick it stays a normal 33° jet). While the nose is up, stick and pedals turn the jet about its flight path. Let go
and the nose comes down by itself. The jet has no flap switch in daily use: flaps, ailerons and rudders move
automatically, also as the speed brake.

## Damage

Two layers work together:

- **Structure** — breakable parts (F/A-18 39, F-22A 44 including nose and tail). They bend, scorch and lose lift before they
  break from overstress, flutter, impacts or fire. The rest of the jet flies on with what is left.
- **Internals** — engines, fuel tanks, two hydraulic circuits, flight computer, generator and gear legs sit at their real places in
  the airframe. A hard belly landing or a torn-off cover hurts what lies near it. Results: thrust loss and engine fires (shut the
  engine down to starve the fire), fuel leaks, frozen controls without hydraulics, direct law without the flight computer,
  flickering displays, and a burning fuselage tank that finally explodes.

A failure to practise: `FailureScenario.Arm(flight, FailureKind.Engine)` (also Hydraulics, Electrical, ControlJam) strikes once after 30 s
in the air and leaves the jet flyable. By hand: `internals.Wound(internals.components[0], 0.5f, true)` (0 = first engine, 1 = lost completely), or
`flight.engines[0].Fail()`. `AircraftDamage.Crashed` and `CrashReset` tell the scene about a crash.

Landings are graded by sink rate: up to 5 m/s is fine, from 6.5 m/s legs collapse and the jet slides on its
belly in sparks, above 9.5 m/s it is a crash. Tyres overheat and burst above
130 m/s on the ground (the HUD shows ROTATE before). A crash reloads the scene after 8 s, unless your scene listens to `CrashReset`.

## Folder layout

| Folder | Contents |
|---|---|
| `Prefabs/Aircraft/FA18Inspired.prefab`, `F22Inspired.prefab` | the jets (drop one in) |
| `Runtime/` | `AeroSimVR.Runtime` assembly: Flight, Avionics, XR, Audio, World |
| `Art/`, `Materials/`, `Shaders/` | meshes, baked textures, URP materials, HUD overlay shader |
| `Configurations/` | one configuration per jet (mass, thrust, limits) |
| `Scenes/FlightTest_FA18Inspired`, `FlightTest_F22` | a flat field with a 3 km runway, ready to fly |
| `Editor/Portable/` | Add Jet To Scene, Verify Jet Install |
| `Editor/*.cs` | project tools (prefab generator from the Blender exports, Quest build); need OpenXR |

## Useful from other scripts

| What | Where |
|---|---|
| Speed, height, heading, G, on ground | `FlightModel.State` |
| Pilot commands (your own input or autopilot) | `AircraftCommandBuffer` |
| Switches (battery, engines, gear, flaps, lights, bay doors) | `AircraftSystems.SetSwitch(SwitchFunction, position)` |
| Start with running engines | `AircraftSystems.hotStart` before Play |
| A place to steer to on the map pages | `GlassDisplay.steerpoint` |
| Own text on the HUD | `HudRenderer.statusText`, `cueText`, `PriorityWarning` |
| Terrain page of the displays | works with any Unity Terrain in the scene |
| A button to leave the flight on the pause board | `SessionControls.Exit` |

## Notes

- Physics: default gravity, 50 Hz fixed timestep (Unity default) — the flight model is tuned for it.
- Logs use the `[AeroSim]` prefix (on Quest: `adb logcat -s Unity`).
- Untested beyond the reference project: other render pipelines (built-in RP will show pink materials) and other
  headsets than Quest 3.
