# AeroSimVR — flight systems module (F/A-18E-inspired jet)

Module owner: Mustafa Hamad (Flight Systems). Everything lives in `Assets/AeroSimVR` so the editor tools, tests and
Blender exporters use the same paths in this repository and in the development workspace.

## What is in it

| Folder | Contents |
|---|---|
| `Runtime/Flight` | Force-based flight model (`FlightModel`), aerodynamic sections (`AeroSurface`), engines, control-surface rig, gear and wing-fold animators, aircraft systems (cold start), **damage and break-up** (`AircraftDamage`, `BreakablePart`) |
| `Runtime/XR` | VR cockpit interaction: grab stick and throttle, poke switches/guards/rockers, seat adjust and recenter, controller input |
| `Runtime/Avionics` | Collimated HUD, MFD pages, gauge needles, indicator lamps |
| `Runtime/Config` | `AircraftConfig` ScriptableObject (mass, thrust, FCS, limits) |
| `Editor` | Project tools (`AeroSimVR.Editor`, compiled only when OpenXR is installed): `FA18InspiredImport` builds the aircraft prefab and the scenes from the FBX files; `QuestBuild` validates and builds Quest APKs; `AssetPackageExport`; `ProjectSetup` |
| `Editor/Portable` | Tools that ship with the jet (`AeroSimVR.Editor.Portable`): *Add FA18-Inspired Jet To Scene*, *Verify Jet Install* |
| `Tests/Editor` | 75 EditMode tests (flight model, a full cold-start-to-landing sortie, cockpit systems, damage, drag-and-drop asset, Quest setup) |
| `Art`, `Materials`, `Shaders`, `Prefabs`, `Scenes` | Jet and cockpit FBX + baked paint, materials, HUD overlay shader, `FA18Inspired.prefab`, `FlightTest_FA18Inspired`, `AircraftReview_FA18Inspired`, `QuestDeviceProof` |

`SourceModels/` (repository root, outside `Assets` so Unity does not import the .blend) holds the Blender source:
`Aircraft_B_Fighter/FA18Inspired_Airframe.blend` (airframe and cockpit) and the Python scripts that generate, paint,
split and export them. The scripts contain absolute paths of the development machine (`D:\AeroSimVR\02_Models`,
`C:\Users\Mustafa\VRFS`); change `OUT`/`DIR` before running them elsewhere.

## Requirements

Unity 6 with URP, XR Interaction Toolkit 3.x with the **Starter Assets** sample (and the XR Device Simulator sample for
desktop testing), OpenXR with Meta Quest Support, Input System, TextMesh Pro. No Meta XR SDK is needed by this code.
The XR Device Simulator sample is included under `Assets/Samples/XR Interaction Toolkit/3.7.0`; re-import it from the
Package Manager if Unity reports a version mismatch.

The module was developed and tested in Unity 6000.3.24f1. **It has not yet been opened in 6000.6.1f1** (the version
this repository uses): open the project, let it compile, then run the checks below.

## Checks

1. Window > General > Test Runner > EditMode > run `AeroSimVR.Tests` (75 tests).
2. Menu **AeroSim VR > Build > Validate Quest Setup** (IL2CPP, ARM64, Vulkan only, OpenXR loader on Android, Meta Quest
   Support, physics simulation mode FixedUpdate).
3. Play `Assets/AeroSimVR/Scenes/FlightTest_FA18Inspired.unity` (desktop XR simulator), or build it for Quest with
   **AeroSim VR > Build > Build Flight Test APK (Quest)** (the build passes its own scene list; the repository's Build
   Settings are not changed).
   With the Meta XR SDK installed next to Unity OpenXR, both ship `libopenxr_loader.so`; `Editor/QuestGradleFix.cs`
   tells Gradle to keep one copy (without it the build stops at `:launcher:mergeDebugNativeLibs`).

Regenerating the prefab or scenes: **AeroSim VR > Setup > Import FA18-Inspired Aircraft**, then **Build FA18-Inspired
Flight Test Scene** / **Review Scene** (`FA18InspiredImport`). Change the tool, not the prefab by hand. Save open
scenes first. Do **not** run *Apply Quest 3 Settings* or *Create or Open Device Proof Scene* here: this repository's
Quest settings are already correct, and those workspace tools overwrite the product name, the package id
(`com.nustseecs.vraircraftflightsim`) and the Build Settings scene list. The validator and the APK builds change
nothing (they write `Documentation/Validation/*.txt` reports at the project root).

## Using the jet in another project (drag and drop)

The jet is a self-contained asset. Two ways in:

- **Package:** `Release/AeroSimVR_FA18InspiredJet.unitypackage` → *Assets › Import Package › Custom Package…*.
  It holds the prefab with its meshes, textures and materials, the runtime scripts, the portable editor tools, the
  README and TextMesh Pro Essential Resources. Rebuild it with **AeroSim VR › Build › Export Drag-and-Drop Jet Package**.
- **Folder:** copy `Assets/AeroSimVR`. The project tools inside compile only when OpenXR is installed. The jet works
  without them.

Needs URP, Input System and XR Interaction Toolkit 3.x. Then **AeroSim VR › Verify Jet Install**, which runs a cold start
and a take-off in a hidden scene. Then **AeroSim VR › Add FA18-Inspired Jet To Scene** (needs ground with a collider)
and press Play. `CockpitPilotRig` seats the scene's XR Origin in the cockpit, or builds a seated rig when there is
none. Details: `Assets/AeroSimVR/README.md`.

## Controls (Quest Touch)

| Input | Action |
|---|---|
| Grip near the stick or throttle | Grab it (highlight + buzz in reach). Stick follows hand and wrist, twist = rudder |
| Trigger on a switch, cover, lever or rocker | Press it |
| Right thumbstick | Pitch/roll (trim while holding the VR stick) |
| Left thumbstick | X rudder / nose-wheel steering, Y throttle |
| Left thumbstick click | Speed brake out / in (air and ground; HUD shows SPD BRK) |
| Left trigger (not on a switch) | Wheel brakes |
| X / Y / A / B | Flaps step / canopy / nose-wheel steering / recenter |

Cold start: BATT (HUD and MFD switches start ON) → APU → at APU 100 % ENG 1 and ENG 2 (lift the covers) → APU off.

## Flight model notes

- Fly-by-wire: flaps up = G-limited pitch-rate command with a hands-off flight-path hold; flaps ½/full = approach mode
  (the stick commands angle of attack around 8.1°, hands-off never above 1 g, thrust sets the glide path). Flaps take
  4 s to travel and blow back above 125 m/s.
- AoA limits +26° / −12°, FCS 7.5 g, structure +9 / −4.5 g.
- There is no speed brake: at idle with the gear down, slowing from 160 m/s to the 125 m/s flap limit takes about a minute.

## Damage and break-up

The airframe is split into breakable parts: inner wings (carrying the flap and the folding outer wing), outer wings,
stabilators and vertical fins (carrying the rudder), each with its own collider and aerodynamic sections.

- Damage reduces a part's lift (down to 35 %); at zero health the part separates as a debris rigidbody, its mass
  leaves the aircraft (centre of mass shifts) and its aerodynamic sections stop acting, so the jet rolls or yaws.
- Causes: overstress above 9 g (ultimate 13.5 g tears an inner wing off at once; the right side is 3 % weaker so one
  wing fails first), overspeed flutter (dynamic pressure above 110–130 kPa), impacts on a part, and a hard fuselage
  impact (≥ 14 m/s) = crash: every part separates, the engines fail and the scene reloads after 8 s.
- Control surfaces are parts of their own: ailerons, flaps and rudders weaken when damaged, jam below 30 % health and
  are lost entirely (no control, the host panel loses their area). Panel damage also adds drag and lowers the stall
  angle; torn roots add drag; the fuselage is directionally unstable without its fins (both lost = departure); a
  one-winged jet can only be held above about 190–200 m/s.
- Landings: a touchdown sink rate above 7.5 m/s collapses the gear, more than 120 m/s on the wheels bursts the tyres
  (both a crash). The HUD shows DAMAGE; the systems MFD lists damaged, jammed and missing parts; the flight MFD shows
  STRUCT % of the weakest part.
- Device logs: `adb logcat -s Unity` shows `[AeroSim] Damage BREAK … / CRASH …` and `[AeroSim] Flight TRACE …`.

## Status

Implemented and covered by EditMode tests; flown on a Quest 3 in development builds (flight model, cockpit, HUD).
Damage/break-up, the approach mode, the moved HUD and the drag-and-drop rig have not been flown on the headset yet.
A full sortie (cold start, take-off, circuit, approach, landing, braked stop) passes as an EditMode test.
