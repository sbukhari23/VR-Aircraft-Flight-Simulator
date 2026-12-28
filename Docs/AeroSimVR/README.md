# AeroSimVR — flight systems module (F/A-18E-inspired jet and F-22A)

Module owner: Mustafa Hamad (Flight Systems). Everything lives in `Assets/AeroSimVR` so the editor tools, tests and
Blender exporters use the same paths in this repository and in the development workspace.

The guide for using the jets is **`Assets/AeroSimVR/README.md`**: how to drop one into a scene, paints, controls, damage, and what
other scripts can use. This page is about the module itself.

This branch holds the **full game**: both jets, weapons, enemy jets and air defences, missions, the island with the main base, and the
connection to the team's menus, airport and terrain. The flying-only jets are on `flight/jets-fa18-f22`.

New since the last push: weapons (AIM-9X, AIM-120, AGM-65, GBU-32/38/39, MK 82, gun) with a loadout board, enemy and friendly jets,
missions with a briefing, a practice range near the airport, changing jet and weapons in a hangar after landing, one world without a fade
after take-off, real runway lights and markings on both bases, three levels for every failure, the guide also after a skip or a respawn,
and a much smaller app.

## What is in it

| Folder | Contents |
|---|---|
| `Runtime/Flight` | Force-based flight model (`FlightModel`), aerodynamic sections (`AeroSurface`), engines, control-surface rig, gear and wing-fold animators, aircraft systems (cold start), lights, exhaust, practice failures (`FailureScenario`), **damage** (`AircraftDamage`, `BreakablePart`, `AircraftInternals`) |
| `Runtime/XR` | VR cockpit interaction: grab stick and throttle, poke switches/guards/rockers, seat adjust and recenter, buttons that follow what the hand holds (`ContextControls`), gloves, outside camera, pause board |
| `Runtime/World` | `WorldOrigin` (optional, keeps the cockpit steady far from zero), `DayNight`, weather, clouds, terrain, scene lamps |
| `Runtime/Combat` | Weapons, missiles and bombs, launch zones, gun, flares and chaff, targets, enemy jets and air defences |
| `Runtime/Mission` | Briefing and loadout boards, missions, radio, starting on foot in the hangar, hangar service |
| `Runtime/Avionics` | Collimated HUD, helmet visor, glass display pages, gauge needles, indicator lamps |
| `Runtime/Config` | `AircraftConfig` ScriptableObject (mass, thrust, FCS, limits) |
| `Editor` | Project tools (`AeroSimVR.Editor`, compiled only when OpenXR is installed): `FA18InspiredImport` builds the aircraft prefab and the scenes from the FBX files; `QuestBuild` validates and builds Quest APKs; `AssetPackageExport`; `ProjectSetup` |
| `Editor/Portable` | Tools that ship with the jet (`AeroSimVR.Editor.Portable`): *Add FA18-Inspired Jet To Scene*, *Add F-22A Jet To Scene*, *Verify Jet Install* |
| `Tests/Editor` | EditMode tests (flight model, weapons, combat, missions, world, a full cold-start-to-landing sortie, cockpit systems, damage, drag-and-drop asset, Quest setup) |
| `Art`, `Materials`, `Shaders`, `Prefabs`, `Scenes` | Jet and cockpit FBX + baked paint, materials, shaders, `FA18Inspired.prefab`, `F22Inspired.prefab`, `Sortie` (island and missions), `FlightTest_FA18Inspired`, `AircraftReview_FA18Inspired`, `QuestDeviceProof` |

`SourceModels/` (repository root, outside `Assets` so Unity does not import the .blend) holds the Blender source:
`Aircraft_B_Fighter/FA18Inspired_Airframe.blend` and `Aircraft_C_F22/F22Inspired_Airframe.blend` (airframe and cockpit each) and the Python scripts that generate, paint,
split and export them. `Terrain` and `Audio` hold the scripts for the island, the effect sounds and the radio lines (computer voices). The scripts contain absolute paths of the development machine (`D:\AeroSimVR\02_Models`,
`C:\Users\Mustafa\VRFS`); change `OUT`/`DIR` before running them elsewhere.

## Requirements

Unity 6 with URP, XR Interaction Toolkit 3.x with the **Starter Assets** sample (and the XR Device Simulator sample for
desktop testing), OpenXR with Meta Quest Support, Input System, TextMesh Pro. No Meta XR SDK is needed by this code.
The XR Device Simulator sample is included under `Assets/Samples/XR Interaction Toolkit/3.7.0`; re-import it from the
Package Manager if Unity reports a version mismatch.

The module was developed and tested in Unity 6000.3.24f1. **This version has not yet been opened in 6000.6.1f1** (the
version this repository uses): open the project, let it compile, then run the checks below.

## Checks

1. Window > General > Test Runner > EditMode > run `AeroSimVR.Tests` and the environment tests (`FlightSim`): 311 tests, all pass in 6000.3.24f1.
2. Menu **AeroSim VR > Build > Validate Quest Setup** (IL2CPP, ARM64, Vulkan only, OpenXR loader on Android, Meta Quest
   Support, physics simulation mode FixedUpdate).
3. Play `Assets/_Project/Scenes/MainMenu.unity` (desktop XR simulator), or build the app with **AeroSim VR > Build > Build Release APK
   (Quest)** (the build passes its own scene list and writes its size and its largest assets to `Documentation/Validation/LastBuild.txt`).
   *Build Development APK (Quest)* is for the profiler. `Assets/_Project/link.xml` keeps our own code when code stripping is raised
   (the workspace uses *Medium*, this repository still its own setting).

Regenerating the prefab or scenes: **AeroSim VR > Setup > Import FA18-Inspired Aircraft** (`FA18InspiredImport`, also the F-22A),
then the scene builders in the same menu. After an import open `Cockpit.unity` and run *Flight Sim > Environment > Set Up Cockpit Detail Levels*. Change the tool, not the prefab by hand. Save open
scenes first. Do **not** run *Apply Quest 3 Settings* or *Create or Open Device Proof Scene* here: this repository's
Quest settings are already correct, and those workspace tools overwrite the product name, the package id
(`com.nustseecs.vraircraftflightsim`) and the Build Settings scene list. The release build uses a package id of its own while it builds; the
validator and the builds otherwise change nothing (they write `Documentation/Validation/*.txt` reports at the project root).

## Using the jet in another project (drag and drop)

The jet is a self-contained asset. Two ways in:

- **Package:** `Release/AeroSimVR_FA18InspiredJet.unitypackage` or `Release/AeroSimVR_F22InspiredJet.unitypackage` → *Assets › Import
  Package › Custom Package…*. These are the **flying-only** jets, for other projects; do not import them here, they would replace the full ones. Each holds one jet with meshes, both paints, sounds, runtime scripts, the portable editor tools, the guide and
  TextMesh Pro Essential Resources. Rebuild both with **AeroSim VR › Build › Export Drag-and-Drop Jet Package**.
- **Folder:** copy `Assets/AeroSimVR`. The project tools inside compile only when OpenXR is installed. The jet works
  without them.

Needs URP, Input System and XR Interaction Toolkit 3.x. Then **AeroSim VR › Verify Jet Install**, which runs a cold start
and a take-off in a hidden scene. Then **AeroSim VR › Add FA18-Inspired Jet To Scene** or **Add F-22A Jet To Scene** (needs ground with a collider)
and press Play. `CockpitPilotRig` seats the scene's XR Origin in the cockpit, or builds a seated rig when there is
none. Details: `Assets/AeroSimVR/README.md`.

In this repository both jets are chosen in the selection menu; `Cockpit.unity` holds the F/A-18 and `AircraftSelector` puts the other jet in its place.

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

Covered by EditMode tests, including a full sortie (cold start, take-off, circuit, approach, landing, braked stop). Menu flights from the
airport and an island mission were played in the editor in Unity 6000.3.24f1, and earlier builds of the full game were flown on a Quest 3. Not yet done:
opening this branch in 6000.6.1f1, and trying the smaller release build and the failure levels on the headset.
