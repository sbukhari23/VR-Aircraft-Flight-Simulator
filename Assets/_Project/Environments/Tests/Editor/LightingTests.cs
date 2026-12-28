using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FlightSim.EnvironmentTests
{
    /// <summary>Day and dusk in the saved Airport and Terrain scenes.</summary>
    [TestFixture("Airport")]
    [TestFixture("Terrain")]
    public class LightingTests
    {
        readonly string sceneName;
        Scene scene;

        public LightingTests(string sceneName) { this.sceneName = sceneName; }

        [SetUp] public void SetUp() => scene = EditorSceneManager.OpenPreviewScene("Assets/_Project/Scenes/" + sceneName + ".unity");
        [TearDown] public void TearDown() => EditorSceneManager.ClosePreviewScene(scene);

        T[] All<T>() where T : Component =>
            scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<T>(true)).ToArray();

        // The script lives in Assembly-CSharp, which test assemblies cannot reference.
        Component Lighting() => scene.GetRootGameObjects().Single(g => g.name == "Lighting").GetComponent("EnvironmentLighting");
        static object Get(object o, string field) => o.GetType().GetField(field).GetValue(o);
        static void Apply(Component lighting, object look) =>
            lighting.GetType().GetMethod("Apply", new[] { look.GetType() }).Invoke(lighting, new[] { look });

        [Test]
        public void HasOneRealtimeSun()
        {
            Light sun = All<Light>().Single(l => l.isActiveAndEnabled && l.lightmapBakeType != LightmapBakeType.Baked);
            Assert.That(sun.type, Is.EqualTo(LightType.Directional));
            Assert.That(Get(Lighting(), "sun"), Is.EqualTo(sun));
        }

        [Test]
        public void LooksAreComplete()
        {
            foreach (string name in new[] { "day", "dusk" })
            {
                var look = (ScriptableObject)Get(Lighting(), name);
                Assert.That(look, Is.Not.Null, name);
                Assert.That((Object)Get(look, "sky"), Is.Not.Null, name + " sky");
                Assert.That(((Material)Get(look, "sky")).shader.name, Is.EqualTo("Flight Sim/Gradient Sky"), "Unity's own sky covers land beyond 13 km");
                Assert.That((Object)Get(look, "reflection"), Is.InstanceOf<Cubemap>(), name + " reflection");
                Assert.That((float)Get(look, "fogEnd"), Is.EqualTo(100000f), name + " haze hides the edge of the world");
            }
        }

        /// <summary>URP silently removes the emission keyword from materials with the wrong flags.</summary>
        [Test]
        public void LampsAndWindowsGlow()
        {
            Assert.That(((Material)Get(Lighting(), "buildingsLit")).IsKeywordEnabled("_EMISSION"), "lit windows");
            Material lamps = All<MeshRenderer>().SelectMany(r => r.sharedMaterials).First(m => m != null && m.name == "Airport_Lamps");
            Assert.That(lamps.IsKeywordEnabled("_EMISSION"), "lamps");
        }

        [Test]
        public void DuskLowersSunAndLightsWindowsAndDayUndoesIt()
        {
            Component lighting = Lighting();
            var sun = (Light)Get(lighting, "sun");
            var lit = (Material)Get(lighting, "buildingsLit");
            int Lit() => All<MeshRenderer>().Count(r => r.sharedMaterials.Contains(lit));

            Assert.That(Lit(), Is.Zero, "the scene is saved in daylight");
            float dayHeight = -sun.transform.forward.y, dayIntensity = sun.intensity;

            Apply(lighting, Get(lighting, "dusk"));
            Assert.That(-sun.transform.forward.y, Is.InRange(0.01f, 0.25f), "sun just above the horizon");
            Assert.That(sun.color.r, Is.GreaterThan(sun.color.b * 1.5f), "warm light");
            Assert.That(sun.intensity, Is.LessThan(dayIntensity));
            Assert.That(Lit(), Is.GreaterThan(5), "buildings with lit windows");

            Apply(lighting, Get(lighting, "day"));
            Assert.That(-sun.transform.forward.y, Is.EqualTo(dayHeight).Within(0.001f));
            Assert.That(Lit(), Is.Zero);
        }
    }
}
