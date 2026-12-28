# AeroSim VR — FA18-Inspired Jet (drag-and-drop asset)

A flyable twin-engine fighter for Unity VR: a force-based flight model with a fly-by-wire flight control system,
a cold-and-dark start (battery → APU → engines), and a full cockpit you operate with tracked controllers (grab the
stick and throttle, flip switches with the trigger). It also has a collimated HUD, two MFDs and gauges,
a helmet visor display, outside cameras, landing gear, flaps, folding wings and a component damage model with breakable parts.

There are two jets, each with its own cockpit and its own package: `FA18Inspired` and the F-22A Raptor (prefab
`F22Inspired`: ±20° thrust vectoring, controlled flight to about 60° angle of attack, supercruise, internal weapon bay, 9 g,
six glass displays and a data readout). The folder also has a ready game scene, `Scenes/Sortie.unity`: menu, island, weather, missions.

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

Meta Quest 3 standalone is the reference target (72 FPS, Vulkan, IL2CPP ARM64). The jets are about 31k (F-22A) and 37k (F/A-18) triangles.

## Install

**Option A — package:** *Assets › Import Package › Custom Package…* and pick `AeroSimVR_FA18InspiredJet.unitypackage`.
Import everything (it brings the TextMesh Pro font/shaders it needs; if TMP Essentials are already in the project
Unity keeps the existing copies).

**Option B — folder:** copy the `AeroSimVR` folder into your project's `Assets`. The project tools inside it
(`Editor/*.cs`: Blender import, Quest build) compile only when OpenXR is installed. The jet itself, the runtime and
the portable tools (`Editor/Portable`) work without them. TMP Essentials must be imported (*Window › TextMeshPro ›
Import TMP Essential Resources*).

Then run **AeroSim VR › Verify Jet Install**. It checks shaders, the prefab and its wiring, then runs a cold start
and a take-off in a hidden scene, without touching your scene.

## Use

1. Make ground with a collider (a large Plane or Cube; a 3 km runway is plenty).
2. **AeroSim VR › Add FA18-Inspired Jet To Scene** (or drag `Prefabs/Aircraft/FA18Inspired.prefab` into the scene
   and put its wheels on the ground).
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
5. Throttle up (grab the throttle, left hand), half flaps, rotate at ≈72 m/s.

| Control | How |
|---|---|
| Stick (right hand) | grab and move: pitch/roll; twist the wrist for rudder |
| Throttle (left hand) | grab and slide; past the detent = afterburner |
| Switches/buttons | point a finger and pull the trigger near them |
| Thumbsticks (fallback) | right stick pitch/roll, left stick rudder/throttle |
| Hand on the stick | trigger fires · A/X next weapon, held: A/A or A/G · B/Y next target · thumbstick trims |
| Hand on the throttle | trigger speed brake (wheel brakes on the ground) · A/X flares and chaff (nose-wheel steering on the ground) · B/Y flaps · thumbstick rudder |
| Visor | target boxes in every direction; look at a target and press B/Y on the stick to choose it |
| Pause, outside camera | PAUSE and VIEW behind the seat switches; a short press on the left menu button also pauses |
| Empty hands | left trigger wheel brakes · left X flaps · left Y canopy (on the ground) · left stick click speed brake · right A nose-wheel steering · right B recentre |
| Lights | left console: `EXT LT`, `LDG LT` (gear down only), `CKPT LT` off/dim/bright. Night glow follows `DayNight.Night` (0 day, 1 night), which your own sky can set |
| Seat | UP/DN and FWD/AFT rockers on the left console |

Flight control: flaps up = G-limited pitch-rate command (+7.5 g FCS, AoA limit +26°/−12°); flaps ½ or full =
approach mode (stick commands AoA around 8°). Gear transit 4 s; wings fold only on the ground.

**Weapons (in the air only):** set MASTER ARM, then fire with the trigger of the hand that holds the stick. The load is set with `WeaponSystem.ApplyLoadout` (stations and options are on the prefab). Targets are objects with a `CombatTarget` (set its team to Hostile).

**F-22A only — post-stall flight:** the last quarter of aft stick opens the limiter to about 60° angle of attack (below
≈¾ stick it stays a normal 33° jet). While the nose is up, stick and pedals turn the jet about its flight path. Let go
and the nose comes down by itself. The jet has no flap switch in daily use: flaps, ailerons and rudders move
automatically, also as the speed brake. Press the top strip of a glass display with the trigger for its other page, below it for map range or next weapon.

## Damage

Two layers work together:

- **Structure** — breakable parts (F/A-18 39, F-22A 44 including nose and tail). They bend, scorch and lose lift before they
  break from overstress, flutter, impacts or fire. The rest of the jet flies on with what is left.
- **Internals** — engines, fuel tanks, two hydraulic circuits, flight computer, generator, radar, gun and gear legs sit at
  their real places in the airframe. A cannon round hurts only what it passes through; a missile burst hurts the near side
  most. Results: thrust loss and engine fires (shut the engine down to starve the fire), fuel leaks that make the jet
  lighter and shorten the flight, frozen controls without hydraulics, direct law without the flight computer, flickering
  displays, no radar lock, jammed gun, and a burning fuselage tank that finally explodes.

Landings are graded by sink rate: above 5.25 m/s the gear is hurt, from 7.5 m/s legs collapse and the jet slides on its
belly in sparks, above 12 m/s it is a crash. Tyres burst above 120 m/s on the ground. A crash reloads the scene after 8 s.

A failure to practise: `FailureScenario.Arm(flight, FailureKind.Engine)` (also Hydraulics, Electrical, ControlJam) strikes once after 30 s
in the air and leaves the jet flyable. `SessionState.Data.failure` chooses it from the menus.

## Folder layout

| Folder | Contents |
|---|---|
| `Prefabs/Aircraft/FA18Inspired.prefab`, `F22Inspired.prefab` | the jets (drop one in) |
| `Runtime/` | `AeroSimVR.Runtime` assembly: Flight, Avionics, XR, Combat, World, Mission |
| `Art/`, `Materials/`, `Shaders/` | meshes, baked textures, URP materials, HUD overlay shader |
| `Configurations/` | aircraft configuration asset |
| `Editor/Portable/` | Add Jet To Scene, Verify Jet Install |
| `Editor/*.cs` | project tools (prefab generator from the Blender exports, Quest build); need OpenXR |

## Notes

- Physics: default gravity, 50 Hz fixed timestep (Unity default) — the flight model is tuned for it.
- Logs use the `[AeroSim]` prefix (on Quest: `adb logcat -s Unity`).
- Untested beyond the reference project: other render pipelines (built-in RP will show pink materials) and other
  headsets than Quest 3.
