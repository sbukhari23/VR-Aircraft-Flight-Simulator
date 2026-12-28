using System.IO;
using FlightSim.Environments;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace FlightSim.EnvironmentTools
{
    /// <summary>
    /// Day and dusk (Task 3.2). Writes the two looks to Environments/Lighting and adds the Lighting root to the open
    /// Airport or Terrain scene. Tune the looks here, then run the menu item again in either scene.
    /// </summary>
    static class LightingBuilder
    {
        internal const string Folder = "Assets/_Project/Environments/Lighting";
        const string RootName = "Lighting";

        [MenuItem("Flight Sim/Environment/Set Up Lighting")]
        public static void SetUp()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.name != "Airport" && scene.name != "Terrain")
            {
                Debug.LogError("[Lighting] Open the Airport or Terrain scene first.");
                return;
            }
            AirportLayoutBuilder.EnsureFolder(Folder);

            GameObject root = null;
            Light sun = null;
            foreach (GameObject go in scene.GetRootGameObjects())
            {
                if (go.name == RootName) root = go;
                foreach (Light l in go.GetComponentsInChildren<Light>(true))
                    if (l.type == LightType.Directional && sun == null) sun = l;
            }
            if (root == null) root = new GameObject(RootName);
            if (sun == null) sun = new GameObject("Sun").AddComponent<Light>();
            sun.name = "Sun";
            sun.type = LightType.Directional;
            // Mixed (airport, after baking) is just as real-time; it only adds the sun's bounced light to the bake.
            if (sun.lightmapBakeType == LightmapBakeType.Baked) sun.lightmapBakeType = LightmapBakeType.Realtime;
            sun.shadows = LightShadows.Soft;
            sun.useColorTemperature = false;
            sun.transform.SetParent(root.transform, false);

            if (!root.TryGetComponent(out EnvironmentLighting lighting)) lighting = root.AddComponent<EnvironmentLighting>();
            lighting.sun = sun;
            lighting.buildings = AssetDatabase.LoadAssetAtPath<Material>(AirportLayoutBuilder.Folder + "/Materials/Airport_Props.mat");
            lighting.buildingsLit = LitWindows(lighting.buildings);
            lighting.day = Day();
            lighting.dusk = Dusk();
            foreach (LightingLook look in new[] { lighting.dusk, lighting.day })   // day last: it stays in the saved scene
            {
                lighting.Apply(look);
                look.reflection = Reflection(look);
                EditorUtility.SetDirty(look);
                lighting.Apply(look);
            }
            EditorUtility.SetDirty(lighting);

            DropOverrides(lighting);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[Lighting] Day and dusk set up in " + scene.name + ".");
        }

        /// <summary>Back in daylight the buildings match their prefabs again, so drop the overrides left by the material swap.</summary>
        internal static void DropOverrides(EnvironmentLighting lighting)
        {
            foreach (GameObject go in lighting.gameObject.scene.GetRootGameObjects())
                foreach (MeshRenderer r in go.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (!PrefabUtility.IsPartOfPrefabInstance(r) || System.Array.IndexOf(r.sharedMaterials, lighting.buildings) < 0) continue;
                    SerializedProperty materials = new SerializedObject(r).FindProperty("m_Materials");
                    if (materials.prefabOverride) PrefabUtility.RevertPropertyOverride(materials, InteractionMode.AutomatedAction);
                }
        }

        [MenuItem("Flight Sim/Environment/Preview Day")]
        static void PreviewDay() => Preview(false);

        [MenuItem("Flight Sim/Environment/Preview Dusk")]
        static void PreviewDusk() => Preview(true);

        /// <summary>Only for looking at it in the editor: in Play mode the session's time of day decides.</summary>
        static void Preview(bool dusk)
        {
            var lighting = Object.FindAnyObjectByType<EnvironmentLighting>();
            if (lighting != null) lighting.Apply(dusk ? lighting.dusk : lighting.day);
        }

        // ---------- Looks ----------

        static LightingLook Day()
        {
            LightingLook l = Look("Day");
            l.sunAngles = new Vector3(50f, 330f, 0f);
            l.sunColor = new Color(1f, 0.957f, 0.839f);
            l.sunIntensity = 1f;
            l.ambientSky = new Color(0.50f, 0.58f, 0.68f);
            l.ambientEquator = new Color(0.42f, 0.46f, 0.50f);
            l.ambientGround = new Color(0.20f, 0.21f, 0.19f);
            l.fogColor = new Color(0.72f, 0.82f, 0.89f);
            l.sky = Sky("Sky_Day", "Flight Sim/Gradient Sky", l.fogColor);      // not Unity's own: it covers far land (see the shader)
            l.sky.SetColor("_Zenith", new Color(0.20f, 0.36f, 0.62f));
            l.sky.SetColor("_Middle", new Color(0.46f, 0.64f, 0.86f));
            l.sky.SetColor("_Glow", new Color(0.86f, 0.92f, 0.96f));
            l.sky.SetColor("_SunColor", new Color(1f, 0.98f, 0.92f));
            l.sky.SetFloat("_SunSize", 0.9f);
            l.litWindows = false;
            return l;
        }

        /// <summary>Low sun over the western mountains, ahead and to the left for a jet lined up on the runway.</summary>
        static LightingLook Dusk()
        {
            LightingLook l = Look("Dusk");
            l.sunAngles = new Vector3(8f, 125f, 0f);
            l.sunColor = new Color(1f, 0.6f, 0.34f);
            l.sunIntensity = 0.9f;
            l.ambientSky = new Color(0.40f, 0.42f, 0.56f);
            l.ambientEquator = new Color(0.46f, 0.37f, 0.39f);
            l.ambientGround = new Color(0.21f, 0.18f, 0.19f);
            l.fogColor = new Color(0.66f, 0.49f, 0.47f);
            l.sky = Sky("Sky_Dusk", "Flight Sim/Gradient Sky", l.fogColor);
            l.sky.SetColor("_Zenith", new Color(0.16f, 0.22f, 0.42f));
            l.sky.SetColor("_Middle", new Color(0.50f, 0.45f, 0.58f));
            l.sky.SetColor("_Glow", new Color(1f, 0.56f, 0.26f));
            l.sky.SetColor("_SunColor", new Color(1f, 0.96f, 0.82f));
            l.sky.SetFloat("_SunSize", 1.8f);
            l.litWindows = true;
            return l;
        }

        // ---------- Assets ----------

        static LightingLook Look(string name)
        {
            string path = Folder + "/" + name + ".asset";
            var look = AssetDatabase.LoadAssetAtPath<LightingLook>(path);
            if (look != null) return look;
            look = ScriptableObject.CreateInstance<LightingLook>();
            AssetDatabase.CreateAsset(look, path);
            return look;
        }

        /// <summary>The sky fades to the haze colour below the horizon, which shows from high up where the world ends.</summary>
        static Material Sky(string name, string shader, Color haze)
        {
            string path = Folder + "/" + name + ".mat";
            var sky = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (sky == null)
            {
                sky = new Material(Shader.Find(shader));
                AssetDatabase.CreateAsset(sky, path);
            }
            sky.shader = Shader.Find(shader);
            sky.SetColor("_GroundColor", haze);   // same name in both sky shaders
            EditorUtility.SetDirty(sky);
            return sky;
        }

        /// <summary>Copy of the building material whose window cells glow.</summary>
        static Material LitWindows(Material source)
        {
            string path = AirportLayoutBuilder.Folder + "/Materials/Airport_Props_Lit.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(source);
                AssetDatabase.CreateAsset(m, path);
            }
            m.CopyPropertiesFromMaterial(source);
            m.SetTexture("_EmissionMap", AirportTextures.Get("Palette_PropsGlow"));
            m.SetColor("_EmissionColor", Color.white);
            AirportLayoutBuilder.Glow(m);
            return m;
        }

        /// <summary>Renders the current sky to a panorama that Unity imports as a blurred reflection cubemap.</summary>
        static Texture Reflection(LightingLook look)
        {
            string path = Folder + "/Reflection_" + look.name + ".png";
            var go = new GameObject("SkyCapture") { hideFlags = HideFlags.HideAndDontSave };
            var cube = new RenderTexture(256, 256, 16) { dimension = TextureDimension.Cube };
            var flat = new RenderTexture(512, 256, 0);
            var tex = new Texture2D(512, 256, TextureFormat.RGB24, false);
            var cam = go.AddComponent<Camera>();
            cam.enabled = false;
            cam.cullingMask = 0;
            cam.clearFlags = CameraClearFlags.Skybox;
            // Reflections see the ground below the horizon, not bright haze.
            look.sky.SetColor("_GroundColor", look.ambientGround * 1.5f);
            cam.RenderToCubemap(cube);
            look.sky.SetColor("_GroundColor", look.fogColor);
            cube.ConvertToEquirect(flat);
            RenderTexture.active = flat;
            tex.ReadPixels(new Rect(0, 0, 512, 256), 0, 0);
            RenderTexture.active = null;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(go);
            cube.Release();
            flat.Release();
            AssetDatabase.ImportAsset(path);

            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureShape = TextureImporterShape.TextureCube;
            importer.generateCubemap = TextureImporterGenerateCubemap.Cylindrical;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.cubemapConvolution = TextureImporterCubemapConvolution.Specular;
            settings.seamlessCubemap = true;
            importer.SetTextureSettings(settings);
            importer.maxTextureSize = 128;
            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Trilinear;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture>(path);
        }
    }
}
