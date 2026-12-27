# AeroSimVR — flight systems module (F/A-18E-inspired jet and F-22A)

Module owner: Mustafa Hamad (Flight Systems). Everything lives in `Assets/AeroSimVR` so the editor tools, tests and
Blender exporters use the same paths in this repository and in the development workspace.

The guide for using the jets is **`Assets/AeroSimVR/README.md`**: how to drop one into a scene, paints, controls, damage, and what
other scripts can use. This page is about the module itself.

This is the flying version of the module: both jets with everything that belongs to them, without weapons, enemies, missions or
scenery. What changed since the last push: new F-22A; F/A-18 redrawn after a three-view drawing, so it stands 35 cm higher
(2.11 m instead of 1.76 m); new cockpits, HUD and glass displays, helmet visor, gloves and grips that fit the controls, outside cameras, pause
board, exterior and cockpit lights, exhaust and vapour effects, more breakable parts, internal damage with fires and leaks,
graded landings, two paints per jet.

## What is in it

| Folder | Contents |
|---|---|
| `Runtime/Flight` | Force-based flight model (`FlightModel`), aerodynamic sections (`AeroSurface`), engines, control-surface rig, gear and wing-fold animators, aircraft systems (cold start), lights, exhaust and crash effects, paints (`AircraftLivery`), **damage** (`AircraftDamage`, `BreakablePart`, `AircraftInternals`) |
| `Runtime/XR` | VR cockpit interaction: grab stick and throttle, poke switches/guards/rockers, seat adjust and recenter, buttons that follow what the hand holds (`ContextControls`), gloves, outside camera, pause board |
| `Runtime/World` | `WorldOrigin` (optional, keeps the cockpit steady far from zero), `DayNight`, `GroundMap` (height from Unity terrains) |
| `Runtime/Avionics` | Collimated HUD, helmet visor, glass display pages, gauge needles, indicator lamps |
| `Runtime/Config` | `AircraftConfig` ScriptableObject (mass, thrust, FCS, limits) |
| `Editor` | Project tools (`AeroSimVR.Editor`, compiled only when OpenXR is installed): `FA18InspiredImport` builds the aircraft prefab and the scenes from the FBX files; `QuestBuild` validates and builds Quest APKs; `AssetPackageExport`; `ProjectSetup` |
| `Editor/Portable` | Tools that ship with the jet (`AeroSimVR.Editor.Portable`): *Add FA18-Inspired Jet To Scene*, *Add F-22A Jet To Scene*, *Verify Jet Install* |
| `Tests/Editor` | 163 EditMode tests (flight model, a full cold-start-to-landing sortie, cockpit systems, damage, drag-and-drop asset, Quest setup) |
| `Art`, `Materials`, `Shaders`, `Prefabs`, `Scenes` | Jet and cockpit FBX + baked paint, materials, shaders, `FA18Inspired.prefab`, `F22Inspired.prefab`, `FlightTest_FA18Inspired`, `FlightTest_F22`, `AircraftReview_FA18Inspired`, `QuestDeviceProof` |

`SourceModels/` (repository root, outside `Assets` so Unity does not import the .blend) holds the Blender source:
`Aircraft_B_Fighter/FA18Inspired_Airframe.blend` and `Aircraft_C_F22/F22Inspired_Airframe.blend` (airframe and cockpit each) and the Python scripts that generate, paint,
split and export them. The scripts contain absolute paths of the development machine (`D:\AeroSimVR\02_Models`,
`C:\Users\Mustafa\VRFS`); change `OUT`/`DIR` before running them elsewhere.

## Requirements

Unity 6 with URP, XR Interaction Toolkit 3.x with the **Starter Assets** sample (and the XR Device Simulator sample for
desktop testing), OpenXR with Meta Quest Support, Input System, TextMesh Pro. No Meta XR SDK is needed by this code.
The XR Device Simulator sample is included under `Assets/Samples/XR Interaction Toolkit/3.7.0`; re-import it from the
Package Manager if Unity reports a version mismatch.

The module was developed and tested in Unity 6000.3.24f1. **This version has not yet been opened in 6000.6.1f1** (the
version this repository uses): open the project, let it compile, then run the checks below.

## Checks

1. Window > General > Test Runner > EditMode > run `AeroSimVR.Tests` (163 tests); the environment tests (`FlightSim`) pass with it too.
2. Menu **AeroSim VR > Build > Validate Quest Setup** (IL2CPP, ARM64, Vulkan only, OpenXR loader on Android, Meta Quest
   Support, physics simulation mode FixedUpdate).
3. Play `Assets/AeroSimVR/Scenes/FlightTest_FA18Inspired.unity` or `FlightTest_F22.unity` (desktop XR simulator), or build it for Quest with
   **AeroSim VR > Build > Build Flight Test APK (Quest)** (the build passes its own scene list; the repository's Build
   Settings are not changed).
   With the Meta XR SDK installed next to Unity OpenXR, both ship `libopenxr_loader.so`; `Editor/QuestGradleFix.cs`
   tells Gradle to keep one copy (without it the build stops at `:launcher:mergeDebugNativeLibs`).

Regenerating the prefab or scenes: **AeroSim VR > Setup > Import FA18-Inspired Aircraft** (`FA18InspiredImport`, also the F-22A),
then the scene builders in the same menu. After an import open `Cockpit.unity` and run *Flight Sim > Environment > Set Up Cockpit Detail Levels*. Change the tool, not the prefab by hand. Save open
scenes first. Do **not** run *Apply Quest 3 Settings* or *Create or Open Device Proof Scene* here: this repository's
Quest settings are already correct, and those workspace tools overwrite the product name, the package id
(`com.nustseecs.vraircraftflightsim`) and the Build Settings scene list. The validator and the APK builds change
nothing (they write `Documentation/Validation/*.txt` reports at the project root).

## Using the jet in another project (drag and drop)

The jet is a self-contained asset. Two ways in:

- **Package:** `Release/AeroSimVR_FA18InspiredJet.unitypackage` or `Release/AeroSimVR_F22InspiredJet.unitypackage` → *Assets › Import
  Package › Custom Package…*. Each holds one jet with meshes, both paints, sounds, runtime scripts, the portable editor tools, the guide and
  TextMesh Pro Essential Resources. Rebuild both with **AeroSim VR › Build › Export Drag-and-Drop Jet Package**.
- **Folder:** copy `Assets/AeroSimVR`. The project tools inside compile only when OpenXR is installed. The jet works
  without them.

Needs URP, Input System and XR Interaction Toolkit 3.x. Then **AeroSim VR › Verify Jet Install**, which runs a cold start
and a take-off in a hidden scene. Then **AeroSim VR › Add FA18-Inspired Jet To Scene** or **Add F-22A Jet To Scene** (needs ground with a collider)
and press Play. `CockpitPilotRig` seats the scene's XR Origin in the cockpit, or builds a seated rig when there is
none. Details: `Assets/AeroSimVR/README.md`.

In this repository the team's `Cockpit.unity` already has the new F/A-18 at its new height. To try the F-22A there, put
`F22Inspired.prefab` in its place at y 2.18; scripts that look for `Cockpit_Root/FA18Inspired` by name then need the new name.

## Controls

See `Assets/AeroSimVR/README.md` (short) and `QUEST_TESTING.md` (complete table).

## Flight model notes

- Fly-by-wire: flaps up = G-limited pitch-rate command with a hands-off flight-path hold; flaps ½/full = approach mode
  (the stick commands angle of attack around 8.1°, hands-off never above 1 g, thrust sets the glide path). Flaps take
  4 s to travel and blow back above 125 m/s.
- F/A-18: AoA limits +26° / −12°, FCS 7.5 g, structure +9 / −4.5 g, speed brake.
- F-22A: 126 / 174 kN per engine, 27.1 t, 9 g; beyond 92 % aft stick the limiter opens to about 60° AoA with thrust vectoring; flaps and
  speed brake work through the control surfaces.
- All numbers are first-pass tuning after public data, not validated aircraft data.

## Damage

See the guide. Device logs: `adb logcat -s Unity` shows `[AeroSim] Damage BREAK … / CRASH …` and `[AeroSim] Flight TRACE …`.

## Status

Covered by EditMode tests, including a full sortie (cold start, take-off, circuit, approach, landing, braked stop). Both jets
were dropped into an empty scene, started cold, flown and crashed in play mode in Unity 6000.3.24f1. Earlier builds of both jets were flown on a Quest 3;
this flying-only version has not been on the headset yet.
