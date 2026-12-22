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

        [Test]
        public void SmallCockpitPartsHideAtADistanceAndCastNoShadow()
        {
            GameObject jet = Open("Cockpit").SelectMany(g => g.GetComponentsInChildren<FlightModel>()).Single().gameObject;
            Renderer[] managed = jet.GetComponentsInChildren<LODGroup>().SelectMany(g => g.GetLODs()).SelectMany(l => l.renderers).ToArray();
            Assert.That(managed.Length, Is.GreaterThan(80).And.EqualTo(managed.Distinct().Count()));
            Assert.That(managed, Has.All.Matches<Renderer>(r => r.shadowCastingMode == ShadowCastingMode.Off));
            Assert.That(managed.Any(r => r.name.StartsWith("Jet_") || r.name.StartsWith("Gear_")), Is.False, "the airframe is always drawn");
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
