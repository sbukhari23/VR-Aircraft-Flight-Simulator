using System.Linq;
using AeroSimVR.Audio;
using AeroSimVR.Avionics;
using AeroSimVR.Flight;
using AeroSimVR.XR;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AeroSimVR.Tests
{
    /// <summary>Helmet display, outside camera, pause buttons and the flap lever (2026-12-25).</summary>
    public sealed class HelmetAndCameraTests
    {
        GameObject jet; Transform head; Camera eye; bool shown;

        [SetUp] public void SetUp() { shown = HelmetDisplay.Shown; HelmetDisplay.Shown = true; }
        [TearDown] public void TearDown()
        {
            if (jet != null) { jet.GetComponent<OutsideView>().Show(OutsideView.Mode.Cockpit); Object.DestroyImmediate(jet); }
            foreach (var o in new Object[] { head != null ? head.gameObject : null }) if (o != null) Object.DestroyImmediate(o);
            HelmetDisplay.Shown = shown; CabinAcoustics.Reset();
        }

        void Spawn(string name)
        {
            jet = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AeroSimVR/Prefabs/Aircraft/" + name + ".prefab"), new Vector3(0f, 3000f, 0f), Quaternion.identity);
            jet.GetComponent<AircraftSystems>().hotStart = true; jet.GetComponent<FlightModel>().Initialise(); jet.GetComponent<AircraftSystems>().Initialise(); jet.GetComponent<AircraftSystems>().StartAirborne();
            var seat = jet.GetComponent<SeatAdjuster>().eyeAnchor;
            eye = new GameObject("Test Head") { tag = "MainCamera" }.AddComponent<Camera>(); head = eye.transform; head.SetParent(null); head.SetPositionAndRotation(seat.position, seat.rotation);
            jet.GetComponentInChildren<HudRenderer>().eye = head;
        }

        [TestCase("FA18Inspired"), TestCase("F22Inspired")]
        public void FlightPathStaysInViewBesideTheHud(string name)
        {
            Spawn(name); var body = jet.GetComponent<Rigidbody>(); body.linearVelocity = Quaternion.Euler(0f, 60f, 0f) * new Vector3(0f, 0f, 200f);
            head.rotation = Quaternion.LookRotation(body.linearVelocity, Vector3.up); var helmet = jet.GetComponent<HelmetDisplay>(); helmet.Render(); Assert.That(helmet.Active, Is.True);
            var mesh = jet.transform.Find("Helmet Symbols").GetComponent<MeshFilter>().sharedMesh;
            Assert.That(mesh.vertices.Count(v => Vector3.Angle(v, body.linearVelocity) < 3f), Is.GreaterThan(20), "the marker lies on the true direction of flight"); Assert.That(helmet.LabelsUsed, Is.GreaterThan(2));
            HelmetDisplay.Shown = false; helmet.Render(); Assert.That(helmet.Active, Is.False);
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

        [TestCase("FA18Inspired"), TestCase("F22Inspired")]
        public void TheHudGlassIsWide(string name)
        {
            Spawn(name); var h = jet.GetComponentInChildren<HudRenderer>(); Assert.That(h.windowHalfExtents.x * 2f, Is.GreaterThan(0.26f)); Assert.That(h.symbolScale, Is.GreaterThan(1.1f));
        }
    }
}
