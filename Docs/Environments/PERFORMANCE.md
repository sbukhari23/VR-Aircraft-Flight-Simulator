# Performance

Budget per frame on Quest 3 (plan, task 4.3) and where the project stands.

| Metric | Budget | Status |
|---|---|---|
| Draw calls | at most 150 to 200 | at most 130 with the F/A-18 and 148 with the F-22 (Unity editor, 2026-12-27) |
| Triangles | at most 750,000 | about 109,000 at most (Unity editor, 2026-12-27) |
| Frame rate | at least 72 FPS, never below 60 | **not measured yet: needs the headset** |
| GPU frame time | at most 13.8 ms | **not measured yet: needs the headset** |
| Memory | well under the Quest 3 limit | **not measured yet: needs the headset** |
| Scene changes | no visible hitches | PC: slow frames all fall behind the black fade; longest visible frame 21 ms. **Headset not measured yet** |

## Jet skins, clouds and surface relief (2026-12-27)

Draw calls, Unity editor. "Before" is the "after" of the next section.

| View | F/A-18 before | F/A-18 now | F-22 before | F-22 now |
|---|---|---|---|---|
| Airport, standing by the jet | 207 | 130 | 231 | 148 |
| Airport, behind the jet | 198 | 119 | 222 | 137 |
| Airport, beside the cockpit | 198 | 119 | 222 | 137 |
| Airport, seat, forward | 53 | 50 | 53 | 50 |
| Airport, seat, left | 81 | 57 | 89 | 63 |
| Airport, runway start | 27 | 28 | 27 | 28 |
| Airport, climbing out, looking back | 129 | 91 | 139 | 98 |
| Terrain, 600 m, north | 27 | 28 | 27 | 28 |
| Terrain, 600 m, south-west | 113 | 74 | 123 | 81 |
| Terrain, 3000 m, down | 21 | 22 | 21 | 22 |

- **Jet skins:** `JetSkinRenderer` draws the 41 (F/A-18) or 44 (F-22) painted outside parts as one mesh with one bone per part, so the
  control surfaces still move. The jet prefabs are not changed. A damaged or torn-off part is drawn by its own renderer again.
  **After changing a jet's model, run Flight Sim > Environment > Build Jet Skins**; until then that jet is drawn part by part, as before.
- **Clouds:** 180 billboards in one draw call, the same mesh in both scenes. Their shape and light come from 3D noise, saved in one
  1024 x 1024 texture (`CloudBuilder`). They dissolve before the jet reaches them. Clouds are see-through and so cost GPU time on the
  headset: if it is short there, lower the numbers in `CloudMesh` and run **Add Clouds** in both scenes.
- **Surface relief:** normal maps on concrete, asphalt and corrugated walls, and a noise texture that breaks up the repetition of
  concrete, asphalt and grass (**Add Surface Relief**). No extra draw calls, but one or two more texture reads per pixel.
- The GPU cost of clouds and relief on the Quest is **not measured yet**.

## Both jets, with menus, walkthrough and boarding (branch integration-jets, 2026-12-27)

Draw calls. "Before" is the branch as merged, "after" includes the detail levels described below.

| View | F/A-18 before | F/A-18 after | F-22 before | F-22 after |
|---|---|---|---|---|
| Airport, standing by the jet | 253 | 207 | 488 | 231 |
| Airport, behind the jet | 244 | 198 | 479 | 222 |
| Airport, beside the cockpit | 244 | 198 | 479 | 222 |
| Airport, seat, forward | 53 | 53 | 53 | 53 |
| Airport, seat, left | 81 | 81 | 89 | 89 |
| Airport, climbing out, looking back | 137 | 129 | 304 | 139 |
| Terrain, 600 m, south-west | 121 | 113 | 288 | 123 |

- The F-22 replaces the F/A-18 at run time, so it missed the detail levels saved in the Cockpit scene. `CockpitDetail` now adds them to
  any jet that `AircraftSelector` spawns.
- Cockpit parts below the cockpit's edge (consoles, stick, throttle, pedals) hide beyond 6 m. Counting pixels from the ground showed
  that they cannot be seen from there.
- Beside the jet the airport itself takes 46 draw calls and the walkthrough 14; the rest is the jet. The outside of the jet takes about
  100 (some 50 separate parts, drawn again for shadows). They are joined now, see above.
- Full route tested by script with both jets: menus, walk-around, boarding, switch to Terrain in flight, crash, restart at the airport.

## Draw calls before and after task 4.1 (2026-12-22, before the new jets)

Unity editor, one 96 degree eye, from **Flight Sim > Environment > Measure Rendering**.

| View | Before | After | Triangles after |
|---|---|---|---|
| Airport, standing by the jet | 345 | 180 | 94,415 |
| Airport, behind the jet | 355 | 174 | 95,449 |
| Airport, beside the cockpit | - | 173 | 84,653 |
| Airport, seat, forward | 69 | 39 | 66,787 |
| Airport, seat, left | 65 | 57 | 55,933 |
| Airport, runway start | 53 | 27 | 52,063 |
| Airport, climbing out, looking back | 248 | 91 | 73,761 |
| Terrain, 600 m, north | 27 | 27 | 41,815 |
| Terrain, 600 m, south-west | 205 | 88 | 51,297 |
| Terrain, 3000 m, down | 21 | 21 | 22,833 |

## Tests on the PC

Unity editor, 2026-12-22, laptop with an RTX A2000. These find leaks and hitches; the frame rates say nothing about the Quest,
which is far slower.

| View | CPU (ms) | GPU (ms) | Triangles |
|---|---|---|---|
| Airport, standing by the jet | 1.6 | 0.9 | 88,111 |
| Airport, pilot's seat, parked | 1.1 | 0.7 | 81,631 |
| Airport, low over the runway | 1.1 | 0.7 | 69,503 |
| Terrain, 500 m | 1.1 | 0.6 | 76,099 |
| Terrain, 3000 m | 1.1 | 0.6 | 55,235 |

- **Memory:** 13 readings while swapping between Airport and Terrain. The totals repeat each time (1,700 MB in Airport, 1,848 MB in
  Terrain, editor included), so nothing leaks.
- **Scene changes:** the first frame of Terrain takes about 105 ms and used to land in the fade-in. The screen now stays black for four
  more frames. Longest frame with anything visible: 107 ms before, 21 ms after.

- **Dusk:** at most 3 to 6 draw calls more than by day (183 beside the jet), the same in Terrain.
- **Crash and scene changes:** each of these ends with one undamaged, parked jet at the airport and time running: crash at the airport,
  crash in Terrain at dusk, crash while the switch fades out, is black or fades in, several requests at once, a scene that does not
  exist, crash then menu then airport, two crashes in a row. Climbing through 500 m keeps heading and speed.

## Measuring on the Quest

Whoever has the headset only needs the APK and steps 3 to 5, not Unity.


1. Close other programs: the first Android build needs several GB of free memory.
2. **Flight Sim > Environment > Build Quest Profiling App** makes `Builds/Quest3/FlightSim-Profiling.apk`. It switches the
   editor to Android; switch back in Build Profiles afterwards.
3. Connect the headset by USB with developer mode on, then `adb install -r Builds/Quest3/FlightSim-Profiling.apk`.
4. Start the app, wear the headset and look straight ahead for about 90 seconds. No buttons are needed: it visits each view,
   flies the switch to Terrain and restarts at the airport.
5. `adb pull /sdcard/Android/data/com.nustseecs.vraircraftflightsim/files/performance.md`

This is a development build, so CPU times are a little higher than in a release build.
