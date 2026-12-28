using System.Linq;
using AeroSimVR.Flight;
using AeroSimVR.XR;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AeroSimVR.Tests
{
    /// <summary>Hits traced through the airframe (2026-12-22): what a round crosses is what stops working; fires, leaks,
    /// graded landings, tail break-off. Runs on both aircraft.</summary>
    [TestFixture("FA18Inspired"), TestFixture("F22Inspired")]
    public sealed class InternalDamageTests
    {
        const float Dt = 0.02f;
        readonly string id;
        UnityEngine.SceneManagement.Scene scene; PhysicsScene physics; GameObject jet; FlightModel f; AircraftCommandBuffer cmd; AircraftSystems sys; AircraftDamage dmg; AircraftInternals inside; SimulationMode prev;
        public InternalDamageTests(string id) => this.id = id;

        [SetUp]
        public void SetUp()
        {
            prev = Physics.simulationMode; Physics.simulationMode = SimulationMode.Script; scene = EditorSceneManager.NewPreviewScene(); physics = scene.GetPhysicsScene();
            jet = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/AeroSimVR/Prefabs/Aircraft/{id}.prefab")); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(jet, scene);   // not a prefab link: parts must be able to leave
            foreach (var i in jet.GetComponentsInChildren<ControllerFlightInput>()) i.enabled = false;
            jet.transform.position = new Vector3(0, 3000, 0);
            sys = jet.GetComponent<AircraftSystems>(); f = jet.GetComponent<FlightModel>(); cmd = jet.GetComponent<AircraftCommandBuffer>(); dmg = jet.GetComponent<AircraftDamage>(); inside = jet.GetComponent<AircraftInternals>();
            sys.hotStart = true; f.Initialise(); sys.StartAirborne(); Physics.SyncTransforms(); f.Body.linearVelocity = Vector3.forward * 220f; cmd.Throttle = 0.6f; inside.Initialise(); inside.Seed(7);
        }
        [TearDown] public void TearDown() { if (jet != null) Object.DestroyImmediate(jet); EditorSceneManager.ClosePreviewScene(scene); Physics.simulationMode = prev; }

        void Run(float s) { for (float t = 0; t < s; t += Dt) { sys.Step(Dt); f.Step(Dt); physics.Simulate(Dt); dmg.Step(Dt); } }
        AircraftInternals.Component C(string n) => inside.components.Single(c => c.displayName == n);
        void Shoot(Vector3 local, Vector3 dir, int rounds) { for (int i = 0; i < rounds; i++) inside.Hit(jet.transform.TransformPoint(local), jet.transform.TransformDirection(dir), 1f); }

        [Test]
        public void RoundsHurtOnlyWhatTheyCross()
        {
            Shoot(C("ENG 1").Centre, Vector3.up, 2);
            Assert.That(C("ENG 1").Health, Is.LessThan(0.8f)); Assert.That(C("ENG 2").Health, Is.EqualTo(1f)); Assert.That(C("RADAR").Health, Is.EqualTo(1f));
            Assert.That(inside.Hit(jet.transform.position + Vector3.up * 30f, Vector3.right, 1f), Is.False, "a round 30 m above the jet misses");
        }

        [Test]
        public void ShotEngineLosesThrustThenFails()
        {
            Run(1f); float before = f.engines[0].Condition; inside.Wound(C("ENG 1"), 0.5f, false); Run(0.5f);
            Assert.That(before, Is.EqualTo(1f)); Assert.That(f.engines[0].Condition, Is.EqualTo(0.5f).Within(0.02f)); Assert.That(f.engines[0].State, Is.EqualTo(EngineState.Running));
            inside.Wound(C("ENG 1"), 0.5f, false); Run(0.2f);
            Assert.That(f.engines[0].State, Is.EqualTo(EngineState.Failed)); Assert.That(f.engines[1].State, Is.EqualTo(EngineState.Running)); Assert.That(dmg.Crashed, Is.False);
            StringAssert.Contains("ENG 1", dmg.DamageSummary());
        }

        [Test]
        public void HoledTankLeaksFuelAndWeight()
        {
            Run(0.5f); float fuel = f.FuelKg, mass = f.Body.mass; Run(4f); float burnt = fuel - f.FuelKg;
            inside.Wound(C("AFT TANK"), 0.6f, false); fuel = f.FuelKg; Run(4f);
            Assert.That(burnt, Is.GreaterThan(0.5f), "engines burn fuel"); Assert.That(fuel - f.FuelKg, Is.GreaterThan(burnt + 20f)); Assert.That(f.Body.mass, Is.LessThan(mass - 20f));
        }

        [Test]
        public void ShuttingTheEngineDownStarvesItsFire()
        {
            inside.Ignite(C("ENG 2")); Run(6f); Assert.That(C("ENG 2").Fire, Is.GreaterThan(0.5f));
            Assert.That(sys.SetSwitch(SwitchFunction.Engine2, 0), Is.True); Run(12f); Assert.That(C("ENG 2").Fire, Is.Zero); Assert.That(dmg.Crashed, Is.False);
        }

        [Test]
        public void BurningFuselageTankFinallyExplodes()
        {
            inside.Ignite(C("AFT TANK")); Run(10f); Assert.That(dmg.Crashed, Is.False, "there is time to react");
            for (int i = 0; i < 40 && !dmg.Crashed; i++) inside.Step(1f);
            Assert.That(dmg.Crashed, Is.True); StringAssert.Contains("exploded", dmg.LastEvent);
        }

        [Test]
        public void LosingBothHydraulicCircuitsFreezesTheControls()
        {
            inside.Wound(C("HYD A"), 1f, false); for (int i = 0; i < 90; i++) inside.Step(1f);
            Assert.That(f.rig.Hydraulics, Is.InRange(0.5f, 0.75f), "one circuit left: slower");
            inside.Wound(C("HYD B"), 1f, false); for (int i = 0; i < 90; i++) inside.Step(1f);
            Assert.That(f.rig.Hydraulics, Is.Zero);
        }

        [Test]
        public void FlightComputerLossGivesDirectLaw()
        {
            Assert.That(f.DirectLaw, Is.False); inside.Wound(C("FLCS"), 0.9f, false); Run(0.1f); Assert.That(f.DirectLaw, Is.True);
            inside.Wound(C("RADAR"), 0.9f, false); Assert.That(inside.RadarWorks, Is.False); Assert.That(inside.GunWorks, Is.True);
        }

        [Test]
        public void MissileBurstHurtsTheNearSideMost()
        {
            inside.Blast(jet.transform.TransformPoint(new Vector3(-7f, 1f, -2f)), 80f);
            float Side(string tag) => dmg.parts.Where(p => p.name.EndsWith(tag)).Sum(p => 1f - p.Health);
            TestContext.WriteLine($"{id} left {Side("_L"):0.00} right {Side("_R"):0.00}\n{dmg.DamageSummary()}");
            Assert.That(Side("_L"), Is.GreaterThan(Side("_R"))); Assert.That(Side("_L"), Is.GreaterThan(0.3f)); Assert.That(dmg.Crashed, Is.False, "one missile near the wingtip is survivable");
        }

        [Test]
        public void GradedLandings()
        {
            void Touch(float sink) { dmg.CheckLanding(false, -sink, new Vector3(0, -sink, 70)); dmg.CheckLanding(true, -sink, new Vector3(0, -sink, 70)); }
            Touch(3f); Assert.That(dmg.AnyDamage, Is.False, "3 m/s is a normal firm landing");
            Touch(6f); Assert.That(C("L GEAR").Health, Is.LessThan(1f), "6 m/s strains the gear"); Assert.That(sys.LegFailed(1) || sys.LegFailed(2), Is.False);
            Touch(6.9f); Assert.That(sys.LegFailed(1) ^ sys.LegFailed(2), Is.True, "one main leg goes first"); Assert.That(dmg.Crashed, Is.False);
            Touch(9f); Assert.That(sys.LegFailed(0) && sys.LegFailed(1) && sys.LegFailed(2), Is.True); Assert.That(dmg.Crashed, Is.False, "belly landing");
            Touch(10f); Assert.That(dmg.Crashed, Is.True);
        }

        [Test]
        public void WheelsUpLandingSlidesToAStopOnTheBelly()
        {
            var g = new GameObject("Ground"); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(g, scene); g.AddComponent<BoxCollider>().size = new Vector3(400, 10, 6000); g.transform.position = new Vector3(0, -5, 2000);
            jet.transform.position = new Vector3(0, 2.4f, 0); Physics.SyncTransforms(); f.Body.linearVelocity = new Vector3(0, -1.5f, 75f); cmd.Throttle = 0f;
            void Slide(float t) { for (float k = 0; k < t; k += Dt) { sys.Step(Dt); f.Step(Dt); physics.Simulate(Dt); } }
            Slide(6f);      // settles through ground effect first, then slides
            float low = f.Body.GetComponentsInChildren<Collider>().Where(c => c is not WheelCollider && c.enabled).Min(c => c.bounds.min.y);
            Assert.That(low, Is.LessThan(0.1f), "rests on its belly, not on hidden wheels"); Assert.That(f.State.airspeed, Is.InRange(5f, 65f), "friction slows it");
            Slide(22f); Assert.That(f.State.airspeed, Is.LessThan(5f));
        }

        [Test]
        public void BellyImpactIsGraded()
        {
            inside.Slam(2f); Assert.That(inside.BodyHealth, Is.EqualTo(1f)); Assert.That(inside.AnyDamage, Is.False, "a smooth belly landing does no more than scrape");
            inside.Slam(6f); float soft = inside.BodyHealth; inside.Slam(11f);
            Assert.That(soft, Is.InRange(0.7f, 0.95f)); Assert.That(inside.BodyHealth, Is.LessThan(soft - 0.3f)); Assert.That(C("FWD TANK").Health, Is.LessThan(0.9f)); Assert.That(dmg.SeparatedCount, Is.Zero);
        }

        [TestCase(20f, false)] [TestCase(60f, true)]
        public void HardImpactOnAnyPartIsACrash(float speed, bool crash)
        {
            dmg.Impact(dmg.parts.Single(p => p.name == "Jet_Wing_R"), speed); Assert.That(dmg.Crashed, Is.EqualTo(crash));
        }

        [Test]
        public void NoseFirstIntoTheGroundIsACrash()
        {
            var nose = dmg.parts.Single(p => p.name == "Jet_Nose");
            dmg.Impact(nose, 25f); Assert.That(dmg.Crashed, Is.True);
        }

        [Test]
        public void TornOffWingDoesNotHitItsOwnJet()
        {
            Run(0.2f); var wing = dmg.parts.Single(p => p.name == "Jet_Wing_L"); dmg.Break(wing, "test");
            foreach (var c in f.Body.GetComponentsInChildren<Collider>())
                foreach (var o in wing.GetComponentsInChildren<Collider>()) Assert.That(Physics.GetIgnoreCollision(o, c), Is.True, o.name + " / " + c.name);
            var spin = f.Body.angularVelocity; physics.Simulate(Dt);
            Assert.That((f.Body.angularVelocity - spin).magnitude, Is.LessThan(0.05f), "no kick from the loose wing");
        }

        [Test]
        public void ShotThroughBodyBreaksTheAirframe()
        {
            // skin panels go first (2026-12-24), then the tail section breaks off
            var tail = dmg.parts.Single(p => p.name == "Jet_Tail");
            for (int i = 0; i < 80 && !dmg.Crashed && !tail.Separated; i++) inside.Hit(jet.transform.TransformPoint(new Vector3(0, 0, -1f)), jet.transform.up, 1f);
            Assert.That(tail.Separated, Is.True); Assert.That(dmg.Crashed, Is.False); Assert.That(f.engines.All(e => e.State == EngineState.Failed), Is.True, "engines went with the tail"); Assert.That(dmg.parts.Single(p => p.name == "Jet_Fin_L").Separated, Is.True);
            Assert.That(dmg.parts.Single(p => p.name == "Jet_Spine").Separated, Is.True, "the cover in the line of fire is gone too");
        }
    }
}
