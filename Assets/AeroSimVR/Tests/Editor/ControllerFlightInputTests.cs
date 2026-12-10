using System.Linq;
using AeroSimVR.Flight;
using AeroSimVR.XR;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.XR.CoreUtils;

namespace AeroSimVR.Tests
{
    public sealed class ControllerFlightInputTests
    {
        const string PrefabPath = "Assets/AeroSimVR/Prefabs/Aircraft/FA18Inspired.prefab";
        const string ReviewScene = "Assets/AeroSimVR/Scenes/AircraftReview_FA18Inspired.unity";

        [Test]
        public void AxisShapingHasDeadZoneFullTravelAndExpo()
        {
            Assert.That(FlightInputShaping.Axis(0.1f, 0.12f, 0.35f), Is.Zero);
            Assert.That(FlightInputShaping.Axis(-0.1f, 0.12f, 0.35f), Is.Zero);
            Assert.That(FlightInputShaping.Axis(1f, 0.12f, 0.35f), Is.EqualTo(1f).Within(1e-5f));
            Assert.That(FlightInputShaping.Axis(-1f, 0.12f, 0.35f), Is.EqualTo(-1f).Within(1e-5f));
            Assert.That(FlightInputShaping.Axis(2f, 0.12f, 0.35f), Is.EqualTo(1f).Within(1e-5f));
            float linear = FlightInputShaping.Axis(0.56f, 0.12f, 0f);
            float shaped = FlightInputShaping.Axis(0.56f, 0.12f, 0.35f);
            Assert.That(linear, Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(shaped, Is.LessThan(linear).And.GreaterThan(0f), "expo softens the centre");
            float last = -2f;
            for (float x = -1f; x <= 1f; x += 0.05f)
            {
                float y = FlightInputShaping.Axis(x, 0.12f, 0.35f);
                Assert.That(y, Is.GreaterThanOrEqualTo(last), "monotonic");
                last = y;
            }
        }

        [Test]
        public void FlapDetentsCycleUpHalfFullUp()
        {
            Assert.That(FlightInputShaping.NextFlapDetent(0f), Is.EqualTo(0.5f));
            Assert.That(FlightInputShaping.NextFlapDetent(0.5f), Is.EqualTo(1f));
            Assert.That(FlightInputShaping.NextFlapDetent(1f), Is.EqualTo(0f));
        }

        [Test]
        public void StickMappingDrivesRigWithAircraftConventions()
        {
            var go = new GameObject("Input Test");
            try
            {
                var rig = go.AddComponent<ControlSurfaceRig>();
                var input = go.AddComponent<ControllerFlightInput>();
                input.rig = rig;
                input.SetStick(new Vector2(1f, -1f), -1f);   // stick right and pulled back, left pedal
                input.SetFlaps(0.5f);
                input.SetCanopy(true);
                input.ApplyToRig();
                Assert.That(rig.pitch, Is.EqualTo(1f).Within(1e-5f), "pull back = nose up");
                Assert.That(rig.roll, Is.EqualTo(1f).Within(1e-5f));
                Assert.That(rig.yaw, Is.EqualTo(-1f).Within(1e-5f));
                Assert.That(rig.flaps, Is.EqualTo(0.5f));
                Assert.That(rig.canopyOpen, Is.EqualTo(1f));
                input.invertPitch = true;
                input.SetStick(new Vector2(0f, -1f), 0f);
                Assert.That(input.Pitch, Is.EqualTo(-1f).Within(1e-5f));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void AircraftPrefabHasControllerInputWiredToItsRig()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var input = prefab.GetComponent<ControllerFlightInput>();
            Assert.That(input, Is.Not.Null);
            Assert.That(input.rig, Is.SameAs(prefab.GetComponent<ControlSurfaceRig>()));
        }

        [Test]
        public void ReviewSceneSeatsOnePilotInTheCockpit()
        {
            var existing = SceneManager.GetSceneByPath(ReviewScene);
            bool openedHere = !existing.isLoaded;
            var scene = openedHere ? EditorSceneManager.OpenScene(ReviewScene, OpenSceneMode.Additive) : existing;
            try
            {
                var roots = scene.GetRootGameObjects();
                var origin = roots.SelectMany(r => r.GetComponentsInChildren<XROrigin>(true)).Single();
                var aircraft = roots.SelectMany(r => r.GetComponentsInChildren<ControlSurfaceRig>(true)).Single();
                Assert.That(origin.transform.IsChildOf(aircraft.transform), "rig travels with the aircraft");
                Assert.That(origin.RequestedTrackingOriginMode, Is.EqualTo(XROrigin.TrackingOriginMode.Device));
                Assert.That(origin.transform.Find("Locomotion").gameObject.activeSelf, Is.False);
                var seatedEye = origin.transform.position + origin.transform.up * origin.CameraYOffset;
                Assert.That(Vector3.Distance(seatedEye, aircraft.pilotEye.position), Is.LessThan(0.01f));
                var calibration = roots.SelectMany(r => r.GetComponentsInChildren<SeatCalibration>(true)).Single();
                Assert.That(calibration.origin, Is.EqualTo(origin));
                Assert.That(calibration.eyeAnchor, Is.EqualTo(aircraft.pilotEye));
                Assert.That(roots.Single(r => r.name.StartsWith("Desktop XR Simulator")).CompareTag("EditorOnly"));
                Assert.That(roots.SelectMany(r => r.GetComponentsInChildren<Camera>(true)).Count(c => c.enabled), Is.EqualTo(1),
                    "only the pilot camera renders in Play mode");
                foreach (var t in roots.SelectMany(r => r.GetComponentsInChildren<Transform>(true)))
                    Assert.That(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject), Is.Zero, t.name);
            }
            finally { if (openedHere) EditorSceneManager.CloseScene(scene, true); }
        }
    
        [Test]
        public void FlightTestSceneHasSpeedReferenceScenery()
        {
            const string path = "Assets/AeroSimVR/Scenes/FlightTest_FA18Inspired.unity";
            var existing = SceneManager.GetSceneByPath(path);
            bool openedHere = !existing.isLoaded;
            var scene = openedHere ? EditorSceneManager.OpenScene(path, OpenSceneMode.Additive) : existing;
            try
            {
                var roots = scene.GetRootGameObjects();
                var scenery = roots.Single(r => r.name == "Speed Reference Scenery");
                var chunks = scenery.GetComponentsInChildren<MeshFilter>().Where(f => f.name.StartsWith("Props_")).ToArray();
                Assert.That(chunks.Length, Is.GreaterThan(100), "trees and buildings over the field, chunked for culling");
                Assert.That(chunks.All(c => c.sharedMesh != null && c.gameObject.isStatic));
                long tris = chunks.Sum(c => (long)c.sharedMesh.triangles.Length / 3);
                Assert.That(tris, Is.InRange(10000, 60000), "enough cues, still cheap for Quest");
                Assert.That(scenery.transform.Find("Runway Distance Boards").childCount, Is.GreaterThanOrEqualTo(16));
                var ground = roots.Single(r => r.name == "Ground").GetComponent<Renderer>().sharedMaterial;
                Assert.That(ground.GetTexture("_BaseMap"), Is.Not.Null, "textured ground gives motion cues");
            }
            finally { if (openedHere) EditorSceneManager.CloseScene(scene, true); }
        }
    }
}
