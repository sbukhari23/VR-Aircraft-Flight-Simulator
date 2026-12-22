using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FlightSim.EnvironmentTests
{
    /// <summary>The baked light saved with the Airport scene. If these fail after rebuilding the airport, run Bake Airport Lighting.</summary>
    public class BakedLightingTests
    {
        Scene scene;
        Component lighting;

        [SetUp]
        public void SetUp()
        {
            scene = EditorSceneManager.OpenPreviewScene("Assets/_Project/Scenes/Airport.unity");
            lighting = Root("Lighting").GetComponent("EnvironmentLighting");
        }

        [TearDown] public void TearDown() => EditorSceneManager.ClosePreviewScene(scene);

        GameObject Root(string name) => scene.GetRootGameObjects().Single(g => g.name == name);
        static object Get(object o, string field) => o.GetType().GetField(field).GetValue(o);
        static int ProbeCount(object baked) => (int)baked.GetType().GetProperty("ProbeCount").GetValue(baked);

        [Test]
        public void DayAndDuskBakesMatch()
        {
            object day = Get(lighting, "dayBaked"), dusk = Get(lighting, "duskBaked");
            var dayMaps = (Texture2D[])Get(day, "lightmaps");
            var duskMaps = (Texture2D[])Get(dusk, "lightmaps");
            Assert.That(dayMaps, Is.Not.Empty.And.All.Not.Null);
            Assert.That(duskMaps, Has.Length.EqualTo(dayMaps.Length).And.All.Not.Null);
            Assert.That(dayMaps.Intersect(duskMaps), Is.Empty, "dusk has its own maps");
            Assert.That(ProbeCount(day), Is.GreaterThan(200).And.EqualTo(ProbeCount(dusk)));
            Assert.That((Texture)Get(day, "canopyReflection"), Is.InstanceOf<Cubemap>());
            Assert.That((Texture)Get(dusk, "canopyReflection"), Is.InstanceOf<Cubemap>());
        }

        [Test]
        public void LightmapsStaySmallForQuest()
        {
            var maps = ((Texture2D[])Get(Get(lighting, "dayBaked"), "lightmaps")).Concat((Texture2D[])Get(Get(lighting, "duskBaked"), "lightmaps")).ToArray();
            Assert.That(maps.Length, Is.LessThanOrEqualTo(4));
            Assert.That(maps, Has.All.Matches<Texture2D>(m => m.width <= 1024 && m.height <= 1024));
        }

        [Test]
        public void LampsForBakingAreSwitchedOff()
        {
            Light[] baked = Root("Lighting").GetComponentsInChildren<Light>(true).Where(l => l.lightmapBakeType == LightmapBakeType.Baked).ToArray();
            Assert.That(baked, Is.Not.Empty);
            Assert.That(baked, Has.All.Matches<Light>(l => !l.isActiveAndEnabled));
        }

        [Test]
        public void NothingThatMovesIsStatic()
        {
            foreach (Transform t in Root("Walkthrough").GetComponentsInChildren<Transform>(true))
                Assert.That((int)GameObjectUtility.GetStaticEditorFlags(t.gameObject), Is.Zero, t.name);
        }

        [Test]
        public void LightmappedMeshesHaveLightmapUVs()
        {
            MeshRenderer[] mapped = Root("Environment_Airport").GetComponentsInChildren<MeshRenderer>()
                .Where(r => r.receiveGI == ReceiveGI.Lightmaps && (GameObjectUtility.GetStaticEditorFlags(r.gameObject) & StaticEditorFlags.ContributeGI) != 0).ToArray();
            Assert.That(mapped.Length, Is.GreaterThanOrEqualTo(10), "apron and buildings");
            foreach (MeshRenderer r in mapped)
            {
                Mesh mesh = r.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(mesh.uv2, Has.Length.EqualTo(mesh.vertexCount), r.name);
            }
        }
    }
}
