# AeroSim VR — unified architecture (original design)

First version 24 November 2026; section 5 updated 27 December 2026. Sections 6 to 8 show the plan of November. Target: **Meta Quest 3 standalone** (Android, Unity 6000.3.24f1, URP, OpenXR,
XR Interaction Toolkit 3.6.1). This follows `AeroSim_VR_Project_Instructions.txt`, which overrides the blueprint
PDF's PCVR target.

The design combines **behavioural evidence** from read-only studies of two flight games (VTOL VR and Nuclear
Option) with original AeroSim implementation choices. No game code, binaries,
scene data, data tables or models were used. Both games' EULAs restrict reverse engineering, so neither study went
past metadata, logs, shipped text configuration and publisher documentation.

Legend: **Done** = implemented and tested in this repo. **Next** = specified, not built. **Gap** = research
cannot answer it; needs measurement or a design decision.

## 1. Module map

```mermaid
flowchart LR
  subgraph XR[VR cockpit input — Runtime/XR]
    HAND[CockpitHand x2] --> ARB[CockpitGrabControl lease]
    ARB --> STICK[VirtualFlightStick]
    ARB --> THR[VirtualThrottle]
    BTN[ControllerFlightInput buttons/thumbsticks]
  end
  STICK & THR & BTN --> CMD[AircraftCommandBuffer]
  CMD --> FCS[FlightModel: flight control system]
  CFG[(AircraftConfig SO)] --> FCS
  FCS --> ACT[ControlSurfaceRig actuators]
  ACT --> AERO[AeroSurface sections]
  FCS --> ENG[EngineModel x N]
  AERO & ENG & GEAR[WheelColliders] --> RB[(Rigidbody)]
  RB --> STATE[AircraftState snapshot]
  STATE --> AV[Avionics: FlightDataDisplay / HUD / MFD]
  STATE --> DMG[Damage and crash — Next]
  DMG -.-> AERO
  DMG -.-> ENG
  SCN[Scenarios and failures — Next] -.-> ENG
  SCN -.-> CMD
  TER[Terrain bake — Next] --> WORLD[(World colliders)]
```

Data flows one way per fixed step: XR → commands → FCS → actuators → forces → state → displays. Avionics and damage
only read `AircraftState`. Damage writes back by lowering `AeroSurface.integrity` and failing `EngineModel`s, never by
moving transforms.

## 2. Class responsibilities (implemented)

| Class | Folder | Owns | Must not own |
|---|---|---|---|
| `CockpitHand` | Runtime/XR | Grip hysteresis (0.6/0.35), tracking validity, one held control, haptic pulses | Aircraft forces |
| `CockpitGrabControl` | Runtime/XR | Exclusive lease with generation ID, reach test, rebase hook | Flight maths |
| `VirtualFlightStick` | Runtime/XR | Relative-orientation mapping, deadband/expo, spring to neutral, visual tilt in aircraft axes | Trim, rudder |
| `VirtualThrottle` | Runtime/XR | Rail mapping `u = clamp(u0 + dot(h−h0,a)/L)`, afterburner detent haptic, position retained on release | Engine spool |
| `ControllerFlightInput` | Runtime/XR | Buttons, rudder, brakes, trim, thumbstick fallback when no VR control holds the axis | Surface angles (when a buffer exists) |
| `AircraftCommandBuffer` | Runtime/Flight | Latest pilot commands and axis ownership; discrete requests as counters | Simulation truth |
| `FlightModel` | Runtime/Flight | Fixed-step loop, FCS, aero/engine/gear force application, `AircraftState` | Input devices, rendering |
| `AeroSurface` | Runtime/Flight | Section lift/drag from local airflow, stall break, control Δα, integrity | Which actuator drives it (label only) |
| `EngineModel` | Runtime/Flight | Off/Starting/Running/ShuttingDown/Failed, first-order spool, thrust lapse, afterburner | Fuel (Next) |
| `ControlSurfaceRig` | Runtime/Flight | Command mixing to actuator angles, rate limits, visual hinge rotation | Forces |
| `Atmosphere` | Runtime/Flight | ISA density, temperature, speed of sound (0–11 km) | — |
| `FlightDataDisplay` | Runtime/Avionics | 15 Hz text from `AircraftState` on the left MFD | Physics |
| `AircraftConfig` | Runtime/Config | Per-aircraft data (Section 4) | Geometry |

## 3. Interfaces and contracts

- **Sign convention (all modules):** Unity +X right, +Y up, +Z forward. Pilot commands: pitch +1 = nose up,
  roll +1 = right wing down, yaw +1 = nose right. Rig angles: horizontal surfaces + = trailing edge up, rudders + =
  trailing edge right. Aero converts with `α_eff = α − τ·δ`.
- **Axis ownership:** `TryAcquireStick/Throttle(source)` and `Release…(source)`. Thumbstick input writes an axis only
  while it is free. A VR stick release zeroes pitch and roll (spring return); throttle release keeps its value.
- **Lease:** the hand's generation ID must match on release, so a stale release cannot drop a newer grab.
- **Timing:** input in `Update` (render rate, 72–90 Hz); `FlightModel.Step` in `FixedUpdate` (50 Hz now). The rig is
  driven inside the fixed step. Visual interpolation of surfaces is a Next item.
- **Events (current form):** engine start/stop are monotonically increasing counters consumed once per step.
  Planned typed events for the damage/scenario modules:

| Event | Payload | Producer → consumers |
|---|---|---|
| `ControlChanged` | control id, requested, accepted, actual, reason | XR controls → avionics, tutorial |
| `EngineStateChanged` | engine index, old, new, cause | EngineModel → avionics, audio, scenarios |
| `StallWarning` | on/off, AoA | FlightModel → avionics, haptics |
| `OverstressEvent` | g, structure health | FlightModel → damage, avionics |
| `ComponentDamaged` | section id, health, cause (impulse/load/failure) | Damage → FlightModel, avionics |
| `ComponentDetached` | section id, impulse, debris handle | Damage → FlightModel (mass/inertia), crash camera |
| `ScenarioStep` | scenario id, step, outcome | Scenario → UI, telemetry |

## 4. ScriptableObject schemas

**`AircraftConfig`** (implemented; provisional SI tuning values, not real aircraft data):
id, displayName, notes, designConfirmed, visualPrefab; engineCount, massKg, wingAreaSquareMetres,
maxThrustPerEngineNewtons, centreOfMassMetres, inertiaKgM2 (pitch, yaw, roll); afterburnerThrustFactor,
afterburnerThreshold, spoolUpSeconds, spoolDownSeconds, idleSpool, thrustAtMachOne; assistedControl,
maxPitchRateDegPerSec, maxRollRateDegPerSec, pitchRateKp, pitchRateKi, rollRateKp, yawDamping,
controlFadeDynamicPressure, aoaLimitDegrees; maxBrakeTorqueNm, noseWheelMaxSteerDegrees, noseWheelSteerFadeSpeed;
positiveGLimit, negativeGLimit.

FA18Inspired values: 15,000 kg; 2 × 50 kN dry × 1.6 afterburner; inertia (205k, 230k, 31k) kg·m²; CG z = +0.2 m;
22°/s pitch and 160°/s roll at full stick; AoA limiter onset 22°; +7.5 / −3 g.

**Per-section data** lives on the prefab (`AeroSurface`), because it depends on geometry: area, lift slope,
stall angle, CD0, induced-drag k, control label, effectiveness τ, integrity. FA18Inspired has 9 sections: inboard and
outboard wing panels per side (flap/aileron), stabilators (τ = 1), canted fins (rudder) and a body/LEX section.

**Next schemas:** `DamageProfile` (section list, health, load and impulse thresholds, detach mass, debris prefab,
pool size 6), `ScenarioDefinition` (spawn, steps, scripted failures, pass criteria), `MapRecipe` (as in VTOL VR
study report 07 §8), `CockpitControlProfile` (deadband, expo, max angles, tap window, tracking grace).

## 5. Second aircraft

Done (December 2026): the F-22A uses the same components with its own `AircraftConfig`, `AeroSurface` layout and cockpit.
`FA18InspiredImport.Specs.cs` holds everything that differs between the jets (`Hornet`, `Raptor`). Post-stall control is a
config value (`postStallAoaDegrees`, 0 = off, as on the F/A-18). Damage has two layers: `AircraftDamage` (breakable parts,
landings) and `AircraftInternals` (engines, tanks, hydraulics, flight computer, generator, gear legs, fires, leaks).

## 6. Implementation order

1. **Done:** command buffer, FCS, aero sections, engines, wheels, grab stick/throttle, cockpit model, flight test scene.
2. **Next:** ground polish (taxi feel, brake/steer tuning, gear retraction with `GearLever`), fuel and mass change.
3. Cockpit switches: battery/APU/engine start sequence with `MaintainedSwitch`, `MomentaryButton`, power-aware avionics.
4. HUD (pitch ladder, flight-path marker) and MFD pages; render-texture budget on Quest.
5. Damage: section health, overstress and impulse thresholds, detachment that changes aero and mass, pooled debris.
6. Terrain: seed-based baked heightmap tiles and an airport, replacing the flat test field.
7. Scenarios: guided cold start, takeoff/landing, engine failure, structural damage.
8. Second aircraft, once the user chooses it. Then device profiling and optimisation.

## 7. Tests

EditMode, 20 passing (see `Documentation/Validation/EditorTests.json`):
- **Flight:** aero curves, ISA, engine spool/afterburner/failure; holding on brakes; full-power takeoff within
  3 km followed by a stable hands-off climb; pitch, roll and yaw response signs; AoA limiter.
- **Cockpit:** grab mapping signs and no jump at grab; rail mapping; stick and throttle visuals move in aircraft axes
  at an arbitrary attitude.
- **Earlier:** model scale and budget, materials, control-surface directions, controller mapping, scene seating,
  Quest settings.

**Planned:** PlayMode grab with simulated devices (lease contention, tracking loss), landing on the runway, engine-out
asymmetric thrust, detachment changes roll moment, and Quest frame-time capture (72 FPS target).

## 8. Research gaps and assumptions

- **Gap:** neither game's coefficients, gains, grab timers or damage thresholds are known; both EULAs ruled out
  binary inspection. All values here are original tuning, to be checked by the black-box experiments in each study
  (VTOL VR report 08; Nuclear Option Evidence_Log and spec).
- **Gap:** Ifrit handling numbers and Nuclear Option's airframe overstress behaviour are unobserved locally.
- **Assumption:** rate-command FBW with attitude hold when the stick is centred matches the "VTOL VR-like"
  accessible feel the user asked for. This is a design choice, not a recovered algorithm.
- **Design (2026-11-25):** the rate command is G-limited — full stick asks for q = (n_lim − cosθ·cosφ)·g/V capped at
  `maxPitchRateDegPerSec`, with load-factor feedback above `fcsGLimit` and AoA command limiting over the last 4°
  before `aoaLimitDegrees`. Energy loss in hard turns comes from the per-surface induced drag (k·CL²), the
  high-AoA separation term (1.3·sin²α) and transonic wave drag; it is emergent, not scripted. Both studies only
  support this qualitatively (FBW over-G/AoA protection; turn performance falling with weight).
- **Assumption:** 50 Hz fixed step is adequate; it has not been profiled on Quest 3.
- **Assumption:** WheelCollider ground model; aircraft-specific tyre friction is approximate.
- **Not verified on device:** controller binding on the OpenXR Touch profile, grab feel, haptics, frame time.
