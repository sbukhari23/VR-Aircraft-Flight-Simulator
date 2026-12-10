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
            Assert.That(names, Is.EquivalentTo(new[] { "Jet_Fin_L", "Jet_Fin_R", "Jet_Wing_L", "Jet_Wing_R", "Stabilator_L", "Stabilator_R", "WingFold_L", "WingFold_R",
                                                       "Aileron_L", "Aileron_R", "Flap_L", "Flap_R", "Rudder_L", "Rudder_R" }));
            foreach (var p in damage.parts)
            {
                Assert.That(p.GetComponent<BoxCollider>(), Is.Not.Null, p.name + " has its own collider");
                Assert.That(p.GetComponent<Renderer>(), Is.Not.Null, p.name + " is a visible mesh");
                if (p.IsControlSurface) Assert.That(p.linkedSurfaces.Length, Is.EqualTo(1), p.name + " drives the section it is hinged to");
                else Assert.That(p.surfaces.Length, Is.GreaterThan(0), p.name + " carries aero sections");
                Assert.That(p.displayName, Is.Not.Empty, p.name + " has an MFD name");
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

        // ---- 2026-12-10b (user: "if wing is destroyed, flap is destroyed, ailerons etc. everything should affect the
        // flight model"): control surfaces as parts, damage effects beyond lift, fuselage directional instability ----

        AeroSurface Section(string name) => aircraft.GetComponentsInChildren<AeroSurface>(true).Single(s => s.name == name);

        void Fly(float speed, float seconds, float throttle = 0.7f)
        {
            flight.Body.linearVelocity = new Vector3(0, 0, speed);
            cmd.Throttle = throttle; cmd.pitch = 0f; cmd.roll = 0f;
            Run(seconds);
        }

        [Test]
        public void LosingBothAileronsLeavesOnlyTheTailToRoll()
        {
            Fly(200f, 2f);
            damage.Break(Part("Aileron_L"), "test"); damage.Break(Part("Aileron_R"), "test");
            Assert.That(Section("Wing_Outboard_L").controlIntegrity, Is.Zero, "no aileron: no roll control from that panel");
            Assert.That(Section("Wing_Outboard_R").missingArea, Is.EqualTo(0.18f).Within(1e-3f), "panel lost the aileron's area");
            Assert.That(Part("WingFold_R").Separated, Is.False, "outer wing still attached");
            cmd.roll = 1f;
            Run(1.5f);
            // intact: ~170° in 1.5 s at full stick; the differential stabilators alone manage well under that
            Assert.That(flight.State.rollDegrees, Is.InRange(15f, 110f), "roll rate cut to the differential tail's share");
        }

        [Test]
        public void LostFlapWithFlapsDownRollsTheJet()
        {
            cmd.flaps = 1f;
            Fly(95f, 6f, 0.55f);
            Assert.That(flight.EffectiveFlaps, Is.GreaterThan(0.95f));
            damage.Break(Part("Flap_R"), "test");
            Assert.That(Section("Wing_Inboard_R").controlIntegrity, Is.Zero);
            cmd.roll = 0f;
            Run(4f);
            Assert.That(flight.State.rollDegrees, Is.GreaterThan(15f), "lift lost behind the right wing: right wing drops");
        }

        [Test]
        public void BothFinsLostTheJetYawsAway()
        {
            Fly(200f, 2f);
            damage.Break(Part("Jet_Fin_L"), "test"); damage.Break(Part("Jet_Fin_R"), "test");
            float maxBeta = 0f;
            for (float t = 0; t < 10f; t += Dt) { flight.Step(Dt); Physics.Simulate(Dt); maxBeta = Mathf.Max(maxBeta, Mathf.Abs(flight.State.sideslip)); }
            Assert.That(maxBeta, Is.GreaterThan(20f), "no fins: the forebody swings the nose out of the wind");
        }

        [Test]
        public void OneFinLostStaysDirectionallyStable()
        {
            Fly(200f, 2f);
            damage.Break(Part("Jet_Fin_R"), "test");
            Assert.That(Part("Rudder_R").Separated, Is.True, "rudder went with its fin");
            float maxBeta = 0f;
            for (float t = 0; t < 10f; t += Dt) { flight.Step(Dt); Physics.Simulate(Dt); maxBeta = Mathf.Max(maxBeta, Mathf.Abs(flight.State.sideslip)); }
            Assert.That(maxBeta, Is.LessThan(15f), "one fin still keeps the nose roughly into the wind");
        }

        [Test]
        public void HeavilyDamagedControlSurfaceJams()
        {
            Fly(200f, 1f);
            cmd.roll = 1f; Run(0.5f);
            int i = flight.rig.IndexOf("Aileron_L");
            float deflected = flight.rig.CurrentAngleDegrees(i);
            Assert.That(Mathf.Abs(deflected), Is.GreaterThan(3f));
            Part("Aileron_L").Damage(0.8f);
            damage.ApplyControlDamage();
            Assert.That(Part("Aileron_L").Jammed, Is.True);
            cmd.roll = -1f; Run(0.5f);
            Assert.That(flight.rig.CurrentAngleDegrees(i), Is.EqualTo(deflected).Within(0.01f), "jammed aileron no longer follows the stick");
            Assert.That(damage.DamageSummary(), Does.Contain("L AILERON JAM"));
        }

        [Test]
        public void PanelDamageAddsDragLowersStallAndWeakensItsControl()
        {
            var wing = Section("Wing_Inboard_L");
            float stall0 = wing.EffectiveStallDegrees;
            Vector3 v = flight.Body.linearVelocity.normalized;
            float drag0 = -Vector3.Dot(wing.ComputeForce(flight.Body, 1f, 0f, out _), v);
            Part("Jet_Wing_L").Damage(0.6f);
            Assert.That(wing.integrity, Is.LessThan(0.8f));
            Assert.That(wing.EffectiveStallDegrees, Is.LessThan(stall0 - 2f), "damaged panel stalls earlier");
            Assert.That(-Vector3.Dot(wing.ComputeForce(flight.Body, 1f, 0f, out _), v), Is.GreaterThan(drag0 * 1.5f), "damaged skin adds drag");
        }

        [Test]
        public void LostWingTakesItsBodyLiftLeavesARootAndShowsOnTheMfd()
        {
            Fly(200f, 1f);
            damage.Break(Part("Jet_Wing_R"), "test");
            Assert.That(Section("Body_LEX_R").missingArea, Is.EqualTo(0.4f).Within(1e-3f), "lift carried over onto the body goes too");
            Assert.That(Section("Body_LEX_L").missingArea, Is.Zero);
            Assert.That(Mathf.Abs(Part("Jet_Wing_R").StubLocal.x), Is.InRange(0.8f, 2.6f), "torn root at the wing root");
            Assert.That(Part("Flap_R").Separated && Part("Aileron_R").Separated, Is.True, "flap and aileron went with the wing");
            string mfd = damage.DamageSummary();
            Assert.That(mfd, Does.Contain("R WING OFF"));
            Assert.That(mfd, Does.Not.Contain("R FLAP"), "parts that left with the wing are not listed again");
        }

        [Test]
        public void OneWingedJetCannotBeHeldBelowAbout190MetresPerSecond()
        {
            Fly(150f, 2f, 0.62f);
            damage.Break(Part("Jet_Wing_R"), "test");
            float maxBank = 0f;
            for (float t = 0; t < 12f; t += Dt)
            {
                var s = flight.State;   // an ideal pilot trying to keep the wings level and the speed down
                cmd.roll = Mathf.Clamp(-s.rollDegrees * 0.04f - s.bodyRatesDegPerSec.z * 0.01f, -1f, 1f);
                cmd.pitch = Mathf.Clamp(-s.verticalSpeed * 0.02f, -1f, 1f);
                cmd.Throttle = Mathf.Clamp01(0.62f + (150f - s.airspeed) * 0.05f);
                flight.Step(Dt); Physics.Simulate(Dt);
                if (t > 2f) maxBank = Mathf.Max(maxBank, Mathf.Abs(flight.State.rollDegrees));
            }
            Assert.That(maxBank, Is.GreaterThan(60f), "too slow to fight the remaining wing's lift: the jet rolls away");
        }

        [Test]
        public void RepeatedImpactsWearAPartOutAndTearItOff()
        {
            // Review 2026-12-10c: a part worn to 0 % by small impacts stayed on the jet (only over-g/overspeed broke it).
            var stab = Part("Stabilator_L");
            float speed = stab.impactBreakSpeed * 0.6f;              // 30 % per hit, below the instant-break speed
            damage.Impact(stab, speed); damage.Impact(stab, speed); damage.Impact(stab, speed);
            Assert.That(stab.Separated, Is.False, "three light hits damage it");
            Assert.That(flightStruct(), Is.EqualTo(stab.Health).Within(1e-4f), "flight MFD STRUCT shows the weakest part");
            damage.Impact(stab, speed);
            Assert.That(stab.Separated, Is.True, "the hit that wears it out tears it off");
            Assert.That(damage.SeparatedCount, Is.EqualTo(1));
            damage.Break(Part("Jet_Wing_R"), "test");
            Assert.That(damage.SeparatedCount, Is.EqualTo(5), "wing + outer wing + aileron + flap counted with the stab");
            float flightStruct() { flight.Step(Dt); return flight.State.structureHealth; }
        }

        [Test]
        public void HardLandingOrOverspeedOnTheWheelsIsACrash()
        {
            // Wheels are raycasts and never collide, so a 15 m/s arrival used to leave the jet untouched (2026-12-10c).
            damage.CheckLanding(false, -2f, new Vector3(0, -2, 75));
            damage.CheckLanding(true, -3f, new Vector3(0, -3, 75));
            Assert.That(damage.Crashed, Is.False, "a firm 3 m/s touchdown at 75 m/s is fine");
            damage.CheckLanding(false, -9f, new Vector3(0, -9, 75));
            damage.CheckLanding(true, -9f, new Vector3(0, -9, 75));
            Assert.That(damage.Crashed, Is.True, "9 m/s sink collapses the gear");
            StringAssert.Contains("hard landing", damage.LastEvent);
        }

        [Test]
        public void LandingFarTooFastBurstsTheTyres()
        {
            damage.CheckLanding(false, -1f, new Vector3(0, -1, 200));
            damage.CheckLanding(true, -1f, new Vector3(0, -1, 200));
            Assert.That(damage.Crashed, Is.True);
            StringAssert.Contains("tyres", damage.LastEvent);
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
