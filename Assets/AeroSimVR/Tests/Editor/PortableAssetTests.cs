using System.Linq;
using AeroSimVR.Avionics;
using AeroSimVR.EditorTools;
using AeroSimVR.Flight;
using AeroSimVR.XR;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEngine;

namespace AeroSimVR.Tests
{
    /// <summary>The jet as a drag-and-drop asset: seats its own pilot, keeps a recenter, verifies its own install.</summary>
    public class PortableAssetTests
    {
        GameObject aircraft;
        XROrigin origin;
        SeatCalibration createdCalibration;

        [TearDown]
        public void TearDown()
        {
            if (origin != null) Object.DestroyImmediate(origin.gameObject);
            if (createdCalibration != null) Object.DestroyImmediate(createdCalibration.gameObject);
            if (aircraft != null) Object.DestroyImmediate(aircraft);
        }

        GameObject Jet() => Object.Instantiate(AeroSimJetTools.FindJetPrefab(), new Vector3(0, 2, 0), Quaternion.identity);

        [Test]
        public void DroppedInJetBuildsASeatedPilotRigAtTheEye()
        {
            aircraft = Jet();
            var rig = aircraft.GetComponent<CockpitPilotRig>();
            Assert.That(rig, Is.Not.Null, "prefab carries CockpitPilotRig");
            rig.useSceneXrOrigin = false; rig.disableOtherMainCameras = false;   // leave the open scene alone
            Assert.That(rig.SeatPilot(), Is.True);
            origin = rig.SeatedOrigin; createdCalibration = rig.CreatedCalibration;
            Assert.That(rig.BuiltRig, Is.True);
            Assert.That(origin.transform.IsChildOf(aircraft.transform), "rig travels with the jet");
            var seat = aircraft.GetComponent<SeatAdjuster>();
            Assert.That(seat.origin, Is.SameAs(origin), "seat adjuster drives the rig");
            var hands = origin.GetComponentsInChildren<CockpitHand>(true);
            Assert.That(hands.Select(h => h.hand), Is.EquivalentTo(new[] { Hand.Left, Hand.Right }), "two cockpit hands");
            Vector3 offset = origin.CameraFloorOffsetObject.transform.position;
            Assert.That(Vector3.Distance(offset, seat.eyeAnchor.position), Is.LessThan(0.005f), "untracked head sits on the pilot's eye");
            Assert.That(aircraft.GetComponentInChildren<HudRenderer>(true).eye, Is.SameAs(origin.Camera.transform), "HUD uses the pilot camera");
            Assert.That(rig.SeatPilot(), Is.False, "a second call does nothing once a pilot is seated");
        }

        [Test]
        public void MovingTheSeatKeepsARecenter()
        {
            // Review 2026-12-10c: seat moves wrote absolute positions and undid a recenter.
            aircraft = Jet();
            var seat = aircraft.GetComponent<SeatAdjuster>();
            origin = new GameObject("Test Origin").AddComponent<XROrigin>();
            origin.transform.SetParent(aircraft.transform, false);
            seat.origin = origin;
            seat.Apply(Vector2.zero);
            Vector3 recentered = origin.transform.position + aircraft.transform.right * 0.07f;   // as SeatCalibration.Recenter would
            origin.transform.position = recentered;
            Vector3 eye0 = seat.eyeAnchor.position;
            seat.Apply(new Vector2(0.05f, 0.03f));
            Vector3 expected = recentered + aircraft.transform.forward * 0.05f + aircraft.transform.up * 0.03f;
            Assert.That(Vector3.Distance(origin.transform.position, expected), Is.LessThan(1e-4f), "seat move adds to the recentered origin");
            Assert.That(Vector3.Distance(seat.eyeAnchor.position, eye0 + aircraft.transform.forward * 0.05f + aircraft.transform.up * 0.03f), Is.LessThan(1e-4f));
            seat.Apply(new Vector2(1f, 1f));
            Assert.That(seat.Offset, Is.EqualTo(seat.range), "still clamped to the seat range");
        }

        [Test]
        public void VerifyInstallPassesColdStartAndTakeOff()
        {
            var report = AeroSimJetTools.VerifyInstall(out bool ok);
            TestContext.WriteLine(report);
            Assert.That(ok, Is.True, report);
        }

        [Test]
        public void PackageHoldsTheJetAndRuntimeButNoProjectTools()
        {
            var type = System.Type.GetType("AeroSimVR.EditorTools.AssetPackageExport, AeroSimVR.Editor");
            Assume.That(type, Is.Not.Null, "project tools compiled (OpenXR present)");
            var paths = (string[])type.GetMethod("PackagePaths").Invoke(null, null);
            Assert.That(paths, Does.Contain("Assets/AeroSimVR/Prefabs/Aircraft/FA18Inspired.prefab"));
            Assert.That(paths, Does.Contain("Assets/AeroSimVR/Runtime/AeroSimVR.Runtime.asmdef"));
            Assert.That(paths, Does.Contain("Assets/AeroSimVR/Editor/Portable/AeroSimJetTools.cs"));
            Assert.That(paths, Does.Contain("Assets/AeroSimVR/Shaders/HudOverlay.shader"));
            Assert.That(paths.Any(p => p.EndsWith("LiberationSans SDF.asset")), "TMP font it uses");
            Assert.That(paths.Where(p => p.EndsWith(".cs")).All(p => p.Contains("/Runtime/") || p.Contains("/Editor/Portable/")), "only runtime and portable scripts");
            Assert.That(paths.Any(p => p.Contains("/Scenes/") || p.Contains("/Tests/") || p.Contains("FA18_VisualReview")), Is.False);
            foreach (var p in paths) Assert.That(AssetDatabase.AssetPathToGUID(p), Is.Not.Empty, p);
        }
    }
}
