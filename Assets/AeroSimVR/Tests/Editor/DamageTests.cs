using System.Linq;
using AeroSimVR.Flight;
using AeroSimVR.XR;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AeroSimVR.Tests
{
    /// <summary>Breakable structure (2026-12-10): parts, overstress break-up, flight effect of a lost wing, crash.</summary>
    public sealed class DamageTests
    {
        const string PrefabPath = "Assets/AeroSimVR/Prefabs/Aircraft/FA18Inspired.prefab";
        const float Dt = 0.02f;
        SimulationMode previousMode;
        GameObject aircraft;
        FlightModel flight;
        AircraftDamage damage;
        AircraftCommandBuffer cmd;

        [SetUp]
        public void SetUp()
        {
            previousMode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            aircraft = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath), new Vector3(0, 3000, 0), Quaternion.identity);
            foreach (var i in aircraft.GetComponentsInChildren<ControllerFlightInput>()) i.enabled = false;
            aircraft.GetComponent<AircraftSystems>().hotStart = true;
            flight = aircraft.GetComponent<FlightModel>();
            damage = aircraft.GetComponent<AircraftDamage>();
            cmd = aircraft.GetComponent<AircraftCommandBuffer>();
            flight.Initialise();
            flight.Body.linearVelocity = new Vector3(0, 0, 200);
            Physics.SyncTransforms();
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                // debris left in the scene: destroy each separated root once (child debris goes with its parent)
                var roots = Object.FindObjectsByType<BreakablePart>(FindObjectsSortMode.None)
                    .Where(p => p != null && p.transform.parent == null).Select(p => p.gameObject).Distinct().ToList();
                foreach (var g in roots) if (g != null) Object.DestroyImmediate(g);
            }
            finally
            {
                if (aircraft != null) Object.DestroyImmediate(aircraft);
                Physics.simulationMode = previousMode;
            }
        }

        BreakablePart Part(string name) => damage.parts.Single(p => p.name == name);

        void Run(float seconds) { for (float t = 0; t < seconds; t += Dt) { flight.Step(Dt); Physics.Simulate(Dt); } }

        [Test]
        public void AirframeIsSplitIntoBreakableParts()
        {
            Assert.That(damage, Is.Not.Null);
            var names = damage.parts.Select(p => p.name).OrderBy(n => n).ToArray();
            Assert.That(names, Is.EquivalentTo(new[] { "Jet_Fin_L", "Jet_Fin_R", "Jet_Wing_L", "Jet_Wing_R", "Stabilator_L", "Stabilator_R", "WingFold_L", "WingFold_R" }));
            foreach (var p in damage.parts)
            {
                Assert.That(p.GetComponent<BoxCollider>(), Is.Not.Null, p.name + " has its own collider");
                Assert.That(p.GetComponent<Renderer>(), Is.Not.Null, p.name + " is a visible mesh");
                Assert.That(p.surfaces.Length, Is.GreaterThan(0), p.name + " carries aero sections");
            }
            var wingL = Part("Jet_Wing_L");
            Assert.That(wingL.children, Does.Contain(Part("WingFold_L")), "outer wing leaves with the inner wing");
            Assert.That(aircraft.GetComponentsInChildren<Transform>().First(t => t.name == "Flap_L").IsChildOf(wingL.transform), "flap on the inner wing");
            Assert.That(aircraft.GetComponentsInChildren<Transform>().First(t => t.name == "Rudder_L").IsChildOf(Part("Jet_Fin_L").transform), "rudder on the fin");
            Assert.That(damage.fuselageColliders.Length, Is.GreaterThan(0));
        }

        [Test]
        public void OverstressTearsOffOneWingFirstAndTheJetRolls()
        {
            float mass0 = flight.Body.mass;
            Vector3 com0 = flight.Body.centerOfMass;
            damage.Evaluate(13.3f, 50000f, Dt);   // between the right (0.97 × 13.5 = 13.1 g) and left (13.5 g) ultimate loads
            var wingR = Part("Jet_Wing_R"); var wingL = Part("Jet_Wing_L");
            Assert.That(wingR.Separated, Is.True, "right inner wing torn off");
            Assert.That(wingL.Separated, Is.False, "left wing still attached: asymmetric failure");
            Assert.That(Part("WingFold_R").Separated, Is.True, "outer wing went with it");
            Assert.That(wingR.transform.IsChildOf(aircraft.transform), Is.False, "detached from the aircraft");
            Assert.That(wingR.Debris, Is.Not.Null, "debris rigidbody spawned only on separation");
            Assert.That(wingR.Debris.linearVelocity.z, Is.GreaterThan(150f), "debris keeps the aircraft's speed");
            Assert.That(wingR.surfaces.All(s => !s.enabled) && Part("WingFold_R").surfaces.All(s => !s.enabled), "its aero sections stop acting");
            Assert.That(mass0 - flight.Body.mass, Is.EqualTo(900f + 350f).Within(1f), "inner + outer wing mass removed");
            Assert.That(flight.Body.centerOfMass.x, Is.LessThan(com0.x - 0.05f), "centre of mass shifts toward the remaining left wing (Unity -x)");
            Assert.That(Part("Jet_Wing_L").GetComponent<BoxCollider>().enabled, Is.True);

            cmd.Throttle = 0.8f; cmd.pitch = 0f; cmd.roll = 0f;
            Run(2f);
            Assert.That(flight.State.rollDegrees, Is.GreaterThan(25f), "lift lost on the right: the jet rolls right (right wing down)");
        }

        [Test]
        public void SustainedOverstressFatiguesThePartBeforeItBreaks()
        {
            var wingL = Part("Jet_Wing_L");
            for (int i = 0; i < 10; i++) damage.Evaluate(11f, 50000f, 0.1f);   // 2 g over the 9 g limit for 1 s
            Assert.That(wingL.Health, Is.LessThan(1f).And.GreaterThan(0f), "damaged, not yet broken");
            Assert.That(wingL.surfaces[0].integrity, Is.LessThan(1f), "damage reduces the wing's lift");
            for (int i = 0; i < 100; i++) damage.Evaluate(11f, 50000f, 0.1f);
            Assert.That(wingL.Separated || Part("Jet_Wing_R").Separated, Is.True, "a wing eventually fails");
        }

        [Test]
        public void OverspeedFlutterTearsOffTheTail()
        {
            for (int i = 0; i < 200; i++) damage.Evaluate(1f, 150000f, 0.05f);   // far above the 110 kPa tail limit
            Assert.That(Part("Stabilator_R").Separated || Part("Jet_Fin_R").Separated, Is.True, "tail surfaces flutter off first");
        }

        [Test]
        public void CrashSeparatesEverythingAndKillsTheEngines()
        {
            damage.Crash("test");
            Assert.That(damage.Crashed, Is.True);
            Assert.That(damage.parts.All(p => p.Separated), Is.True, "every part separated");
            Assert.That(flight.engines.All(e => e.State == EngineState.Failed), Is.True, "engines failed");
        }
    }
}
