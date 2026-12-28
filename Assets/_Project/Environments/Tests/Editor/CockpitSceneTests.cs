using System.Linq;
using AeroSimVR.Flight;
using AeroSimVR.XR;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FlightSim.EnvironmentTests
{
    /// <summary>The jet and player live in the Cockpit scene, which stays loaded while the world around them is swapped.</summary>
    public class CockpitSceneTests
    {
        Scene scene;

        [TearDown] public void TearDown() { if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene); }

        void Open(string name) => scene = EditorSceneManager.OpenPreviewScene("Assets/_Project/Scenes/" + name + ".unity");
        T[] All<T>() where T : Component => scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<T>(true)).ToArray();
        int Count(string type) => All<Component>().Count(c => c != null && c.GetType().Name == type);

        [Test]
        public void CockpitHoldsOneJetAndOnePlayer()
        {
            Open("Cockpit");
            FlightModel jet = All<FlightModel>().Single();
            Assert.That(jet.transform.position, Is.EqualTo(new Vector3(0f, 2.11f, 0f)), "parked on the apron");
            Assert.That(Count("XROrigin"), Is.EqualTo(1));
            Assert.That(Count("XRInteractionManager"), Is.EqualTo(1));
            // Must be saved here: one created while boarding would belong to the Airport scene and vanish with it.
            Assert.That(Count("SeatCalibration"), Is.EqualTo(1), "recentering survives the switch");
            foreach (Transform t in All<Transform>())
                Assert.That((int)GameObjectUtility.GetStaticEditorFlags(t.gameObject), Is.Zero, t.name + " can move");
        }

        [TestCase("Airport")]
        [TestCase("Terrain")]
        public void WorldsHaveNoJetOrPlayerOfTheirOwn(string world)
        {
            Open(world);
            Assert.That(All<FlightModel>(), Is.Empty);
            Assert.That(Count("XROrigin"), Is.Zero);
            Assert.That(All<Camera>().Where(c => c.isActiveAndEnabled), Is.Empty);
        }

        [Test]
        public void PlayerSeesAsFarAsTheFog()
        {
            Open("Cockpit");
            Assert.That(All<Camera>().Single(c => c.CompareTag("MainCamera")).farClipPlane, Is.GreaterThanOrEqualTo(100000f));
            Assert.That(All<CockpitPilotRig>().Single().farClip, Is.GreaterThanOrEqualTo(100000f));
        }

        [Test]
        public void EnvironmentSwitchIsConnectedToTheJet()
        {
            Open("Cockpit");
            Component change = All<Component>().Single(c => c != null && c.GetType().Name == "EnvironmentSwitch");
            object Get(string field) => change.GetType().GetField(field).GetValue(change);
            Assert.That(Get("flight"), Is.SameAs(All<FlightModel>().Single()));
            Assert.That(Get("damage"), Is.SameAs(All<AircraftDamage>().Single()));
            Assert.That((float)Get("detailDistance"), Is.InRange(2000f, 5000f), "the world can be shifted again before positions get coarse");
        }
    }
}
