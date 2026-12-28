using System.Linq;
using AeroSimVR.Audio;
using AeroSimVR.Avionics;
using AeroSimVR.Combat;
using AeroSimVR.Flight;
using AeroSimVR.Mission;
using AeroSimVR.XR;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AeroSimVR.Tests
{
    /// <summary>Helmet display, locking by looking, outside camera, pause buttons and the flap lever (2026-12-25).</summary>
    public sealed class HelmetAndCameraTests
    {
        GameObject jet; Transform head; Camera eye; CombatTarget near, side; bool shown;

        [SetUp] public void SetUp() { shown = HelmetDisplay.Shown; HelmetDisplay.Shown = true; CombatTarget.All.Clear(); }
        [TearDown] public void TearDown()
        {
            if (jet != null) { jet.GetComponent<OutsideView>().Show(OutsideView.Mode.Cockpit); Object.DestroyImmediate(jet); }
            foreach (var o in new Object[] { head != null ? head.gameObject : null, near != null ? near.gameObject : null, side != null ? side.gameObject : null }) if (o != null) Object.DestroyImmediate(o);
            HelmetDisplay.Shown = shown; CombatTarget.All.Clear(); CabinAcoustics.Reset();
        }

        void Spawn(string name)
        {
            jet = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AeroSimVR/Prefabs/Aircraft/" + name + ".prefab"), new Vector3(0f, 3000f, 0f), Quaternion.identity);
            jet.GetComponent<AircraftSystems>().hotStart = true; jet.GetComponent<FlightModel>().Initialise(); jet.GetComponent<AircraftSystems>().Initialise(); jet.GetComponent<AircraftSystems>().StartAirborne();
            jet.GetComponent<CombatTarget>().Initialise(); jet.GetComponent<WeaponSystem>().Initialise();
            var seat = jet.GetComponent<SeatAdjuster>().eyeAnchor;
            eye = new GameObject("Test Head") { tag = "MainCamera" }.AddComponent<Camera>(); head = eye.transform; head.SetParent(null); head.SetPositionAndRotation(seat.position, seat.rotation);
            jet.GetComponentInChildren<HudRenderer>().eye = head;
        }

        CombatTarget Bandit(string name, Vector3 at) { var t = new GameObject(name).AddComponent<CombatTarget>(); t.displayName = name; t.transform.position = jet.transform.position + at; t.Initialise(); return t; }

        [TestCase("FA18Inspired"), TestCase("F22Inspired")]
        public void LookingAtATargetChoosesAndLocksItFarOffTheNose(string name)
        {
            Spawn(name); var w = jet.GetComponent<WeaponSystem>(); var helmet = jet.GetComponent<HelmetDisplay>();
            near = Bandit("AHEAD", new Vector3(0f, 0f, 3500f)); side = Bandit("ASIDE", Quaternion.Euler(0f, 55f, 0f) * new Vector3(0f, 0f, 3500f));
            helmet.Render(); Assert.That(helmet.Active, Is.True); Assert.That(w.sight, Is.EqualTo(head));
            w.NextTarget(); Assert.That(w.Target, Is.EqualTo(near));
            head.rotation = Quaternion.LookRotation(side.Position - head.position); helmet.Render();
            w.NextTarget(); Assert.That(w.Target, Is.EqualTo(side), "one press takes the target in view");
            for (int i = 0; i < 30; i++) w.Step(0.1f);
            Assert.That(w.Armed, Is.True); Assert.That(w.Locked, Is.True, "55 degrees off the nose with the helmet sight");
            helmet.Render(); Assert.That(helmet.LineCount, Is.GreaterThan(20)); Assert.That(helmet.LabelsUsed, Is.GreaterThan(5));
            HelmetDisplay.Shown = false; helmet.Render(); Assert.That(w.sight, Is.Null);
            for (int i = 0; i < 30; i++) w.Step(0.1f);
            Assert.That(w.Locked, Is.False, "without it the nose has to point at the target");
        }

        [TestCase(true), TestCase(false)]
        public void ThePressTakesWhatIsLookedAtInTheAirOrOnTheGroundAndThenTheNext(bool helmetOn)
        {
            Spawn("FA18Inspired"); HelmetDisplay.Shown = helmetOn; var w = jet.GetComponent<WeaponSystem>(); var helmet = jet.GetComponent<HelmetDisplay>();
            near = Bandit("AHEAD", new Vector3(0f, 0f, 6000f)); side = Bandit("DEPOT", Quaternion.Euler(20f, 40f, 0f) * new Vector3(0f, 0f, 6000f)); side.airborne = false;
            var second = Bandit("DEPOT 2", Quaternion.Euler(20f, 45f, 0f) * new Vector3(0f, 0f, 6000f)); second.airborne = false;
            try
            {
                w.SetMode(MasterMode.Air); helmet.Render(); w.NextTarget(); Assert.That(w.Target, Is.EqualTo(near));
                head.rotation = Quaternion.LookRotation(side.Position - head.position); helmet.Render(); Assert.That(w.LookedAt(), Is.EqualTo(side));
                w.NextTarget(); Assert.That(w.Target, Is.EqualTo(side), "a ground target although A/A was chosen"); Assert.That(w.Mode, Is.EqualTo(MasterMode.Ground));
                w.NextTarget(); Assert.That(w.Target, Is.EqualTo(second), "again with the same look: the next one there");
                w.NextTarget(); Assert.That(w.Target, Is.EqualTo(side), "and round again");
                head.rotation = Quaternion.LookRotation(near.Position - head.position); helmet.Render();
                w.NextTarget(); Assert.That(w.Target, Is.EqualTo(near)); Assert.That(w.Mode, Is.EqualTo(MasterMode.Air));
            }
            finally { Object.DestroyImmediate(second.gameObject); }
        }

        [TestCase("FA18Inspired"), TestCase("F22Inspired")]
        public void TheHelmetLooksLikeTheHud(string name)
        {
            Spawn(name); var hud = jet.GetComponentInChildren<HudRenderer>(); near = Bandit("AHEAD", new Vector3(0f, 0f, 6000f)); side = Bandit("DEPOT", new Vector3(2500f, -900f, 5000f)); side.airborne = false;
            var helmet = jet.GetComponent<HelmetDisplay>(); jet.GetComponent<WeaponSystem>().NextTarget(); helmet.Render();
            var drawn = jet.transform.Find("Helmet Symbols").GetComponentsInChildren<MeshFilter>().SelectMany(m => m.sharedMesh.colors);
            foreach (var c in drawn) Assert.That(Mathf.Abs(c.r - hud.colour.r) + Mathf.Abs(c.g - hud.colour.g) + Mathf.Abs(c.b - hud.colour.b), Is.LessThan(0.03f), "one colour");
        }

        [Test]
        public void SymbolsLieOnTheTrueDirectionOfTheTarget()
        {
            Spawn("F22Inspired"); side = Bandit("ASIDE", new Vector3(3000f, 800f, 900f)); head.rotation = Quaternion.LookRotation(side.Position - head.position);
            var helmet = jet.GetComponent<HelmetDisplay>(); helmet.Render();
            var points = jet.transform.Find("Helmet Symbols").GetComponentsInChildren<MeshFilter>().SelectMany(m => m.sharedMesh.vertices).ToArray(); Vector3 to = (side.Position - head.position).normalized;      // lines on the sky and lines that go with the head
            Assert.That(points.Count(v => Vector3.Angle(v, to) < 4f), Is.GreaterThan(30)); Assert.That(points.All(v => v.magnitude is > 35f and < 45f), Is.True);
        }

        /// <summary>User, 2026-12-28: "the hud symbology moving or not being in the correct place". The marker used to stop at the edge of the
        /// glass while the visor drew a second one at the true place.</summary>
        [TestCase("FA18Inspired"), TestCase("F22Inspired")]
        public void ThereIsOneFlightPathMarkerAndItIsAtTheTruePlace(string name)
        {
            Spawn(name); var hud = jet.GetComponentInChildren<HudRenderer>(); var helmet = jet.GetComponent<HelmetDisplay>(); var body = jet.GetComponent<Rigidbody>();
            for (int down = 0; down <= 20; down += 2)
            {
                Vector3 d = Quaternion.Euler(down, 0f, 0f) * Vector3.forward; body.linearVelocity = d * 150f; helmet.Render(); hud.Render(); helmet.Render();
                Assert.That(hud.Project(hud.LayoutEye, d, out var place), Is.True); Assert.That((hud.LastFlightPathMarker - place).magnitude, Is.LessThan(1e-4f), $"{down} degrees down: true place on the plane of the glass");
            }
            HelmetDisplay.Shown = false; helmet.Render(); hud.Render(); Assert.That(Mathf.Abs(hud.LastFlightPathMarker.y), Is.LessThanOrEqualTo(hud.halfExtents.y * 0.9f + 1e-4f), "without the visor it stays in view at the edge");
        }

        [Test]
        public void TheHudLayoutStandsStillInFlight()
        {
            Spawn("F22Inspired"); var hud = jet.GetComponentInChildren<HudRenderer>(); hud.Settle(Vector3.zero, 0.02f);
            for (int i = 0; i < 1000; i++) hud.Settle(new Vector3(0.04f, 0f, 0f), 0.02f);
            Assert.That(hud.Settled.x, Is.GreaterThan(0.03f)); hud.Centred(); Assert.That(hud.Settled, Is.EqualTo(Vector3.zero)); Assert.That(hud.MaySettle, Is.True, "just after centring the view");
            typeof(HudRenderer).GetField("settleUntil", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(hud, -1f);
            jet.GetComponent<FlightModel>().Step(0.02f); Assert.That(jet.GetComponent<FlightModel>().State.onGround, Is.False); Assert.That(hud.MaySettle, Is.False, "in the air nothing drags the numbers along");
        }

        [TestCase(0f, 0f, false), TestCase(0f, 14f, true), TestCase(15f, 12f, true), TestCase(90f, 12f, false), TestCase(-80f, 25f, true), TestCase(60f, -10f, false)]
        public void VisorNumbersDoNotLieOnTheInstruments(float side, float down, bool panel)
        {
            Assert.That(HelmetDisplay.ReadingPanel(Quaternion.Euler(down, side, 0f) * Vector3.forward, false), Is.EqualTo(panel));
            Spawn("F22Inspired"); var helmet = jet.GetComponent<HelmetDisplay>(); head.rotation = Quaternion.Euler(down, side, 0f); helmet.Render(); if (panel) Assert.That(helmet.BlockShown, Is.False);
        }

        [Test]
        public void TheTargetNameKeepsClearOfTheVisorNumbers()
        {
            Spawn("F22Inspired"); var helmet = jet.GetComponent<HelmetDisplay>(); var w = jet.GetComponent<WeaponSystem>(); side = Bandit("ASIDE", Quaternion.Euler(-10f, 70f, 0f) * new Vector3(0f, 0f, 6000f));
            head.rotation = Quaternion.LookRotation(side.Position - head.position); helmet.Render(); w.NextTarget(); Assert.That(w.Target, Is.EqualTo(side));
            for (float x = -14f; x <= 14f; x += 2f) for (float y = -4f; y <= 4f; y += 1f)
            {
                head.rotation = Quaternion.LookRotation(side.Position - head.position) * Quaternion.Euler(y, -x, 0f); helmet.Render(); Assert.That(helmet.BlockShown, Is.True);
                var texts = jet.transform.Find("Helmet Symbols").GetComponentsInChildren<TMPro.TextMeshPro>().Where(t => t.enabled).ToArray();
                var label = texts.Single(t => t.text.StartsWith("ASIDE") && t.text.EndsWith(" km")); Vector3 at = head.InverseTransformPoint(label.transform.position); float lx = Mathf.Atan2(at.x, at.z) * Mathf.Rad2Deg, ly = Mathf.Atan2(at.y, at.z) * Mathf.Rad2Deg;
                Assert.That(Mathf.Abs(lx) is > 5.6f and < 14.4f && ly < 1.4f && ly > (lx < 0f ? -4.3f : -1.4f), Is.False, $"target at {x}, {y}: name at {lx:0.0}, {ly:0.0}");
            }
        }

        [Test]
        public void OutsideCameraFollowsAndGivesTheCockpitBack()
        {
            Spawn("FA18Inspired"); var view = jet.GetComponent<OutsideView>(); var helmet = jet.GetComponent<HelmetDisplay>();
            foreach (var m in new[] { OutsideView.Mode.Chase, OutsideView.Mode.Side, OutsideView.Mode.Ahead, OutsideView.Mode.FlyBy })
            {
                view.Show(m); Assert.That(OutsideView.Active, Is.True); Assert.That(eye.enabled, Is.False); Assert.That(CabinAcoustics.External, Is.True);
                Vector3 at = view.Camera.transform.position; Assert.That(Vector3.Distance(at, jet.transform.position), Is.InRange(10f, 130f), m.ToString());
                if (m != OutsideView.Mode.FlyBy) Assert.That(Vector3.Angle(view.Camera.transform.forward, jet.transform.position - at), Is.LessThan(25f), m + " looks at the jet");
                jet.transform.rotation = Quaternion.Euler(0f, 0f, 90f); head.rotation = jet.transform.rotation; view.Step(0.02f);
                Assert.That(Vector3.Angle(view.Camera.transform.up, Vector3.up), Is.LessThan(1f), "the horizon stays level while the jet rolls");
                jet.transform.rotation = head.rotation = Quaternion.identity; helmet.Render(); Assert.That(helmet.Active, Is.False);
            }
            view.Next(); Assert.That(view.Current, Is.EqualTo(OutsideView.Mode.Cockpit)); Assert.That(eye.enabled, Is.True); Assert.That(OutsideView.Active, Is.False); Assert.That(CabinAcoustics.External, Is.False);
        }

        [TestCase("FA18Inspired"), TestCase("F22Inspired")]
        public void PauseAndViewButtonsSitBehindTheSeatSwitches(string name)
        {
            Spawn(name); var b = jet.GetComponentsInChildren<CockpitSessionButton>(); Assert.That(b.Length, Is.EqualTo(2));
            var rockers = jet.GetComponentsInChildren<CockpitRocker>();
            foreach (var x in b)
            {
                Vector3 p = jet.transform.InverseTransformPoint(x.PressCentre); Assert.That(p.x, Is.LessThan(-0.2f), "left console");
                foreach (var r in rockers) Assert.That(p.z, Is.LessThan(jet.transform.InverseTransformPoint(r.PressCentre).z - 0.04f), "behind the seat switches");
            }
            Assert.That(Vector3.Distance(b[0].PressCentre, b[1].PressCentre), Is.GreaterThan(b[0].pressRadius * 1.9f));
            var s = jet.GetComponent<SessionControls>(); Assert.That(s.boardMaterial, Is.Not.Null); Assert.That(s.textMaterial, Is.Not.Null);
        }

        [TestCase("FA18Inspired"), TestCase("F22Inspired")]
        public void TheFlapLeverWorksOnBothJets(string name)
        {
            Spawn(name); var sys = jet.GetComponent<AircraftSystems>();
            var lever = jet.GetComponentsInChildren<CockpitToggleSwitch>().Single(t => t.function == SwitchFunction.Flaps); Assert.That(lever.positionValues.Length, Is.EqualTo(3));
            for (int i = 1; i <= 3; i++) { sys.Cycle(SwitchFunction.Flaps); Assert.That(sys.Get(SwitchFunction.Flaps), Is.EqualTo(i % 3)); }
            sys.SetSwitch(SwitchFunction.Gear, 1); Assert.That(sys.Get(SwitchFunction.Flaps), Is.EqualTo(sys.AutomaticFlaps ? 1 : 0), "the F-22's gear handle takes the flaps along");
        }

        [Test]
        public void HeatSeekersLeaveTheRailsOfTheFA18()
        {
            Spawn("FA18Inspired"); var w = jet.GetComponent<WeaponSystem>(); w.ApplyLoadout(LoadoutTotal.Preset(w.stations, LoadoutPreset.Mixed));
            Assert.That(w.stations[0].left.Concat(w.stations[0].right).Count(), Is.EqualTo(2));
            foreach (var r in w.stations[0].left.Concat(w.stations[0].right)) Assert.That(Mathf.Abs(jet.transform.InverseTransformPoint(r.position).x), Is.GreaterThan(6f), "on the wing tips");
            // what hangs under the wings is what the weapon counters say, and it stays with the panel that carries it
            var places = w.stations.SelectMany(s => s.left.Concat(s.right)).ToArray(); int hung = places.Count(t => t.GetComponentsInChildren<Renderer>().Any(r => r.enabled));
            Assert.That(hung, Is.EqualTo(w.heatSeekers + w.radarMissiles + w.strikeMissiles + w.guidedBombs + w.smallBombs + w.bombs));
            foreach (var t in places) Assert.That(t.parent.name, Does.StartWith("Jet_Wing").Or.StartWith("WingFold"), t.name);
        }

        [TestCase("FA18Inspired"), TestCase("F22Inspired")]
        public void TheHudGlassIsWide(string name)
        {
            Spawn(name); var h = jet.GetComponentInChildren<HudRenderer>(); Assert.That(h.windowHalfExtents.x * 2f, Is.GreaterThan(0.26f)); Assert.That(h.symbolScale, Is.GreaterThan(1.1f));
        }
    }
}
