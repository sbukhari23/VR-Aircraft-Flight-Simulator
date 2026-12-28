using System.Linq;
using AeroSimVR.Flight;
using AeroSimVR.Mission;
using AeroSimVR.XR;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem.XR;

namespace AeroSimVR.Tests
{
    /// <summary>The two points of the audit of 27 December 2026: one hand per controller, and failures that can be picked.</summary>
    public sealed class FailureAndRigTests
    {
        GameObject jet, rig;

        [TearDown] public void TearDown() { if (jet != null) Object.DestroyImmediate(jet); if (rig != null) Object.DestroyImmediate(rig); }

        GameObject Jet(string name) => jet = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AeroSimVR/Prefabs/Aircraft/" + name + ".prefab"));

        /// <summary>The standard XR rig has helper objects called "Left Controller ..."; each once got a hand and a glove of its own.</summary>
        [TestCase("FA18Inspired"), TestCase("F22Inspired")]
        public void TheStandardRigGetsOneHandPerController(string name)
        {
            string path = AssetDatabase.FindAssets("t:Prefab XR Rig").Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault(p => p.EndsWith("/XR Origin (XR Rig).prefab"));
            if (path == null) Assert.Ignore("XR Interaction Toolkit Starter Assets are not in this project");
            rig = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            var origin = rig.GetComponent<XROrigin>();
            CockpitPilotRig.PrepareSceneRig(origin); CockpitPilotRig.PrepareSceneRig(origin);      // twice must not matter
            var hands = rig.GetComponentsInChildren<CockpitHand>(true);
            Assert.That(hands.Select(h => h.hand), Is.EquivalentTo(new[] { Hand.Left, Hand.Right }));
            foreach (var h in hands) h.Rebind();
            foreach (var h in hands) { Assert.That(h.name, Is.EqualTo(h.hand + " Controller")); Assert.That(h.GetComponent<TrackedPoseDriver>(), Is.Not.Null, "the hand follows the controller"); }
            foreach (var i in rig.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Interactors.XRBaseInteractor>(true))
                Assert.That(i.isActiveAndEnabled && i.GetComponentInParent<Camera>(true) == null, Is.False, i.name + " still points");

            var seat = Jet(name).GetComponent<CockpitPilotRig>(); rig.transform.SetParent(jet.transform, true);
            seat.WearGloves(); seat.WearGloves();
            Assert.That(jet.GetComponentsInChildren<PilotGlove>(true).Length, Is.EqualTo(2), "one glove per hand");
        }

        /// <summary>On the headset the controllers are active when the hands are added, so Awake runs before the side is known. The left
        /// hand then listened to the right controller (found on the headset, 27 December 2026).</summary>
        [Test]
        public void AHandAddedToAnActiveControllerListensToItsOwnSide()
        {
            rig = new GameObject("rig"); var origin = rig.AddComponent<XROrigin>();
            foreach (var side in new[] { "Left", "Right" }) new GameObject(side + " Controller").transform.SetParent(rig.transform, false);
            // Edit mode does not run Awake by itself.
            var awake = typeof(CockpitHand).GetMethod("Awake", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            foreach (var side in new[] { Hand.Right, Hand.Left })
            {
                var h = rig.transform.Find(side + " Controller").gameObject.AddComponent<CockpitHand>();
                awake.Invoke(h, null);                  // still "right"
                h.hand = side; h.Rebind();
                Assert.That(h.Controller, Is.EqualTo("<XRController>{" + side + "Hand}"));
            }
        }

        /// <summary>Climbing out gives the rig back exactly as it was before boarding, and nobody on foot works the parked jet.</summary>
        [TestCase("FA18Inspired"), TestCase("F22Inspired")]
        public void ClimbingOutGivesTheRigBackAndBoardingWorksAgain(string name)
        {
            string path = AssetDatabase.FindAssets("t:Prefab XR Rig").Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault(p => p.EndsWith("/XR Origin (XR Rig).prefab"));
            if (path == null) Assert.Ignore("XR Interaction Toolkit Starter Assets are not in this project");
            foreach (var o in Object.FindObjectsByType<XROrigin>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) if (o.GetComponentInParent<CockpitPilotRig>() == null) Assert.Ignore("the open scene has a rig of its own");
            rig = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path)); var origin = rig.GetComponent<XROrigin>();
            string State() => string.Join("\n", rig.GetComponentsInChildren<Transform>(true).Select(t => t.name + t.gameObject.activeSelf + string.Join(",", t.GetComponents<Component>()
                .Where(c => c != null).Select(c => c.GetType().Name + (c is Behaviour b ? b.enabled : c is Renderer r ? r.enabled : c is Collider k && k.enabled)))));
            string before = State(); var mode = CockpitPilotRig.StandingMode(origin);
            Assert.That(mode, Is.EqualTo(XROrigin.TrackingOriginMode.Floor), "a walking player stands on the real floor");
            var seat = Jet(name).GetComponent<CockpitPilotRig>(); var commands = jet.GetComponent<AircraftCommandBuffer>(); var systems = jet.GetComponent<AircraftSystems>(); systems.Initialise();
            Assert.That(seat.LeaveSeat(Vector3.zero, Quaternion.identity), Is.False, "nobody sits there yet");
            SeatCalibration made = null;
            for (int i = 0; i < 2; i++)
            {
                origin.Camera.nearClipPlane = 0.01f;     // as the starter rig has it
                Assert.That(seat.SeatPilot(), Is.True, "boarding " + i); if (seat.CreatedCalibration != null) made = seat.CreatedCalibration;
                Assert.That(origin.Camera.nearClipPlane, Is.GreaterThanOrEqualTo(0.1f), "1 cm with a 120 km view crashes the shadow culler");
                Assert.That(rig.transform.IsChildOf(jet.transform)); Assert.That(rig.GetComponentsInChildren<CockpitHand>(true).Length, Is.EqualTo(2)); Assert.That(jet.GetComponentsInChildren<PilotGlove>(true).Length, Is.EqualTo(2));
                Assert.That(jet.GetComponent<ControllerFlightInput>().enabled && jet.GetComponent<ContextControls>().enabled, Is.True);
                commands.Throttle = 0.8f; systems.SetSwitch(SwitchFunction.ParkingBrake, 0);
                Vector3 beside = new(-4.3f, 0f, 4.1f); Assert.That(seat.LeaveSeat(beside, Quaternion.Euler(0f, 90f, 0f)), Is.True);
                Vector3 now = origin.Camera.transform.position; Assert.That(new Vector2(now.x - beside.x, now.z - beside.z).magnitude, Is.LessThan(.01f), "never solid inside the cockpit");
                Assert.That(rig.transform.parent, Is.Null); Assert.That(origin.RequestedTrackingOriginMode, Is.EqualTo(mode));
                Assert.That(State(), Is.EqualTo(before)); Assert.That(jet.GetComponentsInChildren<PilotGlove>(true), Is.Empty);
                Assert.That(jet.GetComponent<ControllerFlightInput>().enabled || jet.GetComponent<ContextControls>().enabled, Is.False);
                Assert.That(commands.Throttle, Is.Zero); Assert.That(systems.Get(SwitchFunction.ParkingBrake), Is.EqualTo(1));
            }
            CockpitPilotRig.StandAt(origin, new Vector3(5f, 1f, -7f), Quaternion.Euler(0f, 90f, 0f));
            Vector3 head = origin.Camera.transform.position; Assert.That(head.x, Is.EqualTo(5f).Within(.01f)); Assert.That(head.z, Is.EqualTo(-7f).Within(.01f)); Assert.That(rig.transform.position.y, Is.EqualTo(1f).Within(.01f));
            AeroSimVR.Audio.CabinAcoustics.External = false; if (made != null) Object.DestroyImmediate(made.gameObject);
        }

        /// <summary>User, 2026-12-28: "if im in hanger, i cant reverse out". x, z = where the jet stands from the middle of the hangar, doors to +z.</summary>
        [TestCase("FA18Inspired", 3f, 2f, 180f, true), TestCase("F22Inspired", -4f, 20f, 200f, true), TestCase("F22Inspired", 2f, 5f, 90f, true), TestCase("F22Inspired", 1f, 7f, 10f, false), TestCase("F22Inspired", 0f, 45f, 180f, true), TestCase("F22Inspired", 0f, 45f, 90f, false), TestCase("F22Inspired", 0f, 80f, 180f, false)]
        public void AJetInAHangarIsTurnedToTheDoorsWhenThePilotGetsOut(string name, float x, float z, float heading, bool turned)
        {
            var hangar = new GameObject("Hangar"); hangar.transform.SetPositionAndRotation(new Vector3(500f, 0f, -300f), Quaternion.Euler(0f, 270f, 0f));
            try
            {
                Quaternion outward = hangar.transform.rotation; Vector3 stand = hangar.transform.TransformPoint(new Vector3(0f, 0f, 7f));
                ServicePoint.Put(hangar.transform, hangar.transform.position, 60f).Hangar(outward, new Vector2(21f, 18f), stand);
                var j = Jet(name); Vector3 at = hangar.transform.TransformPoint(new Vector3(x, 1.9f, z)); Quaternion was = outward * Quaternion.Euler(0f, heading, 0f); j.transform.SetPositionAndRotation(at, was); Physics.SyncTransforms();
                Assert.That(ServicePoint.TurnOut(j), Is.EqualTo(turned));
                Assert.That(Vector3.Angle(j.transform.forward, turned ? outward * Vector3.forward : was * Vector3.forward), Is.LessThan(0.5f)); Assert.That(j.transform.position.y, Is.EqualTo(at.y).Within(0.01f));
                Vector3 to = turned && z < 26f ? new Vector3(stand.x, at.y, stand.z) : at; Assert.That((j.transform.position - to).magnitude, Is.LessThan(0.01f));
                Assert.That(ServicePoint.TurnOut(j), Is.False, "once is enough");
            }
            finally { Object.DestroyImmediate(hangar); }
        }

        [Test]
        public void AHelperObjectNeverStandsInForTheController()
        {
            rig = new GameObject("rig"); var origin = rig.AddComponent<XROrigin>();
            Transform Add(string n, Transform p) { var g = new GameObject(n); g.transform.SetParent(p, false); return g.transform; }
            var offset = Add("Camera Offset", rig.transform);
            Add("Left Controller Teleport Stabilized Origin", offset); Add("Left Controller Stabilized Attach", offset);
            var left = Add("Left Controller", offset); Add("Left Controller Visual", left);
            var right = Add("RightHand Controller", offset);
            Assert.That(CockpitPilotRig.FindController(origin, Hand.Left), Is.SameAs(left));
            Assert.That(CockpitPilotRig.FindController(origin, Hand.Right), Is.SameAs(right));
        }

        [Test]
        public void AFailureWaitsForThirtySecondsInTheAir()
        {
            var flight = Jet("FA18Inspired").GetComponent<FlightModel>(); flight.Initialise();
            var s = FailureScenario.Arm(flight, FailureKind.Engine);
            for (int i = 0; i < 100; i++) s.Step(1f, false);
            Assert.That(s.Struck, Is.False, "nothing happens on the ground");
            for (int i = 0; i < 29; i++) s.Step(1f, true);
            s.Step(1f, false); for (int i = 0; i < 29; i++) s.Step(1f, true);
            Assert.That(s.Struck, Is.False, "a bounce starts the count again");
            Assert.That(FailureScenario.Arm(flight, FailureKind.Engine), Is.SameAs(s), "arming again changes nothing");
            s.Step(1.5f, true);
            Assert.That(s.Struck, Is.True);
            Assert.That(flight.engines.Count(e => e.State == EngineState.Failed), Is.EqualTo(1), "one engine, not both");
            FailureScenario.Arm(flight, FailureKind.Hydraulics); s.Step(100f, true);
            Assert.That(flight.engines.Count(e => e.State == EngineState.Failed), Is.EqualTo(1)); Assert.That(s.kind, Is.EqualTo(FailureKind.Engine), "one failure per flight");
        }

        [Test]
        public void NoneTakesAPendingFailureAway()
        {
            var flight = Jet("F22Inspired").GetComponent<FlightModel>(); flight.Initialise();
            Assert.That(FailureScenario.Arm(flight, FailureKind.None), Is.Null);
            var s = FailureScenario.Arm(flight, FailureKind.Electrical); FailureScenario.Arm(flight, FailureKind.None);
            s.Step(100f, true);
            Assert.That(s.Struck, Is.False); Assert.That(jet.GetComponent<AircraftDamage>().AnyDamage, Is.False);
        }

        [Test]
        public void EveryFailureDoesItsWorkAndIsShown([Values("FA18Inspired", "F22Inspired")] string name, [Values(0, 1)] int side,
            [Values(FailureKind.Engine, FailureKind.Hydraulics, FailureKind.Electrical, FailureKind.ControlJam)] FailureKind kind, [Values] FailureSeverity severity)
        {
            var flight = Jet(name).GetComponent<FlightModel>(); flight.Initialise();
            var damage = jet.GetComponent<AircraftDamage>(); var systems = jet.GetComponent<AircraftSystems>(); systems.Initialise();
            var s = FailureScenario.Arm(flight, kind, severity); s.side = side; damage.Internals.Seed(7);
            foreach (var e in flight.engines) e.SetRunning(.3f);
            Assert.That(s.Strike(), Is.True);
            for (int i = 0; i < 600; i++) damage.Internals.Step(0.1f);
            string page = damage.DamageSummary();
            Assert.That(damage.AnyDamage, Is.True, "the master caution sees it"); Assert.That(damage.Notice, Does.Match("ENGINE|HYD|GEN|JAM"));
            var hud = jet.GetComponentInChildren<Avionics.HudRenderer>(true).warningText;
            Assert.That(hud.GetPreferredValues(damage.Notice).x, Is.LessThan(hud.GetPreferredValues("ENGINE").x * 1.02f), "HudTextIsLargeEnoughAndDoesNotOverlap checks the layout with ENGINE");
            switch (kind)
            {
                case FailureKind.Engine:
                    Assert.That(flight.engines[side].State, Is.EqualTo(EngineState.Failed)); Assert.That(flight.engines[1 - side].State, severity == FailureSeverity.High ? Is.EqualTo(EngineState.Failed) : Is.EqualTo(EngineState.Running));
                    Assert.That(flight.engines[1 - side].Condition, severity == FailureSeverity.Low ? Is.EqualTo(1f) : Is.LessThan(0.4f), "no afterburner");
                    Assert.That(page, Does.Contain("ENG " + (side + 1))); break;
                case FailureKind.Hydraulics:
                    Assert.That(flight.rig.Hydraulics, Is.EqualTo(severity == FailureSeverity.Low ? .625f : severity == FailureSeverity.Medium ? .12f : .05f).Within(.01f), "never quite gone"); Assert.That(page, Does.Contain("HYD")); break;
                case FailureKind.Electrical:
                    Assert.That(systems.DisplayFault, Is.True); Assert.That(damage.Internals.RadarWorks, Is.EqualTo(severity == FailureSeverity.Low)); Assert.That(flight.rig.Hydraulics, severity == FailureSeverity.High ? Is.LessThan(.2f) : Is.EqualTo(1f));
                    systems.SetSwitch(SwitchFunction.Battery, 1); if (severity == FailureSeverity.High) Assert.That(systems.HudPowered || systems.MfdPowered, Is.False); Assert.That(page, Does.Contain("GEN")); break;
                default:
                    var stuck = damage.parts.Where(p => p != null && p.Jammed).ToArray();
                    Assert.That(stuck.Length, Is.EqualTo(severity == FailureSeverity.High ? 2 : 1)); int a = flight.rig.IndexOf(side == 0 ? "Aileron_L" : "Aileron_R"); Assert.That(stuck.Any(p => p.controlLabel == flight.rig.surfaces[a].label));
                    for (int i = 0; i < 100; i++) flight.rig.Apply(.02f);
                    Assert.That(flight.rig.CurrentAngleDegrees(a), severity == FailureSeverity.Low ? Is.EqualTo(0f).Within(.1f) : Is.GreaterThan(severity == FailureSeverity.High ? 15f : 7f), "it ran away"); Assert.That(page, Does.Contain("JAM")); break;
            }
            Assert.That(damage.Crashed, Is.False);
        }
    }
}
