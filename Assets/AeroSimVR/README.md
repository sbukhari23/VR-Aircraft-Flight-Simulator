# AeroSim VR — FA18-Inspired Jet (drag-and-drop asset)

A flyable twin-engine fighter for Unity VR: a force-based flight model with a fly-by-wire flight control system,
a cold-and-dark start (battery → APU → engines), and a full cockpit you operate with tracked controllers (grab the
stick and throttle, flip switches with the trigger). It also has a collimated HUD, two MFDs and gauges,
landing gear, flaps, folding wings and a component damage model with breakable parts.

## Requirements

| | Version tested |
|---|---|
| Unity | 6000.3 (Unity 6) or newer |
| Universal Render Pipeline | 17.x (materials are URP Lit) |
| Input System | 1.x (Active Input Handling: *Input System* or *Both*) |
| XR Interaction Toolkit | 3.x (the runtime uses its locomotion types; no samples needed) |
| XR Core Utils | comes with XR Interaction Toolkit |
| TextMesh Pro | in `com.unity.ugui` 2.x; the package includes the font and shaders it uses |
| An XR plug-in | OpenXR (Meta Quest), or any XR provider, for the headset |

Meta Quest 3 standalone is the reference target (72 FPS, Vulkan, IL2CPP ARM64). The jet is ≈24.7k triangles.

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
| Buttons | left X flaps step · left Y canopy · left trigger brakes · left stick click speed brake · right A nose-wheel steering |
| Seat | UP/DN and FWD/AFT rockers on the left console |

Flight control: flaps up = G-limited pitch-rate command (+7.5 g FCS, AoA limit +26°/−12°); flaps ½ or full =
approach mode (stick commands AoA around 8°). Gear transit 4 s; wings fold only on the ground.

## Damage

14 breakable parts (wings, outer wings, ailerons, flaps, fins, rudders, stabilators). Parts break from overstress
(> ≈13.5 g), flutter at high dynamic pressure, and impacts. A crash (fuselage impact ≥ 14 m/s) reloads the active
scene after 8 s. The HUD shows DAMAGE and the systems MFD lists damaged, jammed and missing parts.

## Folder layout

| Folder | Contents |
|---|---|
| `Prefabs/Aircraft/FA18Inspired.prefab` | the jet (drop this in) |
| `Runtime/` | `AeroSimVR.Runtime` assembly: Flight, Avionics, XR |
| `Art/`, `Materials/`, `Shaders/` | meshes, baked textures, URP materials, HUD overlay shader |
| `Configurations/` | aircraft configuration asset |
| `Editor/Portable/` | Add Jet To Scene, Verify Jet Install |
| `Editor/*.cs` | project tools (prefab generator from the Blender exports, Quest build); need OpenXR |

## Notes

- Physics: default gravity, 50 Hz fixed timestep (Unity default) — the flight model is tuned for it.
- Logs use the `[AeroSim]` prefix (on Quest: `adb logcat -s Unity`).
- Untested beyond the reference project: other render pipelines (built-in RP will show pink materials) and other
  headsets than Quest 3.
