using System.Linq;
using System.Reflection;
using AeroSimVR.Avionics;
using AeroSimVR.Combat;
using AeroSimVR.Core;
using AeroSimVR.Flight;
using AeroSimVR.XR;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AeroSimVR.Tests
{
    /// <summary>The pilot's list of 2026-12-29: haptics, throttle travel, bank on take-off, brakes, climbing out twice, release cues, visor all round.</summary>
    public sealed class FeelTests
    {
        const float Dt = 0.02f;
        GameObject jet, extra; Transform head; bool shown; SimulationMode physics;

        [SetUp] public void SetUp() { shown = HelmetDisplay.Shown; HelmetDisplay.Shown = true; CombatTarget.All.Clear(); physics = Physics.simulationMode; Physics.simulationMode = SimulationMode.Script; }
        [TearDown] public void TearDown()
        {
            foreach (var o in new[] { jet, extra, head != null ? head.gameObject : null }) if (o != null) Object.DestroyImmediate(o);
            HelmetDisplay.Shown = shown; CombatTarget.All.Clear(); Physics.simulationMode = physics;
        }

        void Spawn(string name, float height = 3000f, float speed = 200f)
        {
            jet = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AeroSimVR/Prefabs/Aircraft/" + name + ".prefab"), new Vector3(0f, height, 0f), Quaternion.identity);
            var systems = jet.GetComponent<AircraftSystems>(); systems.hotStart = true; var flight = jet.GetComponent<FlightModel>(); flight.Initialise(); systems.Initialise(); systems.StartAirborne();
            jet.GetComponent<CombatTarget>().Initialise(); jet.GetComponent<WeaponSystem>().Initialise(); flight.Body.linearVelocity = Vector3.forward * speed; Physics.SyncTransforms();
        }

        void Eye()
        {
            var seat = jet.GetComponent<SeatAdjuster>().eyeAnchor; head = new GameObject("Test Head") { tag = "MainCamera" }.AddComponent<Camera>().transform;
            head.SetPositionAndRotation(seat.position, seat.rotation); jet.GetComponentInChildren<HudRenderer>().eye = head;
        }

        [Test]
        public void AHandThatHoldsWithoutSqueezingStillFeelsTheBuffet()
        {
            var device = InputSystem.AddDevice<UnityEngine.InputSystem.XR.XRControllerWithRumble>(); InputSystem.SetDeviceUsage(device, UnityEngine.InputSystem.CommonUsages.RightHand);
            try
            {
                extra = new GameObject("hand"); var hand = extra.AddComponent<CockpitHand>(); hand.hand = Hand.Right;
                typeof(CockpitHand).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(hand, null); hand.Rebind();
                typeof(CockpitHand).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(hand, null);
                Assert.That(hand.HapticDevice, Is.SameAs(device), "nothing on the controller is pressed");
                hand.Pulse(0.3f, 0.05f); Assert.That(hand.LastPulse, Is.EqualTo(0.3f));
                typeof(CockpitHand).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(hand, null);
            }
            finally { InputSystem.RemoveDevice(device); }
        }

        [TestCase("FA18Inspired"), TestCase("F22Inspired")]
        public void TheThrottleIsAShortReach(string name)
        {
            Spawn(name); var t = jet.GetComponentInChildren<VirtualThrottle>(); Assert.That(t.travelMetres, Is.InRange(0.12f, 0.17f));
            // the lever stays on its rail at both ends
            var rail = jet.GetComponentsInChildren<Transform>(true).First(x => x.name == "Throttle_Rail"); var b = rail.GetComponent<Renderer>().bounds;
            float idle = t.transform.position.z; Assert.That(b.min.z, Is.LessThan(idle)); Assert.That(b.max.z, Is.GreaterThan(idle + t.travelMetres)); Assert.That(b.size.z, Is.LessThan(0.32f));
        }

        [TestCase("FA18Inspired"), TestCase("F22Inspired")]
        public void PullingWithACrookedWristDoesNotBankTheJet(string name)
        {
            Spawn(name); var stick = jet.GetComponentInChildren<VirtualFlightStick>(); extra = new GameObject("hand"); var hand = extra.AddComponent<CockpitHand>(); hand.hand = Hand.Right;
            extra.transform.SetPositionAndRotation(stick.GrabCentre, jet.transform.rotation);
            typeof(CockpitGrabControl).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(stick, null);
            try
            {
                hand.Squeeze(1f, 10f); Assert.That(hand.Held, Is.SameAs(stick)); var cmd = jet.GetComponent<AircraftCommandBuffer>();
                extra.transform.rotation = jet.transform.rotation * Quaternion.Euler(-9f, -5f, 1.5f); extra.transform.position += jet.transform.rotation * new Vector3(-0.006f, 0f, -0.03f); stick.HoldUpdate(hand, Dt);
                Assert.That(cmd.pitch, Is.GreaterThan(0.4f)); Assert.That(cmd.roll, Is.Zero.Within(1e-4f)); Assert.That(cmd.yaw, Is.Zero.Within(1e-4f));
                extra.transform.rotation = jet.transform.rotation * Quaternion.Euler(-9f, 0f, -14f); stick.HoldUpdate(hand, Dt); Assert.That(Mathf.Abs(cmd.roll), Is.GreaterThan(0.4f), "a real roll still comes through");
                extra.transform.rotation = jet.transform.rotation * Quaternion.Euler(0f, 20f, 0f); stick.HoldUpdate(hand, Dt); Assert.That(cmd.yaw, Is.GreaterThan(0.6f), "and a real twist");
            }
            finally { typeof(CockpitGrabControl).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(stick, null); }
        }

        [TestCase("FA18Inspired"), TestCase("F22Inspired")]
        public void ASmallBankLevelsItselfAfterTakeOffAndALargeOneStays(string name)
        {
            foreach (float bank in new[] { 8f, 40f })
            {
                Spawn(name, 1000f, 110f); jet.transform.rotation = Quaternion.Euler(-8f, 0f, -bank); var flight = jet.GetComponent<FlightModel>(); flight.Body.rotation = jet.transform.rotation; Physics.SyncTransforms();
                jet.GetComponent<AircraftCommandBuffer>().Throttle = 0.9f;
                for (float t = 0f; t < 8f; t += Dt) { flight.Step(Dt); Physics.Simulate(Dt); }
                float now = Mathf.Abs(flight.State.rollDegrees); TestContext.WriteLine($"{bank} -> {now:0.0}");
                if (bank < 10f) Assert.That(now, Is.LessThan(2.5f)); else Assert.That(now, Is.GreaterThan(25f), "a turn is the pilot's business");
                Object.DestroyImmediate(jet);
            }
        }

        [TestCase("FA18Inspired"), TestCase("F22Inspired")]
        public void TheSpeedBrakeCountsOnTheApproach(string name)
        {
            float Loss(float brake)
            {
                Spawn(name, 1500f, 110f); var flight = jet.GetComponent<FlightModel>(); var cmd = jet.GetComponent<AircraftCommandBuffer>(); cmd.Throttle = 0f; cmd.speedBrake = brake;
                float v = 0f; for (float t = 0f; t < 6f; t += Dt) { if (t < 1f) v = flight.State.airspeed; cmd.pitch = Mathf.Clamp(-flight.Body.linearVelocity.y * 0.05f, -0.5f, 0.5f); flight.Step(Dt); Physics.Simulate(Dt); }
                float a = (v - flight.State.airspeed) / 5f; Object.DestroyImmediate(jet); return a;
            }
            float clean = Loss(0f), open = Loss(1f); TestContext.WriteLine($"{name} 110 m/s: clean {clean:0.00}, speed brake {open:0.00} m/s²"); Assert.That(open - clean, Is.GreaterThan(1.8f));
        }

        [Test]
        public void ASpeedBrakeLeftOpenBrakesTheWheelsAfterTouchdown()
        {
            Spawn("FA18Inspired"); var c = jet.GetComponent<ContextControls>(); var cmd = jet.GetComponent<AircraftCommandBuffer>(); var flight = jet.GetComponent<FlightModel>(); var systems = jet.GetComponent<AircraftSystems>();
            void Frame() { c.Begin(); c.Finish(); }
            systems.SetSwitch(SwitchFunction.SpeedBrake, 1); cmd.Throttle = 0f; Frame(); Assert.That(cmd.brake, Is.Zero, "not in the air");
            var state = flight.State; state.onGround = true; state.groundSpeed = 60f; typeof(FlightModel).GetField("state", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(flight, state);
            Frame(); Assert.That(cmd.brake, Is.EqualTo(0.5f)); cmd.Throttle = 0.9f; Frame(); Assert.That(cmd.brake, Is.Zero, "a go-around lets the wheels go");
            cmd.Throttle = 0f; systems.SetSwitch(SwitchFunction.SpeedBrake, 0); Frame(); Assert.That(cmd.brake, Is.Zero);
        }

        [Test]
        public void AJumpOfTheHeadsetIsNotAStepAndTheEyesStandAtANormalHeight()
        {
            Assert.That(RigSettling.Jumped(Vector3.zero, new Vector3(0.05f, 0f, 0f), 0.014f), Is.False); Assert.That(RigSettling.Jumped(Vector3.zero, new Vector3(0f, 1.2f, 0f), 0.014f), Is.True);
            Assert.That(RigSettling.Jumped(Vector3.zero, new Vector3(0.5f, 0f, 0f), 0.2f), Is.False, "a slow frame is no jump");
            extra = new GameObject("rig"); var rig = extra.AddComponent<XROrigin>(); var offset = new GameObject("offset").transform; offset.SetParent(extra.transform, false); var cam = new GameObject("cam").AddComponent<Camera>(); cam.transform.SetParent(offset, false);
            rig.CameraFloorOffsetObject = offset.gameObject; rig.Camera = cam;
            foreach (var (eye, want) in new[] { (0.1f, 1.7f), (1.2f, 1.7f), (1.62f, 1.62f), (1.9f, 1.9f), (3.1f, 1.7f) })
            {
                offset.localPosition = Vector3.zero; cam.transform.localPosition = Vector3.up * eye; extra.transform.position = new Vector3(10f, 5.5f, 0f);
                RigSettling.StandUp(rig, 5.5f); Assert.That(cam.transform.position.y - 5.5f, Is.EqualTo(want).Within(0.001f), $"eye {eye}");
            }
            rig.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.NotSpecified; Assert.That(CockpitPilotRig.StandingMode(rig), Is.EqualTo(XROrigin.TrackingOriginMode.Floor));
        }

        [Test]
        public void TheVisorWorksAllRoundAndThroughTheFloor()
        {
            Spawn("F22Inspired"); Eye(); var helmet = jet.GetComponent<HelmetDisplay>(); var w = jet.GetComponent<WeaponSystem>();
            foreach (int down in new[] { 20, 40, 60, 80 }) foreach (int side in new[] { 0, 70, 150, 220, 300 })
            {
                head.rotation = Quaternion.Euler(down, side, 0f); helmet.Render();
                int near = jet.transform.Find("Helmet Symbols").GetComponentsInChildren<TMPro.TextMeshPro>().Count(t => t.enabled && Vector3.Angle(t.transform.position - head.position, head.forward) < 12f);
                Assert.That(near, Is.GreaterThanOrEqualTo(4), $"numbers, looking {side} to the side, {down} down");
            }
            // a depot under the jet: box, name and the button work through the floor
            extra = new GameObject("DEPOT"); var depot = extra.AddComponent<CombatTarget>(); depot.displayName = "DEPOT"; depot.airborne = false; extra.transform.position = jet.transform.position + new Vector3(300f, -2500f, 400f); depot.Initialise();
            head.rotation = Quaternion.LookRotation(depot.Position - head.position, Vector3.forward); helmet.Render(); Assert.That(helmet.Boxes, Is.EqualTo(1));
            w.NextTarget(); Assert.That(w.Target, Is.SameAs(depot)); Assert.That(w.Mode, Is.EqualTo(MasterMode.Ground)); helmet.Render();
            Assert.That(jet.transform.Find("Helmet Symbols").GetComponentsInChildren<TMPro.TextMeshPro>().Any(t => t.enabled && t.text.StartsWith("DEPOT")), Is.True);
        }

        [Test]
        public void ABombLeavesOnlyWithTheDiamondInTheMiddleCircle()
        {
            Spawn("FA18Inspired"); Eye(); var w = jet.GetComponent<WeaponSystem>(); jet.GetComponent<AircraftSystems>().SetSwitch(SwitchFunction.MasterArm, 1);
            w.stations = null; w.guidedBombs = 9; w.SetMode(MasterMode.Ground); w.Select(Weapon.GuidedBomb); Assert.That(w.Selected, Is.EqualTo(Weapon.GuidedBomb)); w.Self.SetVelocity(Vector3.forward * 200f);
            float last = 99f; int inside = 0, outside = 0;
            for (float z = 30000f; z >= 500f; z -= 500f)
            {
                w.SetSpot(new Vector3(0f, 0f, z)); for (int i = 0; i < 60; i++) w.Step(Dt); Assert.That(Symbology.HasRelease(w), Is.True, "the rings are there from the start");
                var at = Symbology.ReleasePlace(w); Assert.That(at.x, Is.Zero.Within(1e-4f)); Assert.That(at.y, Is.LessThan(last + 0.0015f), $"runs from the top to the bottom at {z}"); last = at.y;
                Assert.That(at.magnitude < Symbology.Ring1, Is.EqualTo(w.InBasket), $"in the circle = may go, at {z}");
                if (w.InBasket) { inside++; Assert.That(CombatHud.Say(w), Is.EqualTo("DROP")); } else { outside++; Assert.That(w.FireMissile(), Is.False, $"must stay on the jet at {z}"); }
            }
            Assert.That(inside, Is.GreaterThan(2)); Assert.That(outside, Is.GreaterThan(2)); Assert.That(w.guidedBombs, Is.EqualTo(9));
            w.SetSpot(new Vector3(8000f, 0f, 0.1f)); for (int i = 0; i < 3; i++) w.Step(Dt); var right = Symbology.ReleasePlace(w); Assert.That(right.x, Is.GreaterThan(0.01f)); Assert.That(Mathf.Abs(right.y), Is.LessThan(0.002f), "the aim is to the right");
        }

        [Test]
        public void APlainBombNeedsItsPointOfImpactOnTheTarget()
        {
            Spawn("FA18Inspired"); Eye(); var w = jet.GetComponent<WeaponSystem>(); jet.GetComponent<AircraftSystems>().SetSwitch(SwitchFunction.MasterArm, 1);
            extra = new GameObject("DEPOT"); extra.transform.position = new Vector3(0f, 0f, 14000f); var t = extra.AddComponent<CombatTarget>(); t.airborne = false; t.team = Team.Hostile; t.Initialise();
            w.stations = null; w.bombs = 2; w.SetMode(MasterMode.Ground); w.Select(Weapon.Bomb); for (int i = 0; i < 20; i++) w.Step(Dt);
            Assert.That(w.Target, Is.EqualTo(t)); Assert.That(w.ImpactPoint.HasValue, Is.True); Assert.That(w.InBasket, Is.False); Assert.That(Symbology.ReleasePlace(w).magnitude, Is.GreaterThan(Symbology.Ring1)); Assert.That(w.FireMissile(), Is.False);
            extra.transform.position = w.ImpactPoint.Value; for (int i = 0; i < 5; i++) w.Step(Dt);
            Assert.That(w.InBasket, Is.True); Assert.That(Symbology.ReleasePlace(w).magnitude, Is.LessThan(Symbology.Ring1)); Assert.That(w.FireMissile(), Is.True);
        }

        [Test]
        public void HoldingTheTriggerDropsTheBombWhenTheDiamondGetsThere()
        {
            Spawn("FA18Inspired"); Eye(); var w = jet.GetComponent<WeaponSystem>(); jet.GetComponent<AircraftSystems>().SetSwitch(SwitchFunction.MasterArm, 1);
            w.stations = null; w.guidedBombs = 2; w.SetMode(MasterMode.Ground); w.Select(Weapon.GuidedBomb); w.Self.SetVelocity(Vector3.forward * 200f);
            int went = 0; bool was = false;
            for (float z = 30000f; z >= 500f; z -= 500f)
            {
                w.SetSpot(new Vector3(0f, 0f, z)); for (int i = 0; i < 60; i++) w.Step(Dt);
                bool may = w.InBasket, now = w.Trigger(true); if (now) { went++; Assert.That(may && !was, Is.True, "at the moment the diamond comes into the circle"); } was |= may;
            }
            Assert.That(went, Is.EqualTo(1), "one pull, one bomb");
            w.Trigger(false); w.SetSpot(new Vector3(0f, 0f, 30000f)); for (int i = 0; i < 60; i++) w.Step(Dt); Assert.That(w.Trigger(true), Is.False); w.Trigger(false);
        }

        [Test]
        public void TheSeekerDiamondGoesToTheTargetWhileItLocks()
        {
            Spawn("FA18Inspired"); Eye(); var w = jet.GetComponent<WeaponSystem>(); w.Select(Weapon.HeatSeeker);
            extra = new GameObject("MIG-29"); var t = extra.AddComponent<CombatTarget>(); t.displayName = "MIG-29"; t.airborne = true; extra.transform.position = jet.transform.position + new Vector3(500f, 100f, 2500f); t.Initialise();
            Vector3 rest = head.forward, to = (t.Position - head.position).normalized; Assert.That(Symbology.SeekerLook(w, head.position, rest), Is.EqualTo(rest));
            w.NextTarget(); Assert.That(w.Target, Is.SameAs(t)); float last = Vector3.Angle(Symbology.SeekerLook(w, head.position, rest), to); Assert.That(last, Is.GreaterThan(5f)); Assert.That(Symbology.HasLead(w), Is.False);
            for (int i = 0; i < 200 && !w.Locked; i++) { w.Step(Dt); float now = Vector3.Angle(Symbology.SeekerLook(w, head.position, rest), to); Assert.That(now, Is.LessThanOrEqualTo(last + 0.01f)); last = now; }
            Assert.That(w.Locked, Is.True); Assert.That(last, Is.LessThan(0.1f)); Assert.That(Symbology.HasLead(w), Is.True);
        }
    }
}
