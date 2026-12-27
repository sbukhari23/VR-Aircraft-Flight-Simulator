using System.Linq;
using AeroSimVR.Flight;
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
            [Values(FailureKind.Engine, FailureKind.Hydraulics, FailureKind.Electrical, FailureKind.ControlJam)] FailureKind kind)
        {
            var flight = Jet(name).GetComponent<FlightModel>(); flight.Initialise();
            var damage = jet.GetComponent<AircraftDamage>(); var systems = jet.GetComponent<AircraftSystems>(); systems.Initialise();
            var s = FailureScenario.Arm(flight, kind); s.side = side;
            Assert.That(s.Strike(), Is.True);
            for (int i = 0; i < 100; i++) damage.Internals.Step(0.1f);
            string page = damage.DamageSummary();
            Assert.That(damage.AnyDamage, Is.True, "the master caution sees it"); Assert.That(damage.Notice, Does.Match("ENGINE|HYD|GEN|JAM"));
            var hud = jet.GetComponentInChildren<Avionics.HudRenderer>(true).warningText;
            Assert.That(hud.GetPreferredValues(damage.Notice).x, Is.LessThan(hud.GetPreferredValues("ENGINE").x * 1.02f), "HudTextIsLargeEnoughAndDoesNotOverlap checks the layout with ENGINE");
            switch (kind)
            {
                case FailureKind.Engine:
                    Assert.That(flight.engines[side].State, Is.EqualTo(EngineState.Failed)); Assert.That(flight.engines[1 - side].State, Is.Not.EqualTo(EngineState.Failed));
                    Assert.That(page, Does.Contain("ENG " + (side + 1))); break;
                case FailureKind.Hydraulics:
                    Assert.That(flight.rig.Hydraulics, Is.InRange(0.5f, 0.7f), "one circuit still works"); Assert.That(page, Does.Contain("HYD")); break;
                case FailureKind.Electrical:
                    Assert.That(systems.DisplayFault, Is.True); Assert.That(page, Does.Contain("GEN")); break;
                default:
                    var stuck = damage.parts.Where(p => p != null && p.Jammed).ToArray();
                    Assert.That(stuck.Length, Is.EqualTo(1)); Assert.That(stuck[0].controlLabel, Is.EqualTo(side == 0 ? "Aileron_L" : "Aileron_R")); Assert.That(page, Does.Contain("JAM")); break;
            }
            Assert.That(damage.Crashed, Is.False);
        }
    }
}
