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
    /// <summary>Checks the saved Terrain scene (cruise world): size, colliders, sea level, LOD, fog and no player objects.</summary>
    public class TerrainSceneTests
    {
        const string ScenePath = "Assets/_Project/Scenes/Terrain.unity";
        const float Dt = 0.02f;

        Scene scene;
        PhysicsScene physics;
        SimulationMode previousMode;

        [SetUp]
        public void SetUp()
        {
            previousMode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            scene = EditorSceneManager.OpenPreviewScene(ScenePath);
            physics = scene.GetPhysicsScene();
            Physics.SyncTransforms();
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.ClosePreviewScene(scene);
            Physics.simulationMode = previousMode;
        }

        T[] All<T>() where T : Component =>
            scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<T>(true)).ToArray();

        bool Surface(float x, float z, out RaycastHit hit) =>
            physics.Raycast(new Vector3(x, 6000f, z), Vector3.down, out hit, 7000f);

        [Test]
        public void HasNoCameraOrPlayer()
        {
            Assert.That(All<Camera>(), Is.Empty, "the player arrives with the Cockpit scene");
            Assert.That(All<AudioListener>(), Is.Empty);
            Assert.That(All<Component>().Any(c => c != null && c.GetType().Name == "XROrigin"), Is.False, "no XR Origin");
        }

        [Test]
        public void IsSolidEverywhereWithSeaAtZero()
        {
            float highest = 0f;
            int land = 0, sea = 0;
            for (float x = -100000f; x <= 100000f; x += 2500f)
                for (float z = -100000f; z <= 100000f; z += 2500f)
                {
                    Assert.That(Surface(x, z, out RaycastHit hit), $"ground or sea at ({x}, {z})");
                    Assert.That(hit.point.y, Is.GreaterThan(-0.4f), $"nothing below sea level is exposed at ({x}, {z})");
                    highest = Mathf.Max(highest, hit.point.y);
                    if (hit.collider.name.StartsWith("Sea_"))
                    {
                        sea++;
                        Assert.That(hit.point.y, Is.EqualTo(0f).Within(0.01f), "sea level");
                    }
                    else if (hit.collider is TerrainCollider) land++;
                }
            Assert.That(land, Is.GreaterThan(500), "land samples");
            Assert.That(sea, Is.GreaterThan(500), "sea samples");
            Assert.That(highest, Is.InRange(1000f, 3000f), "mountains suit a jet that cruises at a few km");
        }

        /// <summary>Water under dry land shines through it far away on the headset (24-bit depth).</summary>
        [Test]
        public void WaterIsDrawnOnlyWhereItCanBeSeen()
        {
            var mesh = All<MeshFilter>().Single(f => f.name == "SeaSurface").sharedMesh;
            var v = mesh.vertices; var t = mesh.triangles; var sheets = new System.Collections.Generic.List<Bounds>();
            for (int i = 0; i < t.Length; i += 3) { var b = new Bounds(v[t[i]], Vector3.zero); b.Encapsulate(v[t[i + 1]]); b.Encapsulate(v[t[i + 2]]); sheets.Add(b); }
            bool Water(float x, float z) => sheets.Any(b => x >= b.min.x && x <= b.max.x && z >= b.min.z && z <= b.max.z);
            foreach (var p in new[] { new Vector2(300f, 1600f), new Vector2(0f, 8000f), new Vector2(-3200f, 10500f), new Vector2(2000f, 14000f) }) Assert.That(Water(p.x, p.y), Is.False, $"dry land at {p}");
            int wet = 0;
            for (float x = -90000f; x <= 90000f; x += 1700f)
                for (float z = -90000f; z <= 90000f; z += 1700f)
                    if (Surface(x, z, out RaycastHit hit) && hit.collider.name.StartsWith("Sea_")) { wet++; Assert.That(Water(x, z), $"water is drawn at ({x}, {z})"); }
            Assert.That(wet, Is.GreaterThan(500));
            Assert.That(t.Length / 3, Is.LessThan(4000), "cheap enough for the headset");
        }

        [Test]
        public void MatchesAirportSceneAroundRunway()
        {
            for (float z = 10f; z < 3200f; z += 50f)
            {
                Assert.That(Surface(300f, z, out RaycastHit hit) && hit.collider.name == "Ground_Runway", $"runway at z={z}");
                Assert.That(hit.point.y, Is.EqualTo(0f).Within(0.001f));
            }
            Assert.That(Surface(-3000f, 1000f, out RaycastHit field) && field.point.y < 60f, "low ground beside the airport");
            // Take-off and approach paths stay below a 2 degree slope from the runway ends.
            for (float d = 1000f; d < 20000f; d += 250f)
                for (float x = -500f; x <= 500f; x += 250f)
                    foreach (float z in new[] { -d, 3200f + d })
                    {
                        Assert.That(Surface(300f + x, z, out RaycastHit hit));
                        Assert.That(hit.point.y, Is.LessThan(20f + d * Mathf.Tan(2f * Mathf.Deg2Rad)), $"clear path at ({300f + x}, {z})");
                    }
        }

        [Test]
        public void UsesTerrainLodAndFog()
        {
            Terrain terrain = All<Terrain>().Single();
            Assert.That(terrain.heightmapPixelError, Is.GreaterThanOrEqualTo(5f), "coarser terrain in the distance");
            Assert.That(terrain.drawInstanced, "instanced terrain patches");
            Assert.That(terrain.drawTreesAndFoliage, Is.False, "Unity's terrain trees cost one draw call each; WoodlandRenderer draws them");
            Assert.That(terrain.GetComponent("WoodlandRenderer"), Is.Not.Null, "woods are drawn instanced");
            Assert.That(terrain.terrainData.alphamapLayers, Is.LessThanOrEqualTo(4), "one draw pass on Quest");
            Assert.That(terrain.terrainData.size.x, Is.GreaterThanOrEqualTo(80000f), "40 km each way from the middle");

            // Scene settings can only be read from the file while another scene is active.
            string file = System.IO.File.ReadAllText(ScenePath);
            StringAssert.Contains("m_Fog: 1", file);
            StringAssert.Contains("m_LinearFogStart: 20000", file);
            StringAssert.Contains("m_LinearFogEnd: 100000", file);
        }

        /// <summary>The jet touches down on the terrain scene's own runway copy and stays on it.</summary>
        [Test]
        public void JetRestsOnRunwayCopy()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AeroSimVR/Prefabs/Aircraft/FA18Inspired.prefab");
            var jet = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            foreach (var input in jet.GetComponentsInChildren<ControllerFlightInput>()) input.enabled = false;
            jet.transform.position = new Vector3(300f, 2.11f, 500f);
            var flight = jet.GetComponent<FlightModel>();
            var systems = jet.GetComponent<AircraftSystems>();
            flight.Initialise();
            Physics.SyncTransforms();
            for (float t = 0f; t < 4f; t += Dt) { systems.Step(Dt); flight.Step(Dt); physics.Simulate(Dt); }
            Assert.That(flight.State.onGround, "wheels on the runway");
            Assert.That(jet.transform.position.y, Is.EqualTo(2.10f).Within(0.15f));
        }
    }
}
