# Test Plan: Audio, Integration and Walkthrough

**Owner:** Syed Muneeb Ur Rehman Bukhari (Audio and Integration, Assignment 2 Table 5)
**Branch tested:** `integration-jets` / `session-bindings` · Unity 6000.6.1f1 · last updated 27 Dec 2026

This plan covers three things: the full end-to-end flow, the systems owned by Audio and Integration, and the
real-user validation that the XR guidelines require ("validate with user to overcome developer bias").
Environment performance tests are in `Docs/Environments/PERFORMANCE.md` (Sohaib Akhtar).

---

## 1. How to run

| Where | How |
|---|---|
| Editor | Open `Assets/_Project/Scenes/Airport.unity` and press Play. Akhtar's `PlayFromEnvironment` enters through SceneFlow (Cockpit + Airport). Wait about 20 s after pressing Play before using editor tools: commands sent during the reload can start a broken session. |
| Quest 3 | Build with the project's Quest build settings (Mustafa's `QuestBuild`), install with `adb install -r`, start the app. |
| Reset saved state | Delete `%USERPROFILE%\AppData\LocalLow\NUST SEECS BESE-14-A\VR Aircraft Flight Simulator\session.json` (or call `SessionState.Instance.ResetToDefaults()`). |

---

## 2. Full-flow checklist

Run in order. **E** = verified in the Editor (27 Dec 2026), **Q** = must be checked on the Quest 3.

| # | Step | Expected | E | Q |
|---|---|---|---|---|
| F1 | Start in Airport | Cockpit + Airport loaded, player standing on the apron facing the jet, walkthrough step 1 shown | ✅ | ☐ |
| F2 | Teleport to each green pad | Lands on the pad facing the jet; steps 2–5 advance in order; standing on the wrong pad does nothing | ✅ | ☐ |
| F3 | Teleport to the amber pad | Fade to black, seated at the pilot's eye (0 cm off), walking/teleport off, fade back in | ✅ | ☐ |
| F4 | Press B | View recentres; step 7 completes (in the Editor it completes by itself: camera already at the eye) | ✅ | ☐ |
| F5 | BATT, APU | Steps 8–9 advance; APU shows live % | ✅ | ☐ |
| F6 | ENG 1 / ENG 2 | Switch is blocked until its red cover is lifted; arrow moves cover → switch; steps 10–11 advance | ✅ | ☐ |
| F7 | Wait | Step 12 shows both engine states, advances when both run | ✅ | ☐ |
| F8 | APU off, BRAKE off, NWS on | Arrow moves to the next item each time; step 13 advances | ✅ | ☐ |
| F9 | Throttle forward | Jet rolls, walkthrough closes | ✅ | ☐ |
| F10 | Taxi, take off, climb through 500 m | Terrain loads behind a fade, Cockpit stays, speed and heading kept (Akhtar's EnvironmentSwitch) | ☐ | ☐ |
| F11 | Land or crash | Crash: impact sound, warnings stop, restart at the airport through SceneFlow | ☐ | ☐ |
| F12 | Skip | Holding the right stick click for 2 s closes the walkthrough; the player can still board and fly | ✅ (code path) | ☐ (input) |

---

## 3. System tests (Audio and Integration)

### 3.1 Audio (all on the jet prefab, `Assets/AeroSimVR/Runtime/Audio/`)

| ID | Test | Expected | Result |
|---|---|---|---|
| A1 | APU on | Hum fades in with ApuSpool (vol 0.34, pitch 0.78 at 59%) | ✅ E |
| A2 | Engine start | Start clip, then idle loop takes over when running | ✅ E |
| A3 | Switch, guard, button, rocker | Click at the control's position; guard close plays lower | ✅ E (by ear) |
| A4 | Airflow 0 / 70 / 200 m/s | Silent / 0.11 / 0.65; canopy open = max | ✅ E |
| A5 | Stall, damage, crash | Horn / master caution / impact; crash silences others | ✅ E |
| A6 | Ambience by height 2 / 300 / 800 m | 0.50 / 0.26 / about 0 | ✅ E |
| A7 | Canopy closed vs open | Outside sound muffled (Mustafa's CabinAcoustics: level 0.36, 1.5 kHz) vs clear | ✅ E |
| A8 | Tower radio | Flights with `FlightRadio`: calls follow the flight (start, taxi, take-off, landing), other traffic when quiet. Scenes without it: every 15–40 s with BATT on below 1500 m | ✅ E |
| A9 | Fly-by (FlightTest scene) | Pitch about ×1.78 approaching, ×0.70 receding | ✅ E |
| A9b | Fly-by (Airport scene) | Passes the apron 169 m away at 60 m, clearly audible (about 0.24) | ✅ E |
| A10 | Pressurization | Silent cold; quiet hiss with APU; louder in a climb; silent with canopy open | ✅ E |
| A11 | Spatializer | Meta XR Audio installed and selected; sources play with spatialize on | ✅ E |
| A12 | Spatialisation on Quest | Sounds come from the right direction (HRTF) | ☐ Q |

### 3.2 SessionState, SceneFlow, SessionBindings (`Assets/_Project/Scripts/Core/`)

| ID | Test | Expected | Result |
|---|---|---|---|
| S1 | Auto-create | `[SessionState]`, `[SceneFlow]`, `[SessionBindings]` exist in any scene | ✅ E |
| S2 | Save / reload | Changed values survive a reload from disk | ✅ E |
| S3 | Restore last good | After a failed load the latest good save is used | ✅ E |
| S4 | Scene swap | MainMenu → Airport (Cockpit + Airport) → Terrain (Cockpit stays) → MainMenu | ✅ E |
| S5 | Missing scene | Recovers to the last working environment, fade clears | ✅ E (bug found and fixed) |
| S6 | Comfort settings | Snap angle 45→30°, smooth move off→on applied to the XR rig | ✅ E |
| S7 | Volume / haptics | Master volume 100→50%; walkthrough vibration off | ✅ E |
| S8 | Seat offset | SeatAdjuster offset copied into the session and restored next run | ✅ E |
| S9 | Aircraft state | enginesRunning / airborne / view kept up to date | ✅ E |
| S10 | Aircraft choice | `aircraftId = F22Inspired` → F-22 parked at the stand, player standing on the apron, boarding and walkthrough work on it; default stays F/A-18 | ✅ E (auto-seat bug found and fixed) |

### 3.3 Quest-only checks

| ID | Check | Result |
|---|---|---|
| Q1 | Controllers vibrate on each walkthrough step | ☐ |
| Q2 | Teleport ray selects green and amber pads easily | ☐ |
| Q3 | Panel text readable without leaning (body about 1.4° at 1.6 m) | ☐ |
| Q4 | Only one glove per hand, one press per trigger pull (see known issue K1) | ☐ |
| Q5 | Frame rate ≥ 72 FPS through the whole flow (run Akhtar's profiling app too) | ☐ |

---

### 3.4 Menus (`Assets/_Project/Scripts/UI/`)

| Test | Steps | Expected | Result (editor, 2026-12-27) |
|---|---|---|---|
| M1 Main menu | Play MainMenu | Panel readable in front of the player | Pass |
| M2 Settings saved | Smooth, angle -, Walk On, Volume -2, Vibration Off | Session: smooth, 30 deg, smoothMove, 0.8, haptics off; written to session.json; panel shows 30 deg / 80% | Pass |
| M3 Back and Start | Back -> Start flight | Selection menu loads | Pass |
| M4 Selection -> Fly | F-22, Dusk, Free flight -> Fly | Airport + Cockpit loaded, F-22 spawned, dusk sun, no walkthrough, 0 errors | Pass |
| M6 Failure choice | Selection menu → Failure → Engine failure → Fly, take off | 30 s in the air: Low stops one engine, Medium also weakens the other, High sets the other on fire; HUD shows ENGINE, jet can be flown | See `FailureAndRigTests`; to do on Quest |
| M5 Headset | Point and pull trigger on every button | Ray hits, click sound, readable at arm's length | To do on Quest |

## 4. Real-user validation (XR guideline: validate with the user)

**Who:** at least 3 people outside the team, ideally one who has never used VR.
**Setup:** a fixed (non-swivel) chair for the cockpit part, clear 2 × 2 m space for the standing part, session file reset.
**Facilitator rules:** do not explain anything before the start; only answer "keep going" unless the user is stuck
for more than 60 s or feels unwell (then stop immediately).

### 4.1 Tasks

1. Complete the walk-around and board the jet.
2. Start both engines.
3. Start rolling.

### 4.2 What the facilitator records

| Task | Completed? (Y / with help / N) | Time (mm:ss) | Where they hesitated or what they said |
|---|---|---|---|
| Walk-around and board | | | |
| Start engines | | | |
| Start rolling | | | |

### 4.3 Questionnaire after the session (1 = strongly disagree, 5 = strongly agree)

| # | Statement | 1 | 2 | 3 | 4 | 5 |
|---|---|---|---|---|---|---|
| 1 | I always knew what to do next. | | | | | |
| 2 | The instructions were easy to read. | | | | | |
| 3 | I could easily find the switch or pad the guide meant. | | | | | |
| 4 | Teleporting was easy. | | | | | |
| 5 | I felt in control (could skip or go at my own pace). | | | | | |
| 6 | The sounds helped me understand what the jet was doing. | | | | | |
| 7 | I would use this to learn a real start-up sequence. | | | | | |

**Comfort (0 = none, 3 = severe):** nausea ___ · eye strain ___ · dizziness ___ · headache ___

**Open questions:** What confused you most? What would you change first?

### 4.4 Pass criteria

- All 3 tasks completed without facilitator help by at least 2 of 3 users.
- Average of statements 1–5 ≥ 4.
- No comfort score above 1.
- Anything that two or more users trip over goes into the next iteration (guideline: iterate until user needs are met).

---

## 5. Known issues

| ID | Issue | Owner | Status |
|---|---|---|---|
| K1 | CockpitPilotRig adds a CockpitHand (and glove) to 8 points on the XRI rig (4 per hand): likely duplicate gloves and repeated presses on Quest | Mustafa | Fixed: one per controller, covered by `FailureAndRigTests`. Quest check Q4 still to do |
| K2 | Two XR Interaction Managers active (Cockpit scene + auto-created); everything uses the auto-created one | Akhtar | Harmless, tidy later |
| K3 | Jet paint and canopy show white/cyan speckles in the Editor | Mustafa / Akhtar | Reported |
| K4 | `GearAnimator.cs:59` NullReferenceException once, in a broken Editor session | Mustafa | Not reproduced |
| K5 | Placeholder sounds (wind, warnings, ambience, radio, hiss, chime) | Muneeb | Replace with recordings, same file names |
| K6 | Settings and aircraft choice have no UI yet (values only change in code / session file) | UI (Sohaib Sarwar) | Waiting for the Settings and Selection screens |
