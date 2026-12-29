using System.Linq;
using AeroSimVR.Avionics;
using AeroSimVR.EditorTools;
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

        [TestCase("FA18Inspired"), TestCase("F22Inspired")]
        public void GlovesTouchSwitchesAndHoldTheControls(string name)
        {
            aircraft = (GameObject)Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AeroSimVR/Prefabs/Aircraft/" + name + ".prefab"));
            var rig = aircraft.GetComponent<CockpitPilotRig>(); rig.useSceneXrOrigin = false; rig.disableOtherMainCameras = false; rig.SeatPilot();
            origin = rig.SeatedOrigin; createdCalibration = rig.CreatedCalibration;
            var hands = origin.GetComponentsInChildren<CockpitHand>(true);
            var stick = aircraft.GetComponentInChildren<VirtualFlightStick>(); var throttle = aircraft.GetComponentInChildren<VirtualThrottle>();
            foreach (var h in hands)
            {
                Assert.That(h.Glove, Is.Not.Null, "every seated hand wears a glove"); Assert.That(h.GetComponentInChildren<MeshRenderer>(), Is.Null, "no capsule any more");
                Assert.That(Vector3.Distance(h.Glove.transform.TransformPoint(PilotGlove.Tip(h.hand)), h.FingerTip), Is.LessThan(1e-3f), "the drawn fingertip is the point that presses");
                Assert.That(Vector3.Distance(h.FingerTip, h.Pose.position), Is.InRange(0.10f, 0.16f));
                Assert.That(h.Glove.GetComponent<SkinnedMeshRenderer>().sharedMesh.triangles.Length / 3, Is.LessThan(2500));
            }
            foreach (var g in new CockpitGrabControl[] { stick, throttle })
                foreach (var pose in new[] { g.rightHandPose, g.leftHandPose })
                { Assert.That(pose, Is.Not.Null); Assert.That(Vector3.Distance(pose.position, g.GrabCentre), Is.LessThan(0.07f), g.name); }
            Vector3 before = aircraft.transform.InverseTransformPoint(throttle.leftHandPose.position); throttle.SetValue(1f);
            Assert.That(aircraft.transform.InverseTransformPoint(throttle.leftHandPose.position).z - before.z, Is.EqualTo(throttle.travelMetres).Within(0.01f), "the hand rides on the lever");
            foreach (var r in aircraft.GetComponentsInChildren<CockpitRocker>())
                Assert.That(Vector3.Distance(r.ContactPoint(r.PressCentre + aircraft.transform.TransformDirection(r.pressAxis) * 0.02f), r.ContactPoint(r.PressCentre - aircraft.transform.TransformDirection(r.pressAxis) * 0.02f)), Is.GreaterThan(0.015f), "the finger picks a half of the rocker");
        }

        /// <summary>User, 2026-12-25: "the thumb goes through the stick", "for throttle it's from the side when it should be from top".</summary>
        [TestCase("FA18Inspired"), TestCase("F22Inspired")]
        public void FingersRestOnTheGripsWithoutGoingThroughThem(string name)
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AeroSimVR/Prefabs/Aircraft/" + name + ".prefab");
            var stick = prefab.GetComponentInChildren<VirtualFlightStick>(true); var throttle = prefab.GetComponentInChildren<VirtualThrottle>(true);
            foreach (var (control, visual) in new (CockpitGrabControl, Transform)[] { (stick, stick.stickVisual), (throttle, throttle.leverVisual) })
            {
                var corners = new System.Collections.Generic.List<Vector3>();
                foreach (var mf in visual.GetComponentsInChildren<MeshFilter>(true)) { var v = mf.sharedMesh.vertices; foreach (int i in mf.sharedMesh.triangles) corners.Add(mf.transform.TransformPoint(v[i])); }
                foreach (var hand in new[] { Hand.Right, Hand.Left })
                {
                    var pose = hand == Hand.Right ? control.rightHandPose : control.leftHandPose; var angles = hand == Hand.Right ? control.rightHandFingers : control.leftHandFingers;
                    Assert.That(angles, Has.Length.EqualTo(PilotGlove.Angles), control.name);
                    for (int f = 0; f < 5; f++)
                    {
                        var p = PilotGlove.Chain(hand, f, angles); string what = $"{control.name}, {hand} hand, finger {f}";
                        for (int bone = 0; bone < 3; bone++)
                            for (int k = 1; k <= 4; k++)
                            {
                                if (f == 4 && bone == 0 && k < 3) continue;            // the ball of the thumb is part of the palm
                                float t = k / 4f, radius = Mathf.Lerp(PilotGlove.Radius[f][bone], PilotGlove.Radius[f][bone + 1], t);
                                Assert.That(Distance(corners, pose.TransformPoint(Vector3.Lerp(p[bone], p[bone + 1], t))), Is.GreaterThan(radius - 0.002f), what + " goes into the grip");
                            }
                        Assert.That(Distance(corners, pose.TransformPoint(p[3])) - PilotGlove.Radius[f].w, Is.LessThan(0.007f), what + " hangs in the air");
                    }
                    if (control == throttle) Assert.That(Vector3.Dot(pose.rotation * (hand == Hand.Right ? Vector3.right : Vector3.left), prefab.transform.up), Is.GreaterThan(0.9f), "the palm lies on top of the throttle");
                }
            }
        }

        /// <summary>Distance to a triangle soup of closed parts, negative inside (winding number).</summary>
        static float Distance(System.Collections.Generic.List<Vector3> t, Vector3 p)
        {
            float best = float.MaxValue; double solid = 0;
            float Edge(Vector3 a, Vector3 b) { var d = b - a; return (p - a - d * Mathf.Clamp01(Vector3.Dot(p - a, d) / Mathf.Max(d.sqrMagnitude, 1e-12f))).sqrMagnitude; }
            for (int i = 0; i < t.Count; i += 3)
            {
                Vector3 a = t[i], b = t[i + 1], c = t[i + 2], n = Vector3.Cross(b - a, c - a);
                best = Mathf.Min(best, Edge(a, b), Mathf.Min(Edge(b, c), Edge(c, a)));
                if (n.sqrMagnitude > 1e-16f && Vector3.Dot(Vector3.Cross(b - a, p - a), n) >= 0 && Vector3.Dot(Vector3.Cross(c - b, p - b), n) >= 0 && Vector3.Dot(Vector3.Cross(a - c, p - c), n) >= 0)
                { float h = Vector3.Dot(p - a, n); best = Mathf.Min(best, h * h / n.sqrMagnitude); }
                a -= p; b -= p; c -= p; float la = a.magnitude, lb = b.magnitude, lc = c.magnitude;
                solid += 2.0 * System.Math.Atan2(Vector3.Dot(a, Vector3.Cross(b, c)), la * lb * lc + Vector3.Dot(a, b) * lc + Vector3.Dot(b, c) * la + Vector3.Dot(c, a) * lb);
            }
            return Mathf.Sqrt(best) * (System.Math.Abs(solid) > 2.0 * System.Math.PI ? -1f : 1f);
        }

        /// <summary>A scene without fog once turned displays and plumes grey and switched the lamps off (2026-12-27).</summary>
        [TestCase(false), TestCase(true)]
        public void DisplayColoursDoNotNeedFogInTheScene(bool fog)
        {
            bool had = RenderSettings.fog, async = ShaderUtil.allowAsyncCompilation; RenderSettings.fog = fog; ShaderUtil.allowAsyncCompilation = false;
            var mesh = new Mesh { vertices = new[] { new Vector3(-1, -1), new Vector3(-1, 1), new Vector3(1, 1), new Vector3(1, -1) }, triangles = new[] { 0, 1, 2, 0, 2, 3 }, colors = Enumerable.Repeat(Color.green, 4).ToArray(), uv = new Vector2[4] };
            var at = new Vector3(0, -5000, 0); var o = new GameObject("quad", typeof(MeshFilter), typeof(MeshRenderer)); o.transform.position = at; o.GetComponent<MeshFilter>().sharedMesh = mesh;
            o.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/AeroSimVR/Art/Effects/MFD_Tactical.mat");
            var cam = new GameObject("cam").AddComponent<Camera>(); cam.transform.position = at + Vector3.back; cam.nearClipPlane = 0.05f; cam.fieldOfView = 40; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.magenta; var rt = new RenderTexture(16, 16, 24); cam.targetTexture = rt; var t = new Texture2D(1, 1);
            try
            {
                cam.Render(); cam.Render(); RenderTexture.active = rt; t.ReadPixels(new Rect(8, 8, 1, 1), 0, 0); var c = t.GetPixel(0, 0);
                Assert.That(c.g, Is.GreaterThan(0.8f), c.ToString()); Assert.That(c.r, Is.LessThan(0.2f), c.ToString());
            }
            finally { RenderSettings.fog = had; ShaderUtil.allowAsyncCompilation = async; RenderTexture.active = null; cam.targetTexture = null; foreach (var x in new Object[] { o, cam.gameObject, mesh, rt, t }) Object.DestroyImmediate(x); }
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
            Assert.That(ok, Is.True, report); StringAssert.Contains("FA18Inspired", report); StringAssert.Contains("F22Inspired", report);
        }

        [TestCase("FA18Inspired"), TestCase("F22Inspired")]
        public void PackageHoldsTheJetAndRuntimeButNoProjectTools(string jet)
        {
            var type = System.Type.GetType("AeroSimVR.EditorTools.AssetPackageExport, AeroSimVR.Editor");
            Assume.That(type, Is.Not.Null, "project tools compiled (OpenXR present)");
            var paths = (string[])type.GetMethod("PackagePaths").Invoke(null, new object[] { jet });
            Assert.That(paths, Does.Contain($"Assets/AeroSimVR/Prefabs/Aircraft/{jet}.prefab"));
            Assert.That(paths, Does.Contain("Assets/AeroSimVR/Runtime/AeroSimVR.Runtime.asmdef"));
            Assert.That(paths, Does.Contain("Assets/AeroSimVR/Editor/Portable/AeroSimJetTools.cs"));
            Assert.That(paths, Does.Contain("Assets/AeroSimVR/Shaders/HudOverlay.shader").And.Contain("Assets/AeroSimVR/Shaders/HudText.shader"));
            Assert.That(paths.Any(p => p.EndsWith("LiberationSans SDF.asset")), "TMP font it uses");
            Assert.That(paths.Where(p => p.EndsWith(".cs")).All(p => p.Contains("/Runtime/") || p.Contains("/Editor/Portable/")), "only runtime and portable scripts");
            Assert.That(paths.Any(p => p.Contains("/Scenes/") || p.Contains("/Tests/") || p.Contains("FA18_VisualReview")), Is.False);
            foreach (var p in paths) Assert.That(AssetDatabase.AssetPathToGUID(p), Is.Not.Empty, p);
        }
    }
}
