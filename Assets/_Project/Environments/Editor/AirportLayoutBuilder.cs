using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace FlightSim.EnvironmentTools
{
    /// <summary>
    /// Blocks out the airport (Task 1.1): grass, apron, taxiways and runway with colliders on the Ground layer, plus
    /// painted markings. Rebuilds only Environment_Airport/Layout, so props placed elsewhere under
    /// Environment_Airport (see AirportDressingBuilder) are kept. Does not save the scene.
    ///
    /// World layout (metres): jet parked at the origin, nose +Z. Apron around it, taxiway A leads east along
    /// z = 60 to the runway, which runs along +Z. Pavement pieces butt together without overlapping and all have
    /// their top at y = 0, so wheels never cross a step; grass sits slightly lower to avoid z-fighting.
    /// </summary>
    public static class AirportLayoutBuilder
    {
        internal const string ScenePath = "Assets/_Project/Scenes/Airport.unity";
        internal const string Folder = "Assets/_Project/Environments/Airport";
        internal const string RootName = "Environment_Airport";
        const string LayoutName = "Layout";
        public const string GroundLayer = "Ground";

        internal const float ApronHalfWidth = 120f, ApronHalfDepth = 100f;
        internal const float RunwayX = 300f, RunwayWidth = 45f, RunwayStart = 0f, RunwayLength = 3200f;
        internal const float TaxiWidth = 23f, ParallelX = 170f;
        const float GrassSize = 120000f, GrassTop = -0.05f, Thickness = 1f, PaintHeight = 0.01f;

        internal const float RunwayEnd = RunwayStart + RunwayLength;
        internal const float RunwayWest = RunwayX - RunwayWidth * 0.5f;
        internal const float TaxiHalf = TaxiWidth * 0.5f;
        internal const float TaxiAZ = 60f, TaxiBZ = 1600f, TaxiCZ = RunwayEnd - 60f;

        [MenuItem("Flight Sim/Environment/Rebuild Airport Layout")]
        public static void Build()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                Debug.LogError("[Airport] Open " + ScenePath + " first.");
                return;
            }
            int layer = EnsureLayer(GroundLayer);
            if (layer < 0) return;
            EnsureFolder(Folder + "/Materials");
            EnsureFolder(Folder + "/Meshes");

            Transform root = FindOrCreateRoot(scene);
            Transform old = root.Find(LayoutName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            Transform layout = Child(root, LayoutName);

            Material grass = Lit("Airport_Grass", new Color(0.24f, 0.33f, 0.16f), 0f);
            Material concrete = Lit("Airport_Concrete", new Color(0.47f, 0.47f, 0.45f), 0.1f);
            Material asphalt = Lit("Airport_Asphalt", new Color(0.13f, 0.13f, 0.14f), 0.1f);
            Material white = Lit("Airport_PaintWhite", new Color(0.88f, 0.88f, 0.86f), 0.1f);
            Material yellow = Lit("Airport_PaintYellow", new Color(0.9f, 0.68f, 0.08f), 0.1f);

            AirportTextures.Assign(grass, "Ground_Grass", 40f);
            AirportTextures.Assign(concrete, "Ground_Concrete", 10f);
            AirportTextures.Assign(asphalt, "Ground_Asphalt", 8f);

            float half = GrassSize * 0.5f;
            Slab(layout, "Grass", -half, half, -half, half, GrassTop, grass, layer);
            Slab(layout, "Apron", -ApronHalfWidth, ApronHalfWidth, -ApronHalfDepth, ApronHalfDepth, 0f, concrete, layer);
            Slab(layout, "Runway", RunwayWest, RunwayX + RunwayWidth * 0.5f, RunwayStart, RunwayEnd, 0f, asphalt, layer);

            Transform taxi = Child(layout, "Taxiways");
            float west = ParallelX - TaxiHalf, east = ParallelX + TaxiHalf;
            Slab(taxi, "Taxiway_A", ApronHalfWidth, RunwayWest, TaxiAZ - TaxiHalf, TaxiAZ + TaxiHalf, 0f, asphalt, layer);
            Slab(taxi, "Taxiway_Parallel", west, east, TaxiAZ + TaxiHalf, TaxiCZ - TaxiHalf, 0f, asphalt, layer);
            Slab(taxi, "Taxiway_B", east, RunwayWest, TaxiBZ - TaxiHalf, TaxiBZ + TaxiHalf, 0f, asphalt, layer);
            Slab(taxi, "Taxiway_C", west, RunwayWest, TaxiCZ - TaxiHalf, TaxiCZ + TaxiHalf, 0f, asphalt, layer);

            Transform markings = Child(layout, "Markings");
            Paint(markings, "Markings_White", RunwayPaint(), white, layer);
            Paint(markings, "Markings_Yellow", TaxiPaint(), yellow, layer);

            foreach (Transform t in layout.GetComponentsInChildren<Transform>())
                GameObjectUtility.SetStaticEditorFlags(t.gameObject,
                    StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);

            // The real apron and grass now cover the temporary 400 x 400 m plane.
            GameObject placeholder = GameObject.Find("Walkthrough/Apron_Placeholder");
            if (placeholder != null) Object.DestroyImmediate(placeholder);

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[Airport] Layout rebuilt. Runway " + RunwayLength + " x " + RunwayWidth + " m at x = " + RunwayX + ".");
        }

        // ---------- Markings ----------

        static List<Rect> RunwayPaint()
        {
            var r = new List<Rect>();
            float edge = RunwayWidth * 0.5f - 1.2f;
            r.Add(Centred(RunwayX - edge, RunwayStart + RunwayLength * 0.5f, 0.9f, RunwayLength));
            r.Add(Centred(RunwayX + edge, RunwayStart + RunwayLength * 0.5f, 0.9f, RunwayLength));
            for (float z = RunwayStart + 75f; z <= RunwayEnd - 75f; z += 50f)
                r.Add(Centred(RunwayX, z, 0.9f, 30f));
            foreach (int end in new[] { 0, 1 })
            {
                float sign = end == 0 ? 1f : -1f, threshold = end == 0 ? RunwayStart : RunwayEnd;
                foreach (float side in new[] { -1f, 1f })
                {
                    for (int i = 0; i < 6; i++)   // threshold "piano keys"
                        r.Add(Centred(RunwayX + side * (2.7f + i * 3.3f), threshold + sign * 21f, 1.8f, 30f));
                    r.Add(Centred(RunwayX + side * 9f, threshold + sign * 325f, 6f, 45f));   // aiming point
                }
            }
            return r;
        }

        static List<Rect> TaxiPaint()
        {
            const float line = 0.3f, half = line * 0.5f;
            var r = new List<Rect>();
            // Lead-out from the parked jet's nose, then east along taxiway A to the runway edge.
            r.Add(Rect.MinMaxRect(-half, 12f, half, TaxiAZ - half));
            r.Add(Rect.MinMaxRect(-half, TaxiAZ - half, RunwayWest, TaxiAZ + half));
            r.Add(Rect.MinMaxRect(ParallelX - half, TaxiAZ + half, ParallelX + half, TaxiCZ - half));
            r.Add(Rect.MinMaxRect(ParallelX + half, TaxiBZ - half, RunwayWest, TaxiBZ + half));
            r.Add(Rect.MinMaxRect(ParallelX - half, TaxiCZ - half, RunwayWest, TaxiCZ + half));
            // Hold-short bars, 40 m from the runway edge, split around the centreline.
            foreach (float z in new[] { TaxiAZ, TaxiBZ, TaxiCZ })
                foreach (float side in new[] { -1f, 1f })
                    for (int bar = 0; bar < 2; bar++)
                        r.Add(Centred(RunwayWest - 40f + bar * 0.9f, z + side * (half + 5.5f), 0.45f, 10.6f));
            return r;
        }

        static Rect Centred(float x, float z, float width, float length) =>
            new Rect(x - width * 0.5f, z - length * 0.5f, width, length);

        /// <summary>All rectangles (x/z) of one colour become a single mesh asset, so each colour is one draw call.</summary>
        static void Paint(Transform parent, string name, List<Rect> rects, Material material, int layer)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var t = new List<int>();
            foreach (Rect q in rects)
            {
                int b = v.Count;
                v.Add(new Vector3(q.xMin, 0f, q.yMin));
                v.Add(new Vector3(q.xMin, 0f, q.yMax));
                v.Add(new Vector3(q.xMax, 0f, q.yMax));
                v.Add(new Vector3(q.xMax, 0f, q.yMin));
                for (int i = 0; i < 4; i++) n.Add(Vector3.up);
                t.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
            }

            string path = Folder + "/Meshes/" + name + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool isNew = mesh == null;
            if (isNew) mesh = new Mesh { name = name };
            mesh.Clear();
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            if (isNew) AssetDatabase.CreateAsset(mesh, path);
            else EditorUtility.SetDirty(mesh);

            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)) { layer = layer };
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, PaintHeight, 0f);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ---------- Helpers ----------

        static void Slab(Transform parent, string name, float x0, float x1, float z0, float z1, float top, Material material, int layer)
        {
            var centre = new Vector3((x0 + x1) * 0.5f, top - Thickness * 0.5f, (z0 + z1) * 0.5f);
            var size = new Vector3(x1 - x0, Thickness, z1 - z0);
            // Vertices are in world space and UVs in metres, so textures line up across neighbouring pieces.
            var kit = new MeshKit();
            kit.Box(centre, size, MeshKit.Metres);
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer), typeof(BoxCollider)) { layer = layer };
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = kit.Save(Folder + "/Meshes/Ground_" + name + ".asset", out _);
            var box = go.GetComponent<BoxCollider>();
            box.center = centre;
            box.size = size;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        internal static Transform FindOrCreateRoot(Scene scene)
        {
            foreach (GameObject go in scene.GetRootGameObjects())
                if (go.name == RootName) return go.transform;
            var root = new GameObject(RootName);
            SceneManager.MoveGameObjectToScene(root, scene);
            return root.transform;
        }

        internal static Transform Child(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        internal static Material Lit(string name, Color color, float smoothness)
        {
            string path = Folder + "/Materials/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;   // keep any later hand edits
            m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        /// <summary>Switches emission on. URP removes the keyword again on import when the flags are None or EmissiveIsBlack.</summary>
        internal static void Glow(Material m)
        {
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            m.EnableKeyword("_EMISSION");
            EditorUtility.SetDirty(m);
        }

        internal static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = path.Substring(0, path.LastIndexOf('/'));
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(path.LastIndexOf('/') + 1));
        }

        static int EnsureLayer(string name)
        {
            int existing = LayerMask.NameToLayer(name);
            if (existing >= 0) return existing;
            var tags = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            SerializedProperty layers = tags.FindProperty("layers");
            for (int i = 6; i < layers.arraySize; i++)   // 0-5 are reserved by Unity
            {
                SerializedProperty slot = layers.GetArrayElementAtIndex(i);
                if (!string.IsNullOrEmpty(slot.stringValue)) continue;
                slot.stringValue = name;
                tags.ApplyModifiedProperties();
                return i;
            }
            Debug.LogError("[Airport] No free layer slot for " + name + ".");
            return -1;
        }
    }
}
