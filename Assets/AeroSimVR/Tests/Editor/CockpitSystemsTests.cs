using System.Linq;
using AeroSimVR.Avionics;
using AeroSimVR.Flight;
using AeroSimVR.XR;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AeroSimVR.Tests
{
    /// <summary>Cold-start systems, cockpit switches, seat adjustment and HUD behaviour on the real prefab.</summary>
    public sealed class CockpitSystemsTests
    {
        const string PrefabPath = "Assets/AeroSimVR/Prefabs/Aircraft/FA18Inspired.prefab";
        const float Dt = 0.05f;
        GameObject aircraft;
        AircraftSystems sys;
        FlightModel flight;

        [SetUp]
        public void SetUp()
        {
            aircraft = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath), new Vector3(0, 500, 0), Quaternion.identity);
            foreach (var i in aircraft.GetComponentsInChildren<ControllerFlightInput>()) i.enabled = false;
            sys = aircraft.GetComponent<AircraftSystems>();
            flight = aircraft.GetComponent<FlightModel>();
            flight.Initialise();
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(aircraft);

        /// <summary>Steps systems and engines only (no rigidbody integration needed for start logic).</summary>
        void Run(float seconds)
        {
            for (float t = 0; t < seconds; t += Dt)
            {
                sys.Step(Dt);
                foreach (var e in flight.engines)
                    e.Step(Dt, 0f, 50000f, 1.225f, 0f, 0.12f, 2.2f, 1.6f, 1.6f, 0.92f, 0.85f);
            }
        }

        [Test]
        public void ColdAndDarkByDefault()
        {
            Assert.That(sys.hotStart, Is.False);
            Assert.That(sys.BatteryOn, Is.False);
            Assert.That(sys.HudPowered || sys.MfdPowered, Is.False, "displays dark without the battery");
            Assert.That(sys.Get(SwitchFunction.HudPower) == 1 && sys.Get(SwitchFunction.MfdPower) == 1, Is.True,
                        "HUD and MFD switches parked ON: the battery alone brings the displays up");
            sys.SetSwitch(SwitchFunction.Battery, 1);
            Assert.That(sys.HudPowered && sys.MfdPowered, Is.True, "BATT on: HUD and MFDs powered");
            Assert.That(sys.Get(SwitchFunction.ParkingBrake), Is.EqualTo(1), "parking brake set");
            Assert.That(sys.GearDown, Is.True);
            Assert.That(flight.engines[0].State, Is.EqualTo(EngineState.Off));
            Assert.That(flight.engines[1].State, Is.EqualTo(EngineState.Off));
        }

        [Test]
        public void StartSequenceBatteryApuEnginesApuOffBrakeOff()
        {
            Assert.That(sys.SetSwitch(SwitchFunction.Engine1, 1), Is.False, "engine switch refused without battery and bleed air");
            Assert.That(sys.SetSwitch(SwitchFunction.APU, 1), Is.False, "APU switch refused until the battery is on");
            Run(3f);
            Assert.That(flight.engines[0].State, Is.EqualTo(EngineState.Off));

            sys.SetSwitch(SwitchFunction.Battery, 1);
            Assert.That(sys.SetSwitch(SwitchFunction.APU, 1), Is.True);
            Run(2f);
            Assert.That(sys.Apu, Is.EqualTo(ApuState.Starting));
            Assert.That(sys.SetSwitch(SwitchFunction.Engine1, 1), Is.False, "engines wait for the APU to reach full RPM");
            Run(7f);
            Assert.That(sys.ApuRunning, Is.True);
            Assert.That(sys.SetSwitch(SwitchFunction.Engine1, 1), Is.True);
            Run(10f);
            Assert.That(flight.engines[0].State, Is.EqualTo(EngineState.Running), "engine 1 started on APU bleed air");
            Assert.That(EngineModel.DisplayRpmPercent(flight.engines[0].Spool, 0.12f), Is.InRange(55f, 65f), "idle reads ≈60 % N2");

            sys.SetSwitch(SwitchFunction.Engine2, 1);
            Run(10f);
            Assert.That(flight.engines[1].State, Is.EqualTo(EngineState.Running));

            sys.SetSwitch(SwitchFunction.APU, 0);
            Run(6f);
            Assert.That(sys.Apu, Is.EqualTo(ApuState.Off));
            Assert.That(sys.AcPower, Is.True, "engine generators keep power after APU off");

            sys.SetSwitch(SwitchFunction.ParkingBrake, 0);
            sys.SetSwitch(SwitchFunction.NoseWheelSteering, 1);
            var cmd = aircraft.GetComponent<AircraftCommandBuffer>();
            Assert.That(cmd.parkingBrake, Is.False);
            Assert.That(cmd.nwsEngaged, Is.True);
            var display = aircraft.GetComponentsInChildren<GlassDisplay>(true).First(g => g.page == GlassDisplay.Page.Systems || g.alternate == GlassDisplay.Page.Systems);
            sys.SetSwitch(SwitchFunction.ParkingBrake, 1); display.Redraw();
            StringAssert.Contains("[x]</color> APU OFF", display.LastText); StringAssert.Contains("[ ] BRAKE OFF", display.LastText);
            sys.SetSwitch(SwitchFunction.ParkingBrake, 0); display.Redraw();
            StringAssert.Contains("SYSTEMS", display.LastText, "the start list gives way to the systems page once everything is done");

            sys.SetSwitch(SwitchFunction.Engine1, 0);
            Run(8f);
            Assert.That(flight.engines[0].State, Is.EqualTo(EngineState.Off), "engine switch off shuts the engine down");
        }

        [Test]
        public void FlapsNwsAndGearSwitches()
        {
            var cmd = aircraft.GetComponent<AircraftCommandBuffer>();
            Assert.That(cmd.flaps, Is.EqualTo(0f));
            sys.Cycle(SwitchFunction.Flaps); Assert.That(cmd.flaps, Is.EqualTo(0.5f));
            sys.Cycle(SwitchFunction.Flaps); Assert.That(cmd.flaps, Is.EqualTo(1f));
            sys.Cycle(SwitchFunction.Flaps); Assert.That(cmd.flaps, Is.EqualTo(0f));
            sys.Cycle(SwitchFunction.NoseWheelSteering); Assert.That(cmd.nwsEngaged, Is.True);
            sys.Cycle(SwitchFunction.NoseWheelSteering); Assert.That(cmd.nwsEngaged, Is.False);
            Assert.That(sys.SetSwitch(SwitchFunction.WingFold, 1), Is.False, "wings cannot fold in the air");
        }

        [Test]
        public void GearRetractsAndExtendsOverTransitTime()
        {
            var anim = aircraft.GetComponent<GearAnimator>();
            Assert.That(anim, Is.Not.Null);
            Assert.That(anim.legs.Length, Is.EqualTo(3), "nose and both mains animated");
            var nose = anim.legs[0].leg;
            anim.Apply();
            Vector3 down = aircraft.transform.InverseTransformPoint(FA18InspiredImportCentre(nose));
            var noseRenderer = nose.GetComponent<Renderer>();

            Assert.That(sys.SetSwitch(SwitchFunction.Gear, 0), Is.True, "gear can retract in the air");
            Assert.That(flight.mainWheels[0].suspensionSpring.spring, Is.Zero, "wheels unloaded as soon as the gear unlocks");
            Assert.That(flight.mainWheels[0].enabled, Is.True, "but never disabled: re-enabling a WheelCollider in flight resets the body velocity");
            Run(sys.gearTransitSeconds * 0.5f);
            anim.Apply();
            Assert.That(sys.GearPosition, Is.InRange(0.3f, 0.7f), "gear in transit");
            Assert.That(noseRenderer.enabled, Is.True, "legs visible while moving");
            Vector3 mid = aircraft.transform.InverseTransformPoint(FA18InspiredImportCentre(nose));
            Assert.That(mid.z - down.z, Is.GreaterThan(0.1f), "nose leg swings forward");
            Assert.That(mid.y - down.y, Is.GreaterThan(0.02f), "and up");
            Run(sys.gearTransitSeconds);
            anim.Apply();
            Assert.That(sys.GearPosition, Is.Zero);
            Assert.That(noseRenderer.enabled, Is.False, "stowed legs hidden");

            sys.SetSwitch(SwitchFunction.Gear, 1);
            Run(sys.gearTransitSeconds * 0.5f);
            Assert.That(flight.mainWheels[0].suspensionSpring.spring, Is.Zero, "no wheel load until down and locked");
            Run(sys.gearTransitSeconds);
            anim.Apply();
            Assert.That(sys.GearDownAndLocked, Is.True);
            Assert.That(flight.mainWheels[0].suspensionSpring.spring, Is.GreaterThan(1000f), "spring restored when locked");
            Vector3 back = aircraft.transform.InverseTransformPoint(FA18InspiredImportCentre(nose));
            Assert.That(Vector3.Distance(back, down), Is.LessThan(1e-3f), "leg returns to its rest pose");
        }

        static Vector3 FA18InspiredImportCentre(Transform part)
        {
            var mf = part.GetComponent<MeshFilter>();
            return part.TransformPoint(mf.sharedMesh.bounds.center);
        }

        [Test]
        public void ApuOffBeforeEngineReachesRpmAbortsTheStart()
        {
            sys.SetSwitch(SwitchFunction.Battery, 1);
            sys.SetSwitch(SwitchFunction.APU, 1);
            Run(9f);
            Assert.That(sys.ApuRunning, Is.True);
            sys.SetSwitch(SwitchFunction.Engine1, 1);
            Run(1f);
            Assert.That(flight.engines[0].State, Is.EqualTo(EngineState.Starting));
            sys.SetSwitch(SwitchFunction.APU, 0);                 // too early: no other bleed source yet
            Run(0.2f);
            Assert.That(flight.engines[0].State, Is.Not.EqualTo(EngineState.Starting).And.Not.EqualTo(EngineState.Running), "start aborted");
        }

        [Test]
        public void EngineCoversCloseOverRunningSwitchApuHasNoCover()
        {
            var switches = aircraft.GetComponentsInChildren<CockpitToggleSwitch>();
            var apu = System.Array.Find(switches, s => s.function == SwitchFunction.APU);
            Assert.That(apu.guard, Is.Null, "APU switch is uncovered");
            Assert.That(apu.CanPress, Is.True);
            sys.SetSwitch(SwitchFunction.Battery, 1);
            apu.Press(null); apu.Release(null);
            Run(9f);
            Assert.That(sys.ApuRunning, Is.True);
            foreach (var f in new[] { SwitchFunction.Engine1, SwitchFunction.Engine2 })
            {
                var eng = System.Array.Find(switches, s => s.function == f);
                Assert.That(eng.guard.closeAction, Is.EqualTo(CockpitGuard.CloseAction.LeaveSwitch), f + " cover is slotted");
                eng.guard.Press(null); eng.guard.Release(null);
                eng.Press(null); eng.Release(null);
                Assert.That(sys.Get(f), Is.EqualTo(1));
                eng.guard.Press(null); eng.guard.Release(null);
                Assert.That(eng.guard.IsOpen, Is.False);
                Assert.That(sys.Get(f), Is.EqualTo(1), f + ": slotted cover closes over a switch that is on");
            }
        }

        [Test]
        public void WingFoldLiftsOuterPanelsWithAileronsAndRails()
        {
            var fold = aircraft.GetComponent<WingFoldAnimator>();
            Assert.That(fold, Is.Not.Null);
            Assert.That(fold.panels, Has.Length.EqualTo(2));
            Vector3 L(string n) => aircraft.transform.InverseTransformPoint(System.Array.Find(aircraft.GetComponentsInChildren<Transform>(true), t => t.name == n).position);
            var ail0 = L("Aileron_R"); var rail0 = L("WingtipRail_L");
            Assert.That(sys.SetSwitch(SwitchFunction.WingFold, 1), Is.False, "airborne: fold refused");
            var savedFlight = sys.flight; sys.flight = null;            // no flight state: treat as parked
            Assert.That(sys.SetSwitch(SwitchFunction.WingFold, 1), Is.True);
            sys.flight = savedFlight;
            fold.Step(fold.foldSeconds + 1f);
            Assert.That(fold.Folded, Is.EqualTo(1f));
            Assert.That(L("Aileron_R").y - ail0.y, Is.GreaterThan(0.5f), "right aileron folds up with the panel");
            Assert.That(L("WingtipRail_L").y - rail0.y, Is.GreaterThan(1.5f), "tip rail rises");
            Assert.That(Mathf.Abs(L("WingtipRail_L").x), Is.LessThan(Mathf.Abs(rail0.x) - 1.5f), "span shrinks when folded");
            sys.SetSwitch(SwitchFunction.WingFold, 0);
            fold.Step(fold.foldSeconds + 1f);
            Assert.That(Vector3.Distance(L("Aileron_R"), ail0), Is.LessThan(1e-3f), "spreads back to the rest pose");
        }

        [Test]
        public void GrabControlsShowAReachCueAndHudIsFixedToTheGlass()
        {
            var stick = aircraft.GetComponentInChildren<VirtualFlightStick>();
            var thr = aircraft.GetComponentInChildren<VirtualThrottle>();
            Assert.That(stick.highlightRenderers, Is.Not.Empty, "stick grip tints when a hand is in reach");
            Assert.That(thr.highlightRenderers, Is.Not.Empty);
            Assert.That(stick.grabRadius, Is.GreaterThanOrEqualTo(0.2f), "generous reach for VR (controller pose sits off the palm)");
            Assert.That(thr.grabRadius, Is.GreaterThanOrEqualTo(0.2f));
            stick.SetHovered(true);
            Assert.That(stick.Hovered, Is.True);
            stick.SetHovered(false);
            Assert.That(stick.Hovered, Is.False);
            var hud = aircraft.GetComponentInChildren<HudRenderer>();
            Assert.That(hud.projectFromSeatEye, Is.True, "symbology laid out from the fixed seat eye, so head motion never slides it (2026-12-10b)");
            Assert.That(hud.collimationDistance, Is.GreaterThanOrEqualTo(20f), "collimated: drawn far out, floating over the world");
            Assert.That(hud.GetComponent<MeshRenderer>().sharedMaterial.shader.name, Is.EqualTo("AeroSim/HudOverlay"), "drawn on top of terrain");
            sys.SetSwitch(SwitchFunction.Battery, 1); sys.SetSwitch(SwitchFunction.HudPower, 1);
            hud.Render();
            var mf = hud.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(mf.vertexCount, Is.GreaterThan(0));
            var eye = hud.eyeFallback.position;
            float d = Vector3.Distance(hud.transform.TransformPoint(mf.vertices[0]), eye);
            Assert.That(d, Is.EqualTo(hud.collimationDistance).Within(0.5f), "every vertex sits on its sight line at the collimation distance");
        }

        [Test]
        public void TogglesRestTiltedDownAndFlipUp()
        {
            var batt = System.Array.Find(aircraft.GetComponentsInChildren<CockpitToggleSwitch>(), s => s.function == SwitchFunction.Battery);
            Assert.That(batt.positionValues[0], Is.Zero, "OFF is the modelled (tilted-down) pose");
            Assert.That(Mathf.Abs(batt.positionValues[1]), Is.EqualTo(50f).Within(0.01f), "ON mirrors it, 25 deg the other way");
        }

        [Test]
        public void CockpitLayoutV5ControlPlacement()
        {
            Vector3 L(Transform t) => aircraft.transform.InverseTransformPoint(t.position);
            var switches = aircraft.GetComponentsInChildren<CockpitToggleSwitch>();
            Transform Sw(SwitchFunction f) => System.Array.Find(switches, s => s.function == f).transform;
            var stick = aircraft.GetComponentInChildren<VirtualFlightStick>().stickVisual;
            foreach (var f in new[] { SwitchFunction.ParkingBrake, SwitchFunction.WingFold })
                Assert.That(L(Sw(f)).z, Is.GreaterThan(L(stick).z + 0.1f), f + " ahead of the side stick");
            var nws = aircraft.GetComponentsInChildren<CockpitPushButton>()[0].transform;
            Assert.That(L(nws).z, Is.GreaterThan(L(stick).z + 0.1f), "NWS ahead of the side stick");
            var canopy = L(Sw(SwitchFunction.Canopy));
            var eye = L(aircraft.GetComponent<SeatAdjuster>().eyeAnchor);
            Assert.That(canopy.x, Is.GreaterThan(0.35f), "canopy switch on the right side wall (3/4-width cockpit, walls at ±0.41 m)");
            Assert.That(canopy.y, Is.LessThan(eye.y - 0.5f), "below the sill");
            var lever = aircraft.GetComponentInChildren<VirtualThrottle>().leverVisual.GetComponent<Renderer>().bounds;
            Assert.That(lever.size.x, Is.GreaterThan(0.075f), "throttle grip is a full-size twin grip");
            Assert.That(lever.size.y, Is.GreaterThan(0.17f), "tall grip (0.85-scale cockpit)");
        }

        [Test]
        public void SideFaceSlidersRunAlongTheirFace()
        {
            // 2026-11-25c: the side faces are the main panel folded about its tilted edge, so "world up projected onto
            // the face" is ~9° off the slots; the slide axes must come from the face quad's own edges.
            var switches = aircraft.GetComponentsInChildren<CockpitToggleSwitch>(true);
            var face = System.Array.Find(aircraft.GetComponentsInChildren<MeshFilter>(true), m => m.name == "Face_LeftWing");
            Assert.That(face, Is.Not.Null, "Face_LeftWing quad");
            var vs = System.Array.ConvertAll(face.sharedMesh.vertices, v => aircraft.transform.InverseTransformPoint(face.transform.TransformPoint(v)));
            var sides = new System.Collections.Generic.List<Vector3> { vs[1] - vs[0], vs[2] - vs[0], vs[3] - vs[0] };
            sides.Sort((a, b) => a.sqrMagnitude.CompareTo(b.sqrMagnitude));
            Vector3 slot = sides[1].normalized;                        // the long side (the shortest is across, the longest the diagonal)
            foreach (var f in new[] { SwitchFunction.Flaps, SwitchFunction.Gear })
            {
                var sw = System.Array.Find(switches, s => s.function == f);
                Assert.That(sw.motion, Is.EqualTo(CockpitToggleSwitch.Motion.Slide), f + " slides");
                float angle = Vector3.Angle(sw.axis, slot);
                Assert.That(Mathf.Min(angle, 180f - angle), Is.LessThan(1f), f + " slide axis lies along its slot");
            }
        }

        [Test]
        public void GuardBlocksEngineSwitchUntilLifted()
        {
            var eng = System.Array.Find(aircraft.GetComponentsInChildren<CockpitToggleSwitch>(), s => s.function == SwitchFunction.Engine1);
            Assert.That(eng.guard, Is.Not.Null, "engine switch has a flip cover");
            Assert.That(System.Array.Find(aircraft.GetComponentsInChildren<CockpitToggleSwitch>(), s => s.function == SwitchFunction.Engine2).guard, Is.Not.Null);
            Assert.That(eng.guard.IsOpen, Is.False);
            Assert.That(eng.CanPress, Is.False, "closed cover blocks the switch");
            Vector3 lid0 = aircraft.transform.InverseTransformPoint(eng.guard.PressCentre);
            eng.guard.Press(null); eng.guard.Release(null);
            eng.guard.SyncVisual(0f);
            Assert.That(eng.guard.IsOpen, Is.True);
            Assert.That(eng.CanPress, Is.True);
            Vector3 lid1 = aircraft.transform.InverseTransformPoint(eng.guard.PressCentre);
            Vector3 eye = aircraft.transform.InverseTransformPoint(aircraft.GetComponent<SeatAdjuster>().eyeAnchor.position);
            Assert.That(Vector3.Distance(lid1, eye), Is.LessThan(Vector3.Distance(lid0, eye)), "cover lifts toward the pilot");
        }

        [Test]
        public void RpmGaugeFollowsApuSpool()
        {
            var needle = System.Array.Find(aircraft.GetComponentsInChildren<GaugeNeedle>(), g => g.source == GaugeNeedle.Source.ApuRpm);
            Assert.That(needle, Is.Not.Null);
            Assert.That(aircraft.GetComponentsInChildren<GaugeNeedle>().Length, Is.EqualTo(5));
            needle.Sync(0f);
            Quaternion r0 = needle.needle.localRotation;
            sys.SetSwitch(SwitchFunction.Battery, 1);
            sys.SetSwitch(SwitchFunction.APU, 1);
            Run(sys.apuStartSeconds + 0.5f);
            needle.Sync(0f);
            Assert.That(needle.Shown, Is.EqualTo(100f).Within(0.5f));
            Assert.That(Quaternion.Angle(r0, needle.needle.localRotation), Is.EqualTo(100f / needle.fullScale * needle.sweepDegrees).Within(1f).Or.EqualTo(360f - 100f / needle.fullScale * needle.sweepDegrees).Within(1f));
        }

        [Test]
        public void HandTriggerFlipsTheBatterySwitchAndLeverMoves()
        {
            var handGo = new GameObject("TestHand");
            try
            {
                var hand = handGo.AddComponent<CockpitHand>();
                var batt = System.Array.Find(aircraft.GetComponentsInChildren<CockpitToggleSwitch>(), s => s.function == SwitchFunction.Battery);
                Assert.That(batt, Is.Not.Null);
                batt.SyncVisual();
                Vector3 cap0 = aircraft.transform.InverseTransformPoint(batt.PressCentre);
                handGo.transform.position = batt.PressCentre;
                // OnEnable (registration) does not run in EditMode, so call the same Press/Release path TryPoke uses.
                batt.Press(hand);
                batt.Release(hand);
                Assert.That(sys.BatteryOn, Is.True);
                batt.SyncVisual();
                Vector3 cap1 = aircraft.transform.InverseTransformPoint(batt.PressCentre);
                // Raised right panel: ON leans the lever toward the panel's "up" (outboard and up: +X, +Y).
                Vector3 panelUp = new Vector3(0.7071f, 0.7071f, 0f);
                Assert.That(Vector3.Dot(cap1 - cap0, panelUp), Is.GreaterThan(0.005f), "lever top tips up the panel when switched on");
            }
            finally { Object.DestroyImmediate(handGo); }
        }

        [Test]
        public void HudTextStaysFixedAtInfinityWhenTheHeadMoves()
        {
            // 2026-11-25d: airspeed/altitude text and boxes followed the head (they were pushed out along the live
            // head→glass line). Now every symbol keeps its design-eye direction, placed from the live head.
            var sys = aircraft.GetComponent<AircraftSystems>();
            sys.SetSwitch(SwitchFunction.Battery, 1); sys.SetSwitch(SwitchFunction.HudPower, 1);
            var hud = aircraft.GetComponentInChildren<HudRenderer>();
            var head = new GameObject("TestHead").transform;
            try
            {
                // 2026-12-10b: the design eye is the seat eye by default (it used to follow the head over 2 s, so the
                // text and boxes slid after a lean or a forward/back move).
                Assert.That(hud.projectFromSeatEye, Is.True, "layout fixed to the seat eye by default");
                hud.eye = head;
                head.position = hud.eyeFallback.position;
                hud.Render();
                Vector3 dir0 = (hud.speedText.transform.position - head.position).normalized;
                Vector3 alt0 = (hud.altitudeText.transform.position - head.position).normalized;
                foreach (var move in new[] { aircraft.transform.right * 0.06f + aircraft.transform.up * 0.04f, aircraft.transform.forward * 0.08f, -aircraft.transform.forward * 0.05f - aircraft.transform.right * 0.05f })
                {
                    head.position = hud.eyeFallback.position + move;
                    for (int k = 0; k < 3; k++) hud.Render();
                    Vector3 dir1 = (hud.speedText.transform.position - head.position).normalized;
                    Vector3 alt1 = (hud.altitudeText.transform.position - head.position).normalized;
                    Assert.That(Vector3.Angle(dir0, dir1), Is.LessThan(0.05f), "airspeed readout keeps its direction (at infinity) as the head moves " + move);
                    Assert.That(Vector3.Angle(alt0, alt1), Is.LessThan(0.05f), "altitude readout keeps its direction as the head moves " + move);
                }
            }
            finally { hud.eye = null; Object.DestroyImmediate(head.gameObject); }
        }

        /// <summary>User, 2026-12-25: "hud font size too small". Letters at least 0.5 degrees high, longest texts inside the glass and clear of each other.</summary>
        [TestCase("FA18Inspired"), TestCase("F22Inspired")]
        public void HudTextIsLargeEnoughAndDoesNotOverlap(string name)
        {
            var jet = (GameObject)Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AeroSimVR/Prefabs/Aircraft/" + name + ".prefab"));
            try
            {
                jet.GetComponent<FlightModel>().Initialise(); var sys = jet.GetComponent<AircraftSystems>(); sys.SetSwitch(SwitchFunction.Battery, 1); sys.SetSwitch(SwitchFunction.HudPower, 1);
                var hud = jet.GetComponentInChildren<HudRenderer>(); hud.Render();
                Assert.That(hud.headingLabels.Count(l => l.enabled), Is.GreaterThanOrEqualTo(3), "heading numbers under the top of the glass");
                var texts = new (TMPro.TMP_Text text, string longest)[] { (hud.speedText, "1240"), (hud.altitudeText, "43210"), (hud.headingText, "047"), (hud.infoText, "G -3.0\nM 1.62\nα -12"),
                    (hud.configText, "GEAR TRANS\nFLAP FULL\nSB TRANS"), (hud.warningText, "ENGINE"), (hud.cueText, "MIG-29 12.3  SHOOT"), (hud.weaponText, "AIM-120D 6   FLR 60") };
                var areas = new System.Collections.Generic.List<(string name, Rect area)>();
                foreach (var (t, longest) in texts)
                {
                    t.text = longest; t.enabled = true; t.ForceMeshUpdate();
                    Assert.That(hud.InsideWindow(t), Is.True, t.name + " fits the glass");
                    float letter = t.fontSize * 0.1f * 0.69f * t.transform.localScale.y, degrees = Mathf.Atan2(letter, hud.collimationDistance) * Mathf.Rad2Deg;
                    Assert.That(degrees, Is.GreaterThan(0.5f), t.name + " letter height");
                    Bounds b = t.textBounds; Vector3 k = t.transform.localScale, at = t.transform.localPosition;
                    var r = new Rect(at.x + b.min.x * k.x, at.y + b.min.y * k.y, b.size.x * k.x, b.size.y * k.y);
                    foreach (var other in areas) Assert.That(r.Overlaps(other.area), Is.False, t.name + " over " + other.name);
                    areas.Add((t.name, r));
                }
            }
            finally { Object.DestroyImmediate(jet); }
        }

        /// <summary>User, 2026-12-27: "misaligned a bit". The layout settles to where the pilot sits, but never follows a glance.</summary>
        [Test]
        public void HudSettlesToTheSeatedHeadButDoesNotFollowIt()
        {
            var hud = aircraft.GetComponentInChildren<HudRenderer>(); var sits = new Vector3(0.03f, -0.02f, 0.01f); const float dt = 1f / 72f;
            for (float t = 0f; t < 1f; t += dt) hud.Settle(sits, dt);
            Assert.That(hud.Settled.magnitude, Is.LessThan(0.005f), "a short lean moves nothing");
            for (float t = 0f; t < 20f; t += dt) hud.Settle(sits, dt);
            Assert.That((hud.Settled - sits).magnitude, Is.LessThan(0.004f), "centred for the way this pilot sits");
            Vector3 before = hud.Settled;
            for (float t = 0f; t < 20f; t += dt) hud.Settle(sits + new Vector3(Mathf.Sin(t * 1.5f) * 0.06f, 0f, 0f), dt);
            Assert.That((hud.Settled - before).magnitude, Is.LessThan(0.015f), "a moving head does not drag the numbers along");
            for (float t = 0f; t < 20f; t += dt) hud.Settle(new Vector3(0.3f, 0f, 0f), dt);
            Assert.That((hud.Settled - before).magnitude, Is.LessThan(0.015f), "leaning out to look around does not count");
        }

        [Test]
        public void HudSymbologyIsOnlyVisibleThroughTheGlass()
        {
            // 2026-12-10 (user: HUD symbology floated outside the combiner): the layout was larger than the glass and the
            // far text was depth-tested, so labels below the horizon vanished behind the nose.
            var sys = aircraft.GetComponent<AircraftSystems>();
            sys.SetSwitch(SwitchFunction.Battery, 1); sys.SetSwitch(SwitchFunction.HudPower, 1);
            var hud = aircraft.GetComponentInChildren<HudRenderer>();
            Assert.That(hud.windowHalfExtents.x, Is.EqualTo(0.165f).Within(0.005f), "window = measured glass width");
            Assert.That(hud.windowHalfExtents.y, Is.EqualTo(0.125f).Within(0.005f), "window = measured glass height");
            Assert.That(hud.halfExtents.x, Is.LessThan(hud.windowHalfExtents.x - 0.02f), "glass-fixed layout inside the glass (both eyes)");
            Assert.That(hud.halfExtents.y, Is.LessThan(hud.windowHalfExtents.y), "glass-fixed layout inside the glass");
            Assert.That(hud.speedText.fontSharedMaterial.shader.name, Is.EqualTo("AeroSim/HudText"), "HUD text drawn on top and cut at the edge of the glass");
            var head = new GameObject("TestHead").transform;
            try
            {
                hud.eye = head;
                hud.projectFromSeatEye = true;
                head.position = hud.eyeFallback.position;
                hud.Render();
                Assert.That(Shader.GetGlobalVector("_AeroHudWinCentre").w, Is.EqualTo(1f), "window published to the overlay shader");
                foreach (var t in new TMPro.TMP_Text[] { hud.speedText, hud.altitudeText, hud.headingText, hud.infoText, hud.configText })
                {
                    Assert.That(t.enabled, Is.True, t.name + " visible from the design eye");
                    Assert.That(hud.InsideWindow(t), Is.True, t.name + " seen through the glass");
                }
                Assert.That(hud.ThroughWindow(head.position, head.position + (hud.transform.position - head.position) * 60f), Is.True,
                            "a sight line through the glass centre");
                Assert.That(hud.ThroughWindow(head.position, head.position + (hud.transform.position + hud.transform.up * 0.15f - head.position) * 60f), Is.False,
                            "a sight line above the glass misses the window");
                // Leaning 6 cm right slides the (near) glass left across the (far) symbology: the altitude readout at the right edge is
                // cropped by the frame. It must not switch off whole (user, 2026-12-27): the shader cuts it, so it stays enabled.
                head.position += hud.transform.right * 0.06f;
                hud.Render();
                Assert.That(hud.InsideWindow(hud.altitudeText), Is.False, "altitude partly behind the right frame when leaning right");
                Assert.That(hud.altitudeText.enabled && hud.speedText.enabled, Is.True, "a half covered number is cut, not switched off");
            }
            finally { hud.eye = null; Object.DestroyImmediate(head.gameObject); }
        }

        [Test]
        public void IndicatorLampsFollowTheSystems()
        {
            var lamps = aircraft.GetComponentsInChildren<IndicatorLight>(true);
            Assert.That(lamps.Length, Is.EqualTo(13), "10 switch lamps + 3 gear lights");
            IndicatorLight L(IndicatorLight.Source s) => System.Array.Find(lamps, l => l.source == s);
            void RefreshAll() { foreach (var l in lamps) l.Refresh(); }
            RefreshAll();
            Assert.That(System.Array.TrueForAll(lamps, l => l.Current == IndicatorLight.Lamp.Off), "cold and dark: every lamp off (no battery)");
            sys.SetSwitch(SwitchFunction.Battery, 1);
            RefreshAll();
            Assert.That(L(IndicatorLight.Source.Battery).Current, Is.EqualTo(IndicatorLight.Lamp.Green));
            foreach (var g in new[] { IndicatorLight.Source.GearNose, IndicatorLight.Source.GearLeft, IndicatorLight.Source.GearRight })
                Assert.That(L(g).Current, Is.EqualTo(IndicatorLight.Lamp.Green), g + ": gear down and locked = green");
            Assert.That(L(IndicatorLight.Source.Apu).Current, Is.EqualTo(IndicatorLight.Lamp.Off));
            sys.SetSwitch(SwitchFunction.Gear, 0);
            Run(sys.gearTransitSeconds * 0.5f);
            RefreshAll();
            Assert.That(L(IndicatorLight.Source.GearNose).Current, Is.EqualTo(IndicatorLight.Lamp.Amber), "in transit = amber");
            Run(sys.gearTransitSeconds);
            RefreshAll();
            Assert.That(L(IndicatorLight.Source.GearNose).Current, Is.EqualTo(IndicatorLight.Lamp.Off), "gear up = off");
            Assert.That(L(IndicatorLight.Source.Battery).GetComponent<Renderer>().sharedMaterial, Is.EqualTo(L(IndicatorLight.Source.Battery).greenMaterial),
                        "the lit lamp shows the green material");
        }

        [Test]
        public void MfdPagesFitInsideTheirScreens()
        {
            var sys = aircraft.GetComponent<AircraftSystems>();
            sys.SetSwitch(SwitchFunction.Battery, 1); sys.SetSwitch(SwitchFunction.MfdPower, 1);
            var screens = aircraft.GetComponentsInChildren<GlassDisplay>(true);
            Assert.That(screens.Length, Is.EqualTo(2));
            foreach (var g in screens)
                for (int side = 0; side < 2; side++, g.Touch())
                {
                    g.Redraw(); Assert.That(g.VertexCount + g.LastText.Trim().Length, Is.GreaterThan(4), g.name + " " + g.page + " shows something");
                    foreach (var tmp in new[] { g.title, g.body })
                    {
                        tmp.ForceMeshUpdate(); var b = tmp.textBounds; if (tmp.text.Length == 0) continue;
                        Vector3 at = tmp.transform.localPosition;
                        Assert.That(tmp.isTextOverflowing, Is.False, g.page + " " + tmp.name + " is not truncated");
                        Assert.That(at.x + b.min.x, Is.GreaterThanOrEqualTo(-g.halfSize.x - 1e-3f), g.page + " left edge inside the screen"); Assert.That(at.x + b.max.x, Is.LessThanOrEqualTo(g.halfSize.x + 1e-3f), g.page + " right edge inside the screen");
                        Assert.That(at.y + b.min.y, Is.GreaterThanOrEqualTo(-g.halfSize.y - 1e-3f), g.page + " bottom inside the screen"); Assert.That(at.y + b.max.y, Is.LessThanOrEqualTo(g.halfSize.y + 1e-3f), g.page + " top inside the screen");
                    }
                }
        }

        [Test]
        public void SeatRockersSitOnTheLeftConsoleAftOfTheThrottle()
        {
            Vector3 L(Transform t) => aircraft.transform.InverseTransformPoint(t.position);
            var rockers = aircraft.GetComponentsInChildren<CockpitRocker>();
            Assert.That(rockers.Length, Is.EqualTo(2));
            var throttle = aircraft.GetComponentInChildren<VirtualThrottle>().leverVisual;
            foreach (var r in rockers)
            {
                Assert.That(L(r.transform).x, Is.LessThan(-0.25f), r.name + " on the left console (Unity −x)");
                Assert.That(L(r.transform).z, Is.LessThan(L(throttle).z - 0.05f), r.name + " aft of the throttle at idle");
                Assert.That(Vector3.Angle(r.pressAxis, Vector3.forward), Is.LessThan(5f), r.name + " rocks fore-aft on the flat console");
            }
        }

        [Test]
        public void SeatAdjusterMovesSeatAndEyeWithinLimits()
        {
            var seat = aircraft.GetComponent<SeatAdjuster>();
            Vector3 eye0 = aircraft.transform.InverseTransformPoint(seat.eyeAnchor.position);
            Vector3 seat0 = aircraft.transform.InverseTransformPoint(seat.seatVisual.position);
            seat.Nudge(Vector2.up, 1f);
            seat.Nudge(Vector2.right, 1f);
            Vector3 eye1 = aircraft.transform.InverseTransformPoint(seat.eyeAnchor.position);
            Assert.That(eye1.y - eye0.y, Is.EqualTo(seat.speed).Within(1e-4f));
            Assert.That(eye1.z - eye0.z, Is.EqualTo(seat.speed).Within(1e-4f));
            Assert.That(aircraft.transform.InverseTransformPoint(seat.seatVisual.position).y - seat0.y, Is.EqualTo(seat.speed).Within(1e-4f));
            seat.Nudge(Vector2.up, 100f);
            Assert.That(seat.Offset.y, Is.EqualTo(seat.range.y), "clamped to range");
            var rocker = System.Array.Find(aircraft.GetComponentsInChildren<CockpitRocker>(), r => r.vertical);
            rocker.PressDirection(-1);
            rocker.Drive(1f);
            Assert.That(seat.Offset.y, Is.EqualTo(seat.range.y - seat.speed).Within(1e-4f), "rocker drives the seat");
        }

        [Test]
        public void HudIsDarkWithoutPowerAndProjectsConformally()
        {
            var hud = aircraft.GetComponentInChildren<HudRenderer>();
            Assert.That(hud, Is.Not.Null);
            hud.Render();
            Assert.That(hud.LastSegmentCount, Is.Zero, "no symbology with the battery off");
            sys.SetSwitch(SwitchFunction.Battery, 1);
            sys.SetSwitch(SwitchFunction.HudPower, 0);
            hud.Render();
            Assert.That(hud.LastSegmentCount, Is.Zero, "HUD power switched off");
            sys.SetSwitch(SwitchFunction.HudPower, 1);
            hud.Render();
            Assert.That(hud.LastSegmentCount, Is.GreaterThan(30), "ladder, boxes, tape and markers drawn");
            Assert.That(Mathf.Abs(hud.LastBoresight.x), Is.LessThan(0.005f), "boresight centred laterally");
            Assert.That(Mathf.Abs(hud.LastBoresight.y), Is.LessThan(hud.halfExtents.y), "boresight on the glass");
            // A direction 5° above the boresight must project higher on the glass.
            Vector3 e = hud.eyeFallback.position;
            Assert.That(hud.Project(e, aircraft.transform.forward, out var p0), Is.True);
            Assert.That(hud.Project(e, Quaternion.AngleAxis(-5f, aircraft.transform.right) * aircraft.transform.forward, out var p1), Is.True);
            Assert.That(p1.y - p0.y, Is.InRange(0.04f, 0.08f), "≈0.7 m eye distance × tan 5° ≈ 6 cm");
        }
    }
}
