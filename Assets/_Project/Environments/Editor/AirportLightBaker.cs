using System.Collections.Generic;
using System.IO;
using System.Linq;
using FlightSim.Environments;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace FlightSim.EnvironmentTools
{
    /// <summary>
    /// Baked airport lighting (Task 3.1). Bakes dusk, then day, with one lightmap layout, so EnvironmentLighting can swap
    /// between them. The sun's direct light and shadows stay real-time; sky light, bounced light, lamps and floodlights
    /// are baked. Run it again after rebuilding the airport or changing a look (well under a minute; the draft version is quicker still).
    /// </summary>
    static class AirportLightBaker
    {
        const string Folder = LightingBuilder.Folder + "/Baked";

        // Surfaces large and close enough to deserve lightmap texels, with their relative resolution.
        static readonly Dictionary<string, float> Lightmapped = new Dictionary<string, float>
        {
            ["Ground_Apron"] = 0.8f, ["Ground_Taxiway_A"] = 0.5f, ["Hangar"] = 0.7f, ["ControlTower"] = 1f, ["OperationsBuilding"] = 1f,
            ["FireStation"] = 1f, ["Warehouse"] = 0.7f, ["FuelTank"] = 0.8f, ["RadarDome"] = 0.7f
        };
        // Small things: they shade the bake but are themselves lit by light probes.
        static readonly string[] Probed = { "FloodlightMast", "BoardingStand", "FireEngine", "FuelTruck", "GroundPowerUnit", "TowTractor", "TrafficCone", "Sign_", "Windsock" };

        static EnvironmentLighting lighting;
        static GameObject lamps, floodlights;   // all lamps; the floodlights among them burn only at dusk
        static bool dusk;
        static string layout;
        static System.Diagnostics.Stopwatch clock;

        [MenuItem("Flight Sim/Environment/Bake Airport Lighting")]
        static void BakeFinal() => Bake(false);

        /// <summary>Coarse and noisy, but quick: for checking the look before the real bake.</summary>
        [MenuItem("Flight Sim/Environment/Bake Airport Lighting (Draft)")]
        static void BakeDraft() => Bake(true);

        static void Bake(bool draft)
        {
            Scene scene = SceneManager.GetActiveScene();
            lighting = Object.FindAnyObjectByType<EnvironmentLighting>();
            GameObject airport = GameObject.Find("Environment_Airport");
            if (scene.name != "Airport" || lighting == null || airport == null)
            {
                Debug.LogError("[Bake] Open the Airport scene and run Set Up Lighting first.");
                return;
            }
            if (Lightmapping.isRunning) { Debug.LogError("[Bake] A bake is already running."); return; }
            AirportLayoutBuilder.EnsureFolder(Folder);
            clock = System.Diagnostics.Stopwatch.StartNew();

            Prepare(airport);
            lighting.sun.lightmapBakeType = LightmapBakeType.Mixed;
            Lamps(lighting.transform, airport.transform);
            Probes(lighting.transform);
            lighting.canopyProbe = CanopyProbe(lighting.transform);
            lighting.dayBaked = Result("Day");
            lighting.duskBaked = Result("Dusk");
            Lightmapping.lightingSettings = Settings(draft);

            dusk = true;
            lamps.SetActive(true);
            lighting.Apply(lighting.dusk);
            Lightmapping.bakeCompleted -= Finished;
            Lightmapping.bakeCompleted += Finished;
            if (!Lightmapping.BakeAsync()) { Lightmapping.bakeCompleted -= Finished; Debug.LogError("[Bake] Could not start."); }
        }

        static void Finished()
        {
            LightmapData[] maps = LightmapSettings.lightmaps;
            if (maps.Length == 0 || LightmapSettings.lightProbes == null)
            {
                Lightmapping.bakeCompleted -= Finished;
                lamps.SetActive(false);
                lighting.Apply(lighting.day);
                Debug.LogError("[Bake] Stopped: no lightmaps or light probes were produced.");
                return;
            }
            BakedLighting result = dusk ? lighting.duskBaked : lighting.dayBaked;
            result.lightmaps = maps.Select((m, i) => dusk ? Copy(m.lightmapColor, i) : m.lightmapColor).ToArray();
            result.StoreProbes(LightmapSettings.lightProbes.bakedProbes);

            string reflection = Folder + "/Canopy_" + (dusk ? "Dusk" : "Day") + ".exr";
            Lightmapping.BakeReflectionProbe(lighting.canopyProbe, reflection);
            result.canopyReflection = AssetDatabase.LoadAssetAtPath<Texture>(reflection);
            EditorUtility.SetDirty(result);

            if (dusk)
            {
                layout = Layout();
                dusk = false;
                floodlights.SetActive(false);
                lighting.Apply(lighting.day);
                EditorApplication.update += StartNext;
                return;
            }

            Lightmapping.bakeCompleted -= Finished;
            lamps.SetActive(false);
            floodlights.SetActive(true);   // ready for the next bake
            if (Layout() != layout) Debug.LogError("[Bake] Day and dusk got different lightmap layouts, so dusk would look wrong.");
            lighting.canopyProbe.customBakedTexture = result.canopyReflection;
            EditorUtility.SetDirty(lighting);
            LightingBuilder.DropOverrides(lighting);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(lighting.gameObject.scene);
            Debug.Log($"[Bake] Day and dusk baked in {clock.Elapsed.TotalSeconds:0} s: {maps.Length} lightmap(s) each, {result.ProbeCount} light probes.");
        }

        /// <summary>Unity refuses a new bake until it has fully finished the last one, so keep asking.</summary>
        static void StartNext()
        {
            if (Lightmapping.isRunning || !Lightmapping.BakeAsync()) return;
            EditorApplication.update -= StartNext;
        }

        /// <summary>The next bake overwrites its own files, so the dusk maps are kept as copies.</summary>
        static Texture2D Copy(Texture2D map, int index)
        {
            string to = Folder + "/Airport_Dusk_" + index + ".exr";
            string from = AssetDatabase.GetAssetPath(map);
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(to) == null) AssetDatabase.CopyAsset(from, to);
            else { File.Copy(from, to, true); AssetDatabase.ImportAsset(to); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(to);
        }

        static string Layout() => string.Join("|", Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .Where(r => r.lightmapIndex >= 0 && r.lightmapIndex < 0xFFFE)
            .Select(r => r.name + r.transform.position + r.lightmapIndex + r.lightmapScaleOffset.ToString("F4")).OrderBy(x => x));

        // ---------- Scene ----------

        static void Prepare(GameObject airport)
        {
            const StaticEditorFlags baked = StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic;
            foreach (MeshRenderer r in airport.GetComponentsInChildren<MeshRenderer>(true))
            {
                Mesh mesh = r.TryGetComponent(out MeshFilter f) ? f.sharedMesh : null;
                StaticEditorFlags flags = GameObjectUtility.GetStaticEditorFlags(r.gameObject);
                bool label = mesh == null || !AssetDatabase.Contains(mesh);   // TextMeshPro
                bool lightmapped = !label && Lightmapped.ContainsKey(mesh.name);
                bool probed = !label && Probed.Any(p => mesh.name.StartsWith(p));

                if (lightmapped || probed) flags |= baked;
                else flags = (flags & ~StaticEditorFlags.ContributeGI) | StaticEditorFlags.ReflectionProbeStatic;
                GameObjectUtility.SetStaticEditorFlags(r.gameObject, flags);
                r.receiveGI = lightmapped ? ReceiveGI.Lightmaps : ReceiveGI.LightProbes;
                // Runway, grass and trees span kilometres: one probe value would be wrong for all of it, so they keep plain ambient light.
                r.lightProbeUsage = lightmapped || probed ? LightProbeUsage.BlendProbes : LightProbeUsage.Off;
                if (!lightmapped) continue;

                r.scaleInLightmap = Lightmapped[mesh.name];
                if (mesh.uv2.Length == mesh.vertexCount) continue;
                UnwrapParam.SetDefaults(out UnwrapParam unwrap);
                unwrap.packMargin = 0.01f;
                Unwrapping.GenerateSecondaryUVSet(mesh, unwrap);
                EditorUtility.SetDirty(mesh);
            }
        }

        /// <summary>Floodlights and hangar lamps. They exist only for baking and stay switched off, so they cost nothing on the headset.</summary>
        static void Lamps(Transform root, Transform airport)
        {
            Transform old = root.Find("BakedLamps");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            Transform group = AirportLayoutBuilder.Child(root, "BakedLamps"), masts = AirportLayoutBuilder.Child(group, "Floodlights");
            foreach (Transform t in airport.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith("FloodlightMast_"))
                    Lamp(masts, t.name, LightType.Spot, t.TransformPoint(0f, 19.4f, 0.9f), t.rotation * Quaternion.Euler(27f, 0f, 0f), 1500f, 220f);
                else if (t.name.StartsWith("Hangar_"))
                    foreach (float z in new[] { -10f, -24f })
                        Lamp(group, t.name, LightType.Point, t.TransformPoint(0f, 9f, z), Quaternion.identity, 45f, 45f);
            }
            lamps = group.gameObject;
            floodlights = masts.gameObject;
            lamps.SetActive(false);
        }

        static void Lamp(Transform group, string name, LightType type, Vector3 position, Quaternion rotation, float intensity, float range)
        {
            var light = AirportLayoutBuilder.Child(group, name).gameObject.AddComponent<Light>();
            light.transform.SetPositionAndRotation(position, rotation);
            light.type = type;
            light.lightmapBakeType = LightmapBakeType.Baked;
            light.color = new Color(1f, 0.86f, 0.66f);
            light.intensity = intensity;
            light.range = range;
            light.spotAngle = 95f;
            light.innerSpotAngle = 25f;
            light.shadows = LightShadows.Soft;
        }

        /// <summary>Probes light the jet, vehicles and people: dense on the apron, sparse along the taxi route and runway, plus a high
        /// layer without any lamp light for a jet that has taken off.</summary>
        static void Probes(Transform root)
        {
            Transform t = root.Find("LightProbes");
            if (t == null) t = AirportLayoutBuilder.Child(root, "LightProbes");
            if (!t.TryGetComponent(out LightProbeGroup group)) group = t.gameObject.AddComponent<LightProbeGroup>();

            var points = new List<Vector3>();
            foreach (float y in new[] { 0.5f, 3f, 9f })
                for (float x = -110f; x <= 110f; x += 20f)
                    for (float z = -90f; z <= 90f; z += 20f) points.Add(new Vector3(x, y, z));
            foreach (float y in new[] { 0.5f, 3f, 9f })
                for (float x = 130f; x <= 330f; x += 40f)
                    foreach (float z in new[] { 30f, 60f, 90f }) points.Add(new Vector3(x, y, z));
            foreach (float y in new[] { 1f, 9f })
                for (float z = 0f; z <= 3200f; z += 400f)
                    foreach (float x in new[] { 150f, 190f, 270f, 330f }) points.Add(new Vector3(x, y, z));
            foreach (float x in new[] { -400f, 100f, 600f })
                foreach (float z in new[] { -500f, 500f, 1600f, 3700f }) points.Add(new Vector3(x, 120f, z));
            points.RemoveAll(p => Physics.CheckSphere(p, 0.4f, ~0, QueryTriggerInteraction.Ignore) && p.y > 0.6f);   // inside a building
            group.probePositions = points.ToArray();
        }

        static ReflectionProbe CanopyProbe(Transform root)
        {
            Transform t = root.Find("CanopyReflection");
            if (t == null) t = AirportLayoutBuilder.Child(root, "CanopyReflection");
            if (!t.TryGetComponent(out ReflectionProbe probe)) probe = t.gameObject.AddComponent<ReflectionProbe>();
            t.position = new Vector3(0f, 4f, 3f);   // canopy height at the parking spot
            probe.mode = ReflectionProbeMode.Custom;
            probe.size = new Vector3(50f, 20f, 50f);
            probe.resolution = 128;
            probe.hdr = true;
            probe.nearClipPlane = 0.3f;
            probe.farClipPlane = 5000f;
            probe.importance = 1;
            return probe;
        }

        // ---------- Assets ----------

        static BakedLighting Result(string name)
        {
            string path = Folder + "/Airport_" + name + ".asset";
            var asset = AssetDatabase.LoadAssetAtPath<BakedLighting>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<BakedLighting>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        static LightingSettings Settings(bool draft)
        {
            string path = Folder + "/Airport.lighting";
            var s = AssetDatabase.LoadAssetAtPath<LightingSettings>(path);
            if (s == null)
            {
                s = new LightingSettings();
                AssetDatabase.CreateAsset(s, path);
            }
            s.realtimeGI = false;
            s.bakedGI = true;
            s.mixedBakeMode = MixedLightingMode.IndirectOnly;
            s.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU;
            s.directionalityMode = LightmapsMode.NonDirectional;
            s.lightmapResolution = draft ? 0.8f : 1.6f;
            s.lightmapPadding = 4;
            s.lightmapMaxSize = 1024;
            s.directSampleCount = draft ? 16 : 32;
            s.indirectSampleCount = draft ? 32 : 128;
            s.environmentSampleCount = draft ? 32 : 64;
            s.maxBounces = 2;
            s.lightmapCompression = LightmapCompression.NormalQuality;
            EditorUtility.SetDirty(s);
            return s;
        }
    }
}
