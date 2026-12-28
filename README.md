# VR Aircraft Flight Simulator

CS-365 Virtual and Augmented Reality (Fall 2026), NUST SEECS, BESE-14-A. Group project.

A standalone VR jet simulator for Meta Quest 3: walk around the aircraft on the apron, board the cockpit, start up, taxi, take off, fly and land, with failure scenarios and a debrief.

## Tech stack

| Item | Choice |
|---|---|
| Engine | Unity 6.6.1f1 (everyone must use this exact version) |
| Render pipeline | URP (forward, baked lighting) |
| XR | OpenXR plugin + XR Interaction Toolkit |
| Target | Meta Quest 3 (Android, ARM64), 72 FPS target, 60 FPS floor |
| Audio | Meta XR Audio SDK (HRTF spatialization) |

## Scenes

| Scene | Purpose |
|---|---|
| MainMenu | Settings, calibration |
| SelectionMenu | Scenario, weather, failure type |
| Cockpit | Persistent interaction space, loaded additively |
| Airport | Apron walk-around (teleport), taxi, takeoff, landing |
| Terrain | Cruise and navigation |
| Sortie (`Assets/AeroSimVR/Scenes`) | Missions: island base, briefing, enemies |

## Folder layout (Assets/_Project)

| Folder | Contents |
|---|---|
| Scenes | The five scenes above |
| Scripts/Flight | Flight model, flight control system, failures |
| Scripts/Cockpit | Grab interactions, avionics, HUD, tooltips, haptics |
| Scripts/Environment | Scene loading, LOD, culling helpers |
| Scripts/Audio | Spatial audio layers |
| Scripts/Core | SessionState, walkthrough, shared utilities |
| Art/Models/Cockpit | Cockpit control FBX models and textures |
| Prefabs, Materials, Audio, UI | As named |

Keep third-party packages and Asset Store imports outside _Project.

### Flight systems module: Assets/AeroSimVR

Two flyable jets, an F/A-18E-inspired one and an F-22A (flight model, fly-by-wire, damage and break-up, VR cockpit, HUD/displays, Quest build
tools, EditMode tests), with weapons, enemies, missions and an island base, live in `Assets/AeroSimVR` as one self-contained module, with their Blender sources in
`SourceModels/` and its documentation in `Docs/AeroSimVR/`. To use a jet, start with `Assets/AeroSimVR/README.md`. It keeps its own
folder so its editor tools, tests and exporters use the same paths as the module's development workspace; scripts can
move into `_Project/Scripts/Flight` later without changing behaviour.

## Team and module ownership

| Member | Module | Main folders |
|---|---|---|
| Mustafa Hamad | Flight Systems | Scripts/Flight |
| Muhammad Sohaib Sarwar | Cockpit Interaction | Scripts/Cockpit, UI |
| Muhammad Sohaib Akhtar | Environments and Performance | Scenes (Airport, Terrain), Scripts/Environment |
| Syed Muneeb Ur Rehman Bukhari | Audio and Integration | Scripts/Audio, Scripts/Core |

## Getting started

| Step | What to do |
|---|---|
| 1 | Install Git and Git LFS, then run: git lfs install |
| 2 | Clone: git clone https://github.com/sbukhari23/VR-Aircraft-Flight-Simulator.git |
| 3 | Unity Hub > Add > Add project from disk > select the cloned folder |
| 4 | Open with Unity 6.6.1f1 and the Android Build Support module installed |

## Git rules

| Rule | Why |
|---|---|
| Work on a branch per feature (e.g. flight/throttle-joint) and open a pull request into main | Keeps main always runnable |
| Only one person edits a given scene at a time; tell the group before you open a shared scene | Scene merges are painful |
| Build your work as prefabs and drop them into scenes | Prefabs merge far more cleanly than scenes |
| Always commit .meta files together with their assets | Missing .meta files break references |
| Pull before you start, push when you stop | Fewer conflicts |
