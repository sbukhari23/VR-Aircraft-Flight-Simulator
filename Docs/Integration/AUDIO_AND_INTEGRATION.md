# Audio and Integration

**Owner:** Syed Muneeb Ur Rehman Bukhari · Assignment 2, Table 5: spatial audio, walkthrough, SessionState, testing, documentation
**Base branch for all new work:** `integration-jets` (contains every module). Testing: see `TEST_PLAN.md`.

---

## 1. Where things are

| Area | Folder | Lives in |
|---|---|---|
| Aircraft audio | `Assets/AeroSimVR/Runtime/Audio/` | Components on the jet prefabs (FA18Inspired, F22Inspired) |
| Audio clips | `Assets/AeroSimVR/Audio/` (aircraft), `Assets/_Project/Audio/` (walkthrough chime) | |
| Session, scene flow, bindings | `Assets/_Project/Scripts/Core/` | Created automatically at startup |
| Walkthrough | `Assets/_Project/Scripts/Walkthrough/` | `Walkthrough` object in `Airport.unity` |

**Rule used everywhere:** these systems only *read* other modules (the jet's `AircraftSystems`, `EngineModel`,
`FlightModel`, `CockpitPilotRig`, `SeatAdjuster`). They never edit flight code, so modules stay independent.

---

## 2. Spatial audio (report §3.2.3)

All sources are 3D (`spatialBlend` 1, `spatialize` on). The **Meta XR Audio SDK** (`com.meta.xr.sdk.audio` 209.0.0,
from Meta's scoped registry) is installed and selected in Project Settings › Audio › Spatializer Plugin, so every source
gets HRTF spatialisation. Own-aircraft sources have Doppler off; the fly-by aircraft has it on.

| Component | Layer | Driven by | Behaviour |
|---|---|---|---|
| `AircraftAudio` | Engine + APU | `EngineModel.State/Spool`, `AircraftSystems.ApuSpool` | Per engine: start one-shot (max 22 s), idle loop, optional high/afterburner/shutdown; pitch and volume follow RPM; sources 2.5 m behind the seat |
| `CockpitControlAudio` | Switch clicks | `AircraftSystems.SwitchChanged`, guard `IsOpen`, button/rocker `PressedBy` | Click at each control's position; guard close plays lower; silent for 0.5 s after load |
| `AirflowAudio` | Airflow | `FlightModel.State.airspeed`, speed brake, canopy | Silent below 12 m/s, full at 250 m/s; louder with speed brake out or canopy open |
| `WarningAudio` | Warnings | `State.stallWarning`, `AircraftDamage.AnyDamage/Crashed` | Stall horn (0.2 s delay), master caution, crash impact; play from the HUD warning panel |
| `EnvironmentAudio` | Environment | Height above ground (raycast), canopy, battery | Airport ambience fades out 30–600 m; tower radio every 15–40 s below 1500 m, only in scenes without `RadioChannel` |
| `FlightRadio` + `RadioChannel` (Mustafa) | Radio calls | Battery, engines, position to the runway, weapons, damage, fuel | Ground, tower, own calls, range and other traffic in every flight; one call at a time, urgent ones first; subtitles. Lines in `Resources/RadioKit.asset` (menu *AeroSim VR › Setup › Build Radio*) |
| `PressurizationAudio` | Cabin pressure | Bleed air, canopy, vertical speed | Quiet vent hiss when pressurised; louder in climbs/dives; silent with canopy open |
| `FlybyAircraft` | Doppler | Its own movement | AI jet at 150 m/s, Doppler level 1.0, every 20–35 s. **Airport scene** (`Audio/AI_Flyby`): between apron and runway (x = 150 m, 60 m up, above the 34 m tower), first pass after 25 s, heard at about 0.24 from the apron. FlightTest scenes: 60 m off the runway, 40 m up |
| `CabinAcoustics` (Mustafa) | Canopy/helmet filter | Canopy state, outside camera | Outside sounds at 0.36 volume / 1.5 kHz low-pass with canopy closed, 0.75 / 12 kHz open, full from the outside camera |

**Replacing a placeholder sound:** save the new file over the old one with the **same file name**. Unity keeps the
reference, so no component needs changing. Placeholders: wind, warnings, ambience, radio, hiss, chime (generated);
engine idle, APU, start and the clicks are recordings.

---

## 3. SessionState (report §2.3)

`SessionState.Instance.Data` is one persistent object, created before the first scene, kept across scene changes and
saved as JSON on every active-scene change, on pause and on quit. The previous save is kept as a backup.

| Group | Fields |
|---|---|
| Calibration | `seatOffset`, `eyeHeightOffset` (reserved) |
| Comfort | `vignette` (reserved: the rig has no vignette; default comfort is teleport + snap turn), `snapTurn`, `snapTurnDegrees`, `smoothMove` (off by default), `masterVolume`, `haptics` |
| Scenario | `scenarioId`, `weather`, `failure`, `timeOfDay` (used by Akhtar's lighting) |
| View | `view` (set by the walkthrough at each viewpoint and on boarding) |
| Aircraft | `aircraftId`, `enginesRunning`, `airborne` |

```csharp
var s = FlightSim.Core.SessionState.Instance;
s.Data.timeOfDay = FlightSim.Core.TimeOfDay.Dusk;   // read on the next scene load
FlightSim.Core.SessionState.Loaded += data => { /* react when a save is restored */ };
```

File: `%USERPROFILE%\AppData\LocalLow\NUST SEECS BESE-14-A\VR Aircraft Flight Simulator\session.json`.

### SessionBindings: what each setting actually changes

| Setting / state | Direction | Target |
|---|---|---|
| `snapTurn`, `snapTurnDegrees`, `smoothMove` | session → rig | XRI `ControllerInputActionManager` (smooth turn / smooth motion) and `SnapTurnProvider.turnAmount` |
| `masterVolume` | both ways | `SessionControls.Volume` (the jet's pause board), which sets `AudioListener.volume`. Default 0.7 |
| `failure` | session → jet | `FailureScenario` on the jet (see below) |
| `haptics` | session → walkthrough | `WalkthroughGuide.hapticAmplitude` (the jet's own switch pulses are separate) |
| `seatOffset` | both ways | Jet's `SeatAdjuster` (restored once per load, then copied back) |
| `enginesRunning`, `airborne` | jet → session | `AircraftSystems`, `FlightModel` |

Settings apply within 0.5 s of changing, also to controllers that are not tracked yet.
**Not wired yet (no consumer):** `weather`.

The pause board's way out leads to the main menu (`SessionControls.Exit`), unless a scene sets its own.

### Failure to practise (`failure` + `FailureScenario`)

Chosen in the Selection Menu ("Failure", default None) with a level in the row below ("How bad", `failureSeverity`, default Medium). It
strikes once per flight, after 30 seconds in the air; touching the ground starts the count again. The jet can be flown in every case.

| `FailureType` | Low | Medium | High |
|---|---|---|---|
| `EngineFailure` | One engine (left or right by chance) stops | The other one loses power and its afterburner | The other one catches fire: expect to glide |
| `HydraulicFailure` | One circuit lost, slower controls | The other circuit is weak: slow controls | The pressure drains away until the controls hardly move |
| `ElectricalFailure` | The displays flicker | Displays dark most of the time, no radar | All displays dark, no radar, slow controls |
| `ControlSurfaceJam` | One aileron sticks where it is | One aileron runs to half: the jet rolls | One aileron runs to its stop, a rudder jams |

The HUD names it for ten seconds (ENGINE, HYD, GEN, JAM) and the damage and caution pages keep it.

### Aircraft choice (`AircraftCatalog` + `AircraftSelector`)

`Resources/FlightSim/AircraftCatalog.asset` lists the jets the player can choose: `FA18Inspired` (default) and
`F22Inspired`. When the Cockpit scene loads, `AircraftSelector` spawns the jet named in `SessionState.Data.aircraftId`
in place of the scene's F/A-18 (same pose, auto-seat off) and points Akhtar's `EnvironmentSwitch` at it. The Cockpit
scene file is not changed. Both jets work with the walkthrough (same control names).

```csharp
// Selection Menu: list catalog.aircraft (displayName), then on choice:
FlightSim.Core.SessionState.Instance.Data.aircraftId = "F22Inspired";
FlightSim.Core.SceneFlow.Instance.EnterEnvironment(FlightSim.Core.SceneFlow.Airport);
```

---

## 4. SceneFlow (scene loading)

Never call `SceneManager.LoadScene` directly. SceneFlow fades, saves the session and recovers from failures.

```csharp
using FlightSim.Core;
SceneFlow.Instance.GoTo(SceneFlow.MainMenu);              // menus: single load
SceneFlow.Instance.EnterEnvironment(SceneFlow.Airport);   // Cockpit + Airport (additive, async)
SceneFlow.Instance.EnterEnvironment(SceneFlow.Terrain);   // Cockpit stays, world swaps
SceneFlow.Instance.RestartEnvironment(SceneFlow.Airport); // fresh Cockpit, e.g. after a crash (added by Akhtar)
```

If a scene cannot load, the last good session is restored and the flow returns to the last working environment (never
to the Cockpit alone), or to the Main Menu. `ScreenFader` is a black quad that follows the camera (screen-space UI is
invisible in VR). Akhtar's `EnvironmentSwitch` freezes time while no world is loaded and switches to Terrain at 500 m.

---

## 5. Guided walkthrough

A rule-based state machine (`WalkthroughGuide`): one step at a time, and each step finishes only when the real action
has happened (standing on a pad, seated, a switch on in `AircraftSystems`), never on a button press alone.

| Part | Steps |
|---|---|
| Airport (standing) | 1 Welcome + how to teleport · 2 nose (front pad) · 3 left wing · 4 engines (rear) · 5 right wing · 6 board (amber pad) |
| Cockpit (seated) | 7 centre view (B) · 8 BATT · 9 APU (live %) · 10–11 engine covers and switches · 12 wait for engines · 13 APU off, brake off, NWS on · 14 throttle: ends when the jet rolls |

| Script | Role |
|---|---|
| `WalkthroughGuide` | State machine, airport steps, panel placement, chime + vibration, skip (hold right stick click 2 s) |
| `CockpitWalkthroughSteps` | Adds steps 7–14 (`IWalkthroughSteps`); finds controls by name (`SW_Battery`, `GRD_Eng1`, `BTN_NWS`…) |
| `WalkthroughPanel` | World-space panel built at runtime: counter, title, body, hint, skip note |
| `WalkthroughBeacon` | Bobbing arrow + pulsing ring on the target |
| `BoardingPad` | On teleport: fade, `CockpitPilotRig.SeatPilot()`, fade back; sets `view = Cockpit` |

**HCI decisions:** one instruction per step with a step counter; short plain-language text; panel world-locked (never
head-locked) and placed beside the line of sight (lower-left when standing, right of the HUD when seated); arrow on the
exact target, small next to switches; chime + vibration on success; skip always available (a hold, so not by accident);
teleport-only movement with a fade when boarding. Every placement was checked from the player's view and corrected
(panel over the jet, cut-off hint, hidden boarding arrow, arrow covering the switch).

**Adding steps:** create a component implementing `IWalkthroughSteps` on the `Guide` object and call
`guide.AddSteps(...)` in `AddTo`. A `Step` has `title`, `body`, `hint`, optional `liveHint`, `target`, `isDone`,
`dwellSeconds`, `onDone`.

**Scope kept out on purpose (MoSCoW "won't" for this round):** tooltips on every control (Sohaib Sarwar), taxi and
takeoff tutorial, voice narration, translations.

---

## 6. Main menu, selection and settings

Scenes: `MainMenu.unity` -> `SelectionMenu.unity` -> Airport (through `SceneFlow`). Scripts in `Assets/_Project/Scripts/UI/`.

- `MenuKit.cs`: builds world-space XR canvases in code (page, text, button, segmented choice, stepper). Ray + trigger via `TrackedDeviceGraphicRaycaster` and `XRUIInputModule`. Panel is world-locked 2 m in front of the player; buttons are 84 px tall (large targets); the selected option is amber.
- `MainMenuScreen.cs`: Start flight, Settings, Quit. Settings: Turning (Snap/Smooth), Snap angle (15-90 deg), Walk with stick (Off = teleport only), Volume (0-100%), Vibration, Reset seat position. Every change is written to `SessionState` and saved at once; `SessionBindings` applies it in the next scene.
- `SelectionMenuScreen.cs`: Aircraft (from `AircraftCatalog`), Time of day (Day/Dusk), Mode (Guided start / Free flight), Weapons, Failure and How bad. Fly saves and calls `SceneFlow.EnterEnvironment(Airport)`. Free flight sets `scenarioId = "free"` and `WalkthroughGuide` does not start.
- Both menu scenes use the XR Origin with locomotion turned off, so the player stands still while choosing.

## 7. Integration history

| Branch | Contents |
|---|---|
| `audio` → `audio-airflow` → `audio-warnings` → `audio-environment` → `audio-doppler` → `audio-pressurization` | Audio layers, stacked (all touch the jet prefab) |
| `session-state` | SessionState, SceneFlow, ScreenFader |
| `walkthrough` → `walkthrough-viewpoints` | Airport set-up, then the full guided walkthrough (on top of Akhtar's `env-airport`) |
| `integration-jets` | Merge of `walkthrough-viewpoints` with Mustafa's `flight/jets-fa18-f22`: no conflicts, walkthrough unchanged |
| `session-bindings` | SessionBindings, fly-by aircraft in the Airport scene (`Audio` root object), this documentation and the test plan |
| `audio-spatializer` | Meta XR Audio SDK as spatializer, aircraft choice (catalog + selector) |

Compile fixes made for Unity 6000.6 in Mustafa's module: `GetInstanceID` → `GetHashCode` (grab tie-break),
`enableWordWrapping` → `textWrappingMode`.
