using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace FlightSim.EnvironmentTools
{
    /// <summary>Fewer draw calls: merges the airport's small props and signs, and hides details that are too far away to see.</summary>
    static class RenderingOptimiser
    {
        const string CombinedName = "Combined", MeshFolder = AirportLayoutBuilder.Folder + "/Meshes";
        const string CockpitPath = "Assets/_Project/Scenes/Cockpit.unity", DetailName = "CockpitDetailLOD";
        const float QuestLodBias = 0.7f, TanHalfEye = 1.11f;   // Android quality level; 96 degree eye

        // ---------- Airport ----------

        /// <summary>
        /// Signs, floodlight masts and cones become one mesh, all sign text another. The originals keep their colliders and
        /// text for editing, with drawing switched off. Vehicles get a distance limit. Rebuild Airport Dressing runs this.
        /// </summary>
        [MenuItem("Flight Sim/Environment/Combine Small Airport Props")]
        internal static void CombineAirport()
        {
            Scene scene = SceneManager.GetActiveScene();
            Transform dressing = scene.path == AirportLayoutBuilder.ScenePath ? GameObject.Find(AirportLayoutBuilder.RootName + "/Dressing")?.transform : null;
            if (dressing == null) { Debug.LogError("[Airport] Open the Airport scene and build its dressing first."); return; }

            Transform old = dressing.Find(CombinedName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            Transform group = AirportLayoutBuilder.Child(dressing, CombinedName);

            MeshRenderer[] all = dressing.GetComponentsInChildren<MeshRenderer>(true);
            MeshRenderer[] labels = all.Where(r => r.GetComponent<TextMeshPro>() != null).ToArray();
            MeshRenderer[] props = all.Where(r => !labels.Contains(r) && (r.transform.parent.name == "Signs"
                || r.name.StartsWith("FloodlightMast") || r.name.StartsWith("Cone"))).ToArray();
            foreach (MeshRenderer r in labels) r.GetComponent<TextMeshPro>().ForceMeshUpdate(true, true);

            Combine(group, "SmallProps", props, r => r.GetComponent<MeshFilter>().sharedMesh);
            MeshRenderer text = Combine(group, "SignText", labels, r => r.GetComponent<TextMeshPro>().mesh);
            text.shadowCastingMode = ShadowCastingMode.Off;
            foreach (MeshRenderer r in labels) r.gameObject.tag = "EditorOnly";   // left out of builds

            foreach (Transform vehicle in dressing.Find("Vehicles"))
                if (!vehicle.name.StartsWith("Cone")) HideBeyond(vehicle.gameObject, 500f, vehicle.GetComponentsInChildren<Renderer>());

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"[Airport] Combined {props.Length} props and {labels.Length} signs.");
        }

        /// <summary>Hides what is behind the hangars and other buildings. Run again after moving buildings.</summary>
        [MenuItem("Flight Sim/Environment/Bake Airport Occlusion")]
        static void BakeOcclusion()
        {
            if (SceneManager.GetActiveScene().path != AirportLayoutBuilder.ScenePath) { Debug.LogError("[Airport] Open the Airport scene first."); return; }
            StaticOcclusionCulling.smallestOccluder = 8f;   // buildings only
            StaticOcclusionCulling.smallestHole = 1f;
            StaticOcclusionCulling.backfaceThreshold = 100f;
            bool ok = StaticOcclusionCulling.Compute();
            Debug.Log($"[Airport] Occlusion baked: {ok}, {StaticOcclusionCulling.umbraDataSize / 1024} KB.");
        }

        static MeshRenderer Combine(Transform parent, string name, MeshRenderer[] sources, System.Func<MeshRenderer, Mesh> meshOf)
        {
            Material[] materials = sources.SelectMany(r => r.sharedMaterials).Distinct().ToArray();
            var parts = new List<Mesh>();
            foreach (Material material in materials)
            {
                var pieces = new List<CombineInstance>();
                foreach (MeshRenderer r in sources)
                    for (int i = 0; i < r.sharedMaterials.Length; i++)
                        if (r.sharedMaterials[i] == material)
                            pieces.Add(new CombineInstance { mesh = meshOf(r), subMeshIndex = i, transform = parent.worldToLocalMatrix * r.localToWorldMatrix });
                var part = new Mesh { indexFormat = IndexFormat.UInt32 };
                part.CombineMeshes(pieces.ToArray(), true, true);
                parts.Add(part);
            }
            var built = new Mesh { name = "Combined_" + name };
            if (parts.Sum(p => p.vertexCount) > 65000) built.indexFormat = IndexFormat.UInt32;
            built.CombineMeshes(parts.Select(p => new CombineInstance { mesh = p }).ToArray(), false, false);
            foreach (Mesh p in parts) Object.DestroyImmediate(p);

            string path = MeshFolder + "/" + built.name + ".asset";
            var asset = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (asset == null) AssetDatabase.CreateAsset(asset = built, path);
            else { EditorUtility.CopySerialized(built, asset); Object.DestroyImmediate(built); }

            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = asset;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.receiveGI = ReceiveGI.LightProbes;
            renderer.lightProbeUsage = LightProbeUsage.Off;   // spans kilometres: plain ambient light, as in AirportLightBaker
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
            foreach (MeshRenderer r in sources) r.enabled = false;
            return renderer;
        }

        // ---------- Jet ----------

        /// <summary>
        /// Hides cockpit parts that are too small to see from where the player stands: switches, lamps and labels beyond 6 m,
        /// levers and panels beyond 20 m. They cast no shadows. Adds two LOD groups to the jet in the Cockpit scene; the jet prefab is not changed.
        /// </summary>
        [MenuItem("Flight Sim/Environment/Set Up Cockpit Detail Levels")]
        static void CockpitDetail()
        {
            Scene scene = SceneManager.GetActiveScene();
            GameObject jet = scene.path == CockpitPath ? GameObject.Find("Cockpit_Root/FA18Inspired") : null;
            if (jet == null) { Debug.LogError("[Cockpit] Open " + CockpitPath + " first."); return; }

            Transform old = jet.transform.Find(DetailName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var root = new GameObject(DetailName).transform;
            root.SetParent(jet.transform, false);
            root.localPosition = new Vector3(0f, 0.5f, 4.24f);   // middle of the cockpit

            var small = new List<Renderer>();
            var medium = new List<Renderer>();
            foreach (Renderer r in jet.transform.Find("Cockpit").GetComponentsInChildren<Renderer>(true))
            {
                float size = r.GetComponent<TMP_Text>() != null ? 0f : r.bounds.size.magnitude;
                if (size >= 0.6f) continue;
                (size < 0.15f ? small : medium).Add(r);
                r.shadowCastingMode = ShadowCastingMode.Off;   // a shadow-map pixel covers 1.5 cm: only a smudge, but one draw each
                PrefabUtility.RecordPrefabInstancePropertyModifications(r);
            }
            foreach (var level in new[] { (name: "Small", distance: 6f, parts: small), (name: "Medium", distance: 20f, parts: medium) })
            {
                var go = new GameObject(level.name);
                go.transform.SetParent(root, false);
                HideBeyond(go, level.distance, level.parts.ToArray());
            }
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"[Cockpit] Detail levels: {small.Count} small parts, {medium.Count} medium parts.");
        }

        /// <summary>One LOD level that disappears at about this distance on the Quest.</summary>
        static void HideBeyond(GameObject go, float distance, Renderer[] renderers)
        {
            LODGroup group = go.GetComponent<LODGroup>();
            if (group == null) group = go.AddComponent<LODGroup>();
            const float size = 2f;
            group.SetLODs(new[] { new LOD(size * QuestLodBias / (2f * distance * TanHalfEye), renderers) });
            group.localReferencePoint = Vector3.zero;
            group.size = size;
        }
    }
}
