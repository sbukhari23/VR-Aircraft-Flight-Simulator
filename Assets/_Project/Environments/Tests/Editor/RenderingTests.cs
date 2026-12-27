using System.Linq;
using AeroSimVR.Flight;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace FlightSim.EnvironmentTests
{
    /// <summary>Settings that keep the frame inside the Quest budget. Measure Rendering gives the draw calls themselves.</summary>
    public class RenderingTests
    {
        Scene scene;

        [TearDown] public void TearDown() { if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene); }

        GameObject[] Open(string name) =>
            (scene = EditorSceneManager.OpenPreviewScene("Assets/_Project/Scenes/" + name + ".unity")).GetRootGameObjects();

        [Test]
        public void SmallAirportPropsAreDrawnTogether()
        {
            Transform dressing = Open("Airport").Single(g => g.name == "Environment_Airport").transform.Find("Dressing");
            foreach (string name in new[] { "Combined/SmallProps", "Combined/SignText" })
            {
                var r = dressing.Find(name).GetComponent<MeshRenderer>();
                Assert.That(r.enabled && r.GetComponent<MeshFilter>().sharedMesh.vertexCount > 0, name);
            }
            foreach (MeshRenderer r in dressing.Find("Signs").GetComponentsInChildren<MeshRenderer>())
                Assert.That(r.enabled, Is.False, r.name + " is already in the combined mesh");
            int draws = dressing.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled).Sum(r => r.sharedMaterials.Length);
            Assert.That(draws, Is.LessThan(50), "run Combine Small Airport Props after changing the dressing");
        }

        [Test]
        public void AirportHasOcclusionData()
        {
            string guid = AssetDatabase.AssetPathToGUID("Assets/_Project/Scenes/Airport/OcclusionCullingData.asset");
            Assert.That(guid, Is.Not.Empty);
            StringAssert.Contains("m_OcclusionCullingData: {fileID: 36300000, guid: " + guid, System.IO.File.ReadAllText("Assets/_Project/Scenes/Airport.unity"));
        }

        /// <summary>The F/A-18 has its detail levels saved in the Cockpit scene; the F-22 gets them when AircraftSelector spawns it.</summary>
        [TestCase("FA18Inspired"), TestCase("F22Inspired")]
        public void CockpitPartsHideAtADistance(string name)
        {
            GameObject jet = Open("Cockpit").SelectMany(g => g.GetComponentsInChildren<FlightModel>()).Single().gameObject;
            if (jet.name != name)
            {
                jet = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AeroSimVR/Prefabs/Aircraft/" + name + ".prefab"), scene);
                var apply = System.Type.GetType("FlightSim.Environments.CockpitDetail, Assembly-CSharp").GetMethod("Apply");
                apply.Invoke(null, new object[] { jet });
                apply.Invoke(null, new object[] { jet });   // a second call must change nothing
            }
            Renderer[] managed = jet.GetComponentsInChildren<LODGroup>().SelectMany(g => g.GetLODs()).SelectMany(l => l.renderers).ToArray();
            Assert.That(managed.Length, Is.GreaterThan(80).And.EqualTo(managed.Distinct().Count()));
            Assert.That(managed.Where(r => r.bounds.size.magnitude < 0.6f), Has.All.Matches<Renderer>(r => r.shadowCastingMode == ShadowCastingMode.Off));
            string[] names = managed.Select(r => r.name).ToArray();
            CollectionAssert.IsSubsetOf(new[] { "Cockpit_ConsoleL", "Cockpit_ConsoleR", "Stick_Base", "Throttle_Rail" }, names, "below the cockpit's edge");
            CollectionAssert.DoesNotContain(names, "Cockpit_Tub", "visible from the ground");
            CollectionAssert.DoesNotContain(names, "Cockpit_Seat", "visible from the ground");
            Assert.That(names.Any(n => n.StartsWith("Jet_") || n.StartsWith("Gear_")), Is.False, "the airframe is always drawn");
        }

        [TestCase("FA18Inspired"), TestCase("F22Inspired")]
        public void JetIsDrawnAsOneSkin(string aircraft)
        {
            var jet = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AeroSimVR/Prefabs/Aircraft/" + aircraft + ".prefab"));
            MeshRenderer[] visible = jet.GetComponentsInChildren<MeshRenderer>();
            System.Type type = System.Type.GetType("FlightSim.Environments.JetSkinRenderer, Assembly-CSharp");
            object skin = type.GetMethod("Apply").Invoke(null, new object[] { jet });
            Assert.That(skin, Is.Not.Null, "the jet's model changed: run Flight Sim > Environment > Build Jet Skins");
            var renderer = ((Component)skin).GetComponent<SkinnedMeshRenderer>();
            MeshRenderer[] joined = visible.Where(r => r.forceRenderingOff).ToArray();
            Assert.That(joined.Length, Is.GreaterThan(35).And.EqualTo(renderer.bones.Length));
            Assert.That(joined, Has.None.Matches<MeshRenderer>(r => r.name.StartsWith("Gear_") || r.name.StartsWith("Lamp_") || r.name == "Jet_Canopy"));
            Assert.That(renderer.sharedMesh.vertexCount, Is.EqualTo(joined.Sum(r => r.GetComponent<MeshFilter>().sharedMesh.vertexCount)));

            // Same size and place as the parts it replaces, also after a flap moved.
            joined.Single(r => r.name == "Flap_L").transform.Rotate(30f, 0f, 0f);
            var baked = new Mesh();
            renderer.BakeMesh(baked);
            Bounds parts = joined[0].bounds;
            foreach (MeshRenderer r in joined) parts.Encapsulate(r.bounds);
            Assert.That(Vector3.Distance(baked.bounds.min, parts.min), Is.LessThan(0.15f));
            Assert.That(Vector3.Distance(baked.bounds.max, parts.max), Is.LessThan(0.15f));
            Object.DestroyImmediate(baked);
            Assert.That(renderer.bounds.Contains(parts.min) && renderer.bounds.Contains(parts.max), "culled too early");
        }

        [Test]
        public void CloudsStayInPlaceWhenTheWorldSwitches()
        {
            Mesh[] meshes = new[] { "Airport", "Terrain" }.Select(scene =>
                Open(scene).SelectMany(g => g.GetComponentsInChildren<MeshFilter>()).Single(f => f.name == "Clouds").sharedMesh).ToArray();
            Assert.That(meshes[0], Is.Not.Null.And.SameAs(meshes[1]));
            foreach (Vector3 cloud in meshes[0].vertices)
            {
                Assert.That(cloud.y, Is.GreaterThan(600f), "clouds lie above the height where the worlds switch");
                Assert.That(new Vector2(cloud.x, cloud.z).magnitude, Is.GreaterThan(1500f), "not above the parked jet");
            }
        }

        [TestCase("Airport_Concrete"), TestCase("Airport_Asphalt"), TestCase("Airport_Metal")]
        public void SurfaceHasRelief(string material)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Environments/Airport/Materials/" + material + ".mat");
            Assert.That(m.IsKeywordEnabled("_NORMALMAP"));
            var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(m.GetTexture("_BumpMap")));
            Assert.That(importer.textureType, Is.EqualTo(TextureImporterType.NormalMap));
        }

        [TestCase("FoveatedRenderingFeature Android")]
        [TestCase("AutomaticDynamicResolutionFeature Android")]
        public void HeadsetFeatureIsOn(string feature)
        {
            string file = System.IO.File.ReadAllText("Assets/XR/Settings/OpenXR Package Settings.asset").Replace("\r\n", "\n");
            string block = file.Split(new[] { "--- !u!114" }, System.StringSplitOptions.None).Single(b => b.Contains("m_Name: " + feature + "\n"));
            StringAssert.Contains("m_enabled: 1", block);
            Camera player = Open("Cockpit").SelectMany(g => g.GetComponentsInChildren<Camera>()).Single(c => c.CompareTag("MainCamera"));
            Assert.That(player.allowDynamicResolution, "needed for dynamic resolution");
        }

        [Test]
        public void TexturesUseAstcOnQuest()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/_Project/Environments" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(path) is TextureImporter importer)) continue;
                TextureImporterPlatformSettings android = importer.GetPlatformTextureSettings("Android");
                TextureImporterFormat format = android.overridden && android.format != TextureImporterFormat.Automatic
                    ? android.format : importer.GetAutomaticFormat("Android");
                Assert.That(importer.maxTextureSize, Is.LessThanOrEqualTo(2048), path);
                var texture = AssetDatabase.LoadAssetAtPath<Texture>(path);
                if (texture.width > 32) StringAssert.StartsWith("ASTC", format.ToString(), path);   // tiny colour palettes stay exact
            }
        }
    }
}
