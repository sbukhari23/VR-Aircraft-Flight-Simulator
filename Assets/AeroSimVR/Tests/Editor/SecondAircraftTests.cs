using System.Linq;
using AeroSimVR.Combat;
using AeroSimVR.Flight;
using AeroSimVR.XR;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AeroSimVR.Tests
{
    /// <summary>The F-22A: asset budget and completeness, handling, thrust vectoring, weapon bay.</summary>
    public class SecondAircraftTests
    {
        const string PrefabPath = "Assets/AeroSimVR/Prefabs/Aircraft/F22Inspired.prefab";
        const float Dt = 0.02f;
        UnityEngine.SceneManagement.Scene scene; PhysicsScene physics; GameObject jet; FlightModel f; AircraftCommandBuffer cmd; AircraftSystems sys; AircraftDamage dmg; SimulationMode prev;

        void Spawn(float altitude, float speed)
        {
            jet = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath), scene);
            foreach (var i in jet.GetComponentsInChildren<ControllerFlightInput>()) i.enabled = false;
            jet.transform.position = new Vector3(0, altitude, 0);
            sys = jet.GetComponent<AircraftSystems>(); f = jet.GetComponent<FlightModel>(); cmd = jet.GetComponent<AircraftCommandBuffer>(); dmg = jet.GetComponent<AircraftDamage>();
            sys.hotStart = true; f.Initialise(); sys.StartAirborne(); Physics.SyncTransforms(); f.Body.linearVelocity = Vector3.forward * speed;
        }
        void Run(float s, System.Action each = null) { for (float t = 0; t < s; t += Dt) { each?.Invoke(); sys.Step(Dt); f.Step(Dt); physics.Simulate(Dt); dmg.Step(Dt); } }

        [SetUp] public void SetUp() { prev = Physics.simulationMode; Physics.simulationMode = SimulationMode.Script; scene = EditorSceneManager.NewPreviewScene(); physics = scene.GetPhysicsScene(); }
        [TearDown] public void TearDown() { if (jet != null) Object.DestroyImmediate(jet); EditorSceneManager.ClosePreviewScene(scene); Physics.simulationMode = prev; }

        [Test]
        public void PrefabIsCompleteAndWithinBudget()
        {
            var p = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath); Assert.That(p, Is.Not.Null);
            long tris = p.GetComponentsInChildren<MeshFilter>(true).Where(m => m.sharedMesh != null).Sum(m => Enumerable.Range(0, m.sharedMesh.subMeshCount).Sum(i => (long)m.sharedMesh.GetIndexCount(i) / 3));
            Assert.That(tris, Is.LessThan(40000));      // 40,000 per aircraft since 2026-12-24 (was 25,000)
            Assert.That(p.GetComponentsInChildren<Component>(true).Count(c => c == null), Is.Zero, "missing scripts");
            Assert.That(p.GetComponentsInChildren<Renderer>(true).Where(r => r is MeshRenderer).SelectMany(r => r.sharedMaterials).Count(m => m == null), Is.Zero, "missing materials");
            Assert.That(p.GetComponentsInChildren<BreakablePart>(true).Length, Is.EqualTo(44), "38 as on the first jet plus six weapon-bay doors");
            Assert.That(p.GetComponent<WeaponBayAnimator>().doors.Length, Is.EqualTo(6), "four main-bay doors, two side-bay doors");
            Assert.That(p.GetComponentsInChildren<AeroSimVR.Avionics.GlassDisplay>(true).Length, Is.EqualTo(7), "six displays and the data readout"); Assert.That(p.GetComponentsInChildren<AeroSimVR.Avionics.GaugeNeedle>(true), Is.Empty);
            Assert.That(p.GetComponent<FlightModel>().nozzleVisuals.Length, Is.EqualTo(2));
            Assert.That(p.GetComponent<AeroSimVR.Audio.AircraftAudio>().engineIdleLoop, Is.Not.Null);
        }

        [Test]
        public void HandsOffIsStableAndReachesTheGLimit()
        {
            Spawn(3000, 230); cmd.Throttle = 0.6f; Run(6f);
            Assert.That(Mathf.Abs(f.State.rollDegrees), Is.LessThan(5f)); Assert.That(f.State.loadFactor, Is.EqualTo(1f).Within(0.25f));
            Assert.That(Mathf.Abs(f.State.verticalSpeed), Is.LessThan(12f));
            float g = 0f; cmd.pitch = 1f; Run(2.5f, () => g = Mathf.Max(g, f.State.loadFactor));
            TestContext.WriteLine($"max g {g:0.0} aoa {f.State.angleOfAttack:0.0}");
            Assert.That(g, Is.InRange(7f, 10.4f)); Assert.That(dmg.AnyDamage, Is.False, "a full pull must not damage the jet");
        }

        [TestCase(220f, 1f, 1f), TestCase(300f, 1f, 1f), TestCase(350f, 1f, 1f), TestCase(400f, 1f, 1f), TestCase(350f, 0f, -1f)]
        public void NoPullTheStickAllowsBreaksTheJet(float speed, float pedal, float after)
        {
            Spawn(2500, speed); cmd.Throttle = 1f; Run(0.5f); cmd.pitch = 1f; cmd.yaw = pedal; float most = 0f, least = 0f; void See() { most = Mathf.Max(most, f.State.loadFactor); least = Mathf.Min(least, f.State.loadFactor); }
            Run(3f, See); cmd.pitch = after; Run(3f, See); TestContext.WriteLine($"{speed} m/s: {least:0.0} to {most:0.0} g, weakest part {dmg.WeakestAttachedHealth():0.00}");
            Assert.That(most, Is.LessThan(11f)); Assert.That(least, Is.GreaterThan(-5f)); Assert.That(dmg.AnyDamage, Is.False);
        }

        [Test]
        public void PostStallPullHoldsAboutSixtyDegreesAndRecovers()
        {
            Spawn(5000, 120); cmd.Throttle = 1f; Run(2f); cmd.pitch = 1f; float aoa = 0f, nozzle = 0f, beta = 0f, late = 0f; int n = 0; float t = 0f;
            Run(7f, () => { t += Dt; aoa = Mathf.Max(aoa, f.State.angleOfAttack); nozzle = Mathf.Max(nozzle, f.NozzleDegrees); beta = Mathf.Max(beta, Mathf.Abs(f.State.sideslip)); if (t > 4f) { late += f.State.angleOfAttack; n++; } });
            TestContext.WriteLine($"max aoa {aoa:0.0} held {late / n:0.0} nozzle {nozzle:0.0} beta {beta:0.0} V {f.State.airspeed:0} postStall {f.PostStall}");
            Assert.That(aoa, Is.InRange(50f, 70f)); Assert.That(late / n, Is.InRange(45f, 66f), "held, not just swung through"); Assert.That(nozzle, Is.GreaterThan(5f)); Assert.That(beta, Is.LessThan(12f), "must not depart"); Assert.That(f.State.stallWarning, Is.False);
            cmd.pitch = 0f; Run(5f); Assert.That(f.State.angleOfAttack, Is.LessThan(20f), "recovers when the stick is released"); Assert.That(f.PostStall, Is.False);
        }

        [Test]
        public void ThreeQuarterStickStaysBelowTheStall()
        {
            Spawn(5000, 130); cmd.Throttle = 1f; Run(2f); cmd.pitch = 0.8f; float aoa = 0f; Run(5f, () => aoa = Mathf.Max(aoa, f.State.angleOfAttack));
            TestContext.WriteLine($"max aoa {aoa:0.0}"); Assert.That(aoa, Is.LessThan(38f)); Assert.That(f.PostStall && aoa > 38f, Is.False);
        }

        [Test]
        public void PedalTurnsTheNoseAtHighAlpha()
        {
            Spawn(6000, 110); cmd.Throttle = 1f; Run(2f); cmd.pitch = 1f; Run(4f); Vector3 nose = jet.transform.forward; cmd.yaw = 1f; float swept = 0f, beta = 0f; Vector3 last = nose;
            Run(4f, () => { swept += Vector3.Angle(last, jet.transform.forward); last = jet.transform.forward; beta = Mathf.Max(beta, Mathf.Abs(f.State.sideslip)); });
            TestContext.WriteLine($"nose swept {swept:0} deg in 4 s, beta {beta:0}, aoa {f.State.angleOfAttack:0}, V {f.State.airspeed:0}");
            Assert.That(swept, Is.GreaterThan(60f)); Assert.That(beta, Is.LessThan(20f)); Assert.That(f.State.angleOfAttack, Is.GreaterThan(35f));
            cmd.yaw = 0f; cmd.pitch = 0f; Run(6f); Assert.That(f.State.angleOfAttack, Is.LessThan(20f)); Assert.That(f.State.bodyRatesDegPerSec.magnitude, Is.LessThan(25f), "stops turning");
        }

        [Test]
        public void SupercruisesWithoutAfterburner()
        {
            Spawn(12000, 470); cmd.Throttle = f.config.afterburnerThreshold; Run(50f); float m = f.State.mach; Run(10f);
            TestContext.WriteLine($"mach {m:0.00} -> {f.State.mach:0.00} ab {f.State.afterburner}"); Assert.That(f.State.afterburner, Is.False); Assert.That(f.State.mach, Is.InRange(1.4f, 2.1f));
        }

        [Test]
        public void AcceleratesHardFromLowSpeedAndClimbsAway()
        {
            Spawn(1000, 90); cmd.Throttle = 1f; float at200 = 0f, t = 0f; Run(20f, () => { t += Dt; if (at200 == 0f && f.State.airspeed >= 200f) at200 = t; });
            float weight = f.Body.mass * 9.81f; TestContext.WriteLine($"90 to 200 m/s in {at200:0.0} s, thrust/weight {f.State.thrustNewtons / weight:0.00}, V {f.State.airspeed:0}");
            Assert.That(at200, Is.InRange(5f, 14f)); Assert.That(f.State.thrustNewtons / weight, Is.GreaterThan(1.1f)); Assert.That(dmg.AnyDamage, Is.False);
        }

        [Test]
        public void OnlyThisAircraftHasPostStallControl()
        {
            var hornet = AssetDatabase.LoadAssetAtPath<AeroSimVR.Config.AircraftConfig>("Assets/AeroSimVR/Configurations/Aircraft/FA18Inspired.asset");
            Assert.That(hornet.postStallAoaDegrees, Is.Zero); Assert.That(hornet.aoaLimitDegrees, Is.EqualTo(26f)); Assert.That(hornet.thrustVectorDegrees, Is.Zero);
            var raptor = AssetDatabase.LoadAssetAtPath<AeroSimVR.Config.AircraftConfig>("Assets/AeroSimVR/Configurations/Aircraft/F22Inspired.asset");
            Assert.That(raptor.postStallAoaDegrees, Is.EqualTo(60f)); Assert.That(raptor.displayName, Is.EqualTo("F-22A Raptor"));
        }

        [Test]
        public void HudFollowsTheShapeOfTheLeaningGlass()
        {
            Spawn(3000, 220); var hud = jet.GetComponentInChildren<AeroSimVR.Avionics.HudRenderer>(); var o = hud.windowOutline; var g = hud.windowFrame;
            Assert.That(o.Length, Is.InRange(10, 16)); Assert.That(o.Max(p => p.x), Is.EqualTo(0.138f).Within(0.003f), "half width"); Assert.That(o[^1].y - o[0].y, Is.EqualTo(0.276f).Within(0.02f), "glass length");
            float lean = Vector3.Angle(g.up, jet.transform.up); Assert.That(lean, Is.InRange(24f, 30f)); Assert.That(Vector3.Dot(g.up, jet.transform.forward), Is.LessThan(0f), "top leans toward the pilot");
            for (int i = 0; i + 2 < o.Length; i++) { Vector2 a = o[i + 1] - o[i], b = o[i + 2] - o[i + 1]; Assert.That(a.x * b.y - a.y * b.x, Is.GreaterThan(0f), "convex outline at " + i); }
            Vector3 eye = hud.eyeFallback.position; bool Seen(Vector2 p) { Vector3 on = g.TransformPoint(p); return hud.ThroughWindow(eye, eye + (on - eye) * 50f); }
            foreach (var p in o) { Assert.That(Seen(p * 0.97f), "inside " + p); Assert.That(Seen(new Vector2(-p.x, p.y) * 0.97f), "mirrored " + p); Assert.That(Seen(p * 1.03f), Is.False, "outside " + p); }
            Vector3 bore = hud.transform.InverseTransformPoint(eye + jet.transform.forward * (hud.transform.position - eye).magnitude);
            Assert.That(hud.headingText.transform.localPosition.y - bore.y, Is.GreaterThan(0.006f), "heading number clear of the boresight");
            // the layout sits upright in front of the pilot, so circles stay round, and its corners stay on the glass
            Assert.That(Vector3.Angle(hud.transform.forward, jet.transform.forward), Is.LessThan(0.1f));
            foreach (float x in new[] { -1f, 1f }) { Vector3 on = hud.transform.TransformPoint(new Vector3(hud.halfExtents.x * x, 0f, 0f)); Assert.That(hud.ThroughWindow(eye, eye + (on - eye) * 50f), "layout edge on the glass"); }
        }

        [Test]
        public void GlassCockpitShowsLivePages()
        {
            Spawn(3000, 220); Run(1f); var pages = jet.GetComponentsInChildren<AeroSimVR.Avionics.GlassDisplay>(true);
            foreach (var g in pages) { g.Redraw(); Assert.That(g.VertexCount, Is.GreaterThan(3), g.name + " draws"); Assert.That(g.LastText.Trim(), Is.Not.Empty, g.name + " has text"); }
            var c = pages.Single(g => g.name == "SMFD_C_Display"); c.Touch(); c.Redraw(); StringAssert.Contains("NO DAMAGE", c.LastText);
            var l = pages.Single(g => g.name == "SMFD_L_Display"); StringAssert.Contains("ENGINES", l.LastText); l.Touch(); l.Redraw(); StringAssert.Contains("DEFENCE", l.LastText);
            var r = pages.Single(g => g.name == "SMFD_R_Display"); StringAssert.Contains("TERRAIN", r.LastText); r.Touch(); r.Redraw(); StringAssert.Contains("STORES", r.LastText);
            r.body.ForceMeshUpdate(); Assert.That(r.body.fontSize, Is.GreaterThan(r.body.fontSizeMax * 0.8f), "store list readable, not squeezed into a caption box");
            StringAssert.Contains("AOA", pages.Single(g => g.name == "Readout_Display").LastText);
            jet.GetComponent<AircraftInternals>().Wound(jet.GetComponent<AircraftInternals>().components[0], 0.5f, false); c.Redraw(); StringAssert.Contains("ENG 1", c.LastText);
            sys.SetSwitch(SwitchFunction.MfdPower, 0); c.Redraw(); Assert.That(c.VertexCount, Is.Zero, "dark without MFD power");
        }

        [Test]
        public void RollsQuickly()
        {
            Spawn(3000, 250); cmd.Throttle = 0.6f; Run(2f); cmd.roll = 1f; float rate = 0f; Run(1.2f, () => rate = Mathf.Max(rate, Mathf.Abs(f.State.bodyRatesDegPerSec.z)));
            TestContext.WriteLine($"roll rate {rate:0}"); Assert.That(rate, Is.GreaterThan(120f));
        }

        [Test]
        public void TakesOffInAShortRun()
        {
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(ground, scene); ground.transform.position = new Vector3(0, -.5f, 0); ground.transform.localScale = new Vector3(20000, 1, 20000);
            jet = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath), scene);
            foreach (var i in jet.GetComponentsInChildren<ControllerFlightInput>()) i.enabled = false;
            jet.transform.position = new Vector3(0, 1.76f, -4000); sys = jet.GetComponent<AircraftSystems>(); f = jet.GetComponent<FlightModel>(); cmd = jet.GetComponent<AircraftCommandBuffer>(); dmg = jet.GetComponent<AircraftDamage>();
            sys.hotStart = true; f.Initialise(); Physics.SyncTransforms(); Run(2f); Assert.That(f.State.onGround); cmd.Throttle = 1f; float lift = -1f;
            Run(25f, () => { cmd.pitch = f.State.airspeed > 68f ? Mathf.Clamp((12f - f.State.pitchDegrees) * 0.08f, -.3f, .8f) : 0f; if (lift < 0f && !f.State.onGround && f.State.altitude > 6f) lift = jet.transform.position.z + 4000; });
            TestContext.WriteLine($"airborne after {lift:0} m, V {f.State.airspeed:0} alt {f.State.altitude:0}"); Assert.That(lift, Is.InRange(150f, 1500f)); Assert.That(dmg.AnyDamage, Is.False);
        }

        [Test]
        public void WeaponBaySwitchOpensTheDoors()
        {
            Spawn(2000, 200); var w = jet.GetComponent<WeaponSystem>(); w.Initialise(); var bay = jet.GetComponent<WeaponBayAnimator>(); var door = bay.doors[0].door; var mf = door.GetComponent<MeshFilter>();
            float Low() => mf.sharedMesh.vertices.Min(v => jet.transform.InverseTransformPoint(door.TransformPoint(v)).y);
            float closed = Low(); Assert.That(sys.SetSwitch(SwitchFunction.WeaponBay, 1)); w.Step(Dt); for (int i = 0; i < 50; i++) bay.Step(Dt);
            Assert.That(bay.Position, Is.EqualTo(1f)); Assert.That(Low(), Is.LessThan(closed - 0.25f), "doors swing down");
        }
    }
}
