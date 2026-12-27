using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using FlightSim.Environments;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace FlightSim.EnvironmentTools
{
    /// <summary>
    /// Clouds as billboards. Eight clouds are modelled as 3D noise, lit from three sides and saved as one small texture; the
    /// headset only draws cards. Airport and Terrain share the same mesh, so the clouds stay in place during the switch.
    /// </summary>
    static class CloudBuilder
    {
        const string Folder = "Assets/_Project/Environments/Sky", ObjectName = "Clouds";
        const int Columns = 2, Rows = 4, CellWidth = 512, CellHeight = 256;
        const int GridX = 256, GridY = 128, GridZ = 128;

        [MenuItem("Flight Sim/Environment/Add Clouds")]
        static void Add()
        {
            Scene scene = SceneManager.GetActiveScene();
            Transform root = null;
            foreach (GameObject go in scene.GetRootGameObjects())
                if (go.name == "Environment_Airport" || go.name == "Environment_Terrain") root = go.transform;
            if (root == null) { Debug.LogError("[Clouds] Open the Airport or Terrain scene first."); return; }

            Transform old = root.Find(ObjectName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var clouds = new GameObject(ObjectName, typeof(MeshFilter), typeof(MeshRenderer), typeof(CloudLayer));
            clouds.transform.SetParent(root, false);
            clouds.GetComponent<MeshFilter>().sharedMesh = CloudMesh();
            var renderer = clouds.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = CloudMaterial();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[Clouds] Added to " + scene.name + ".");
        }

        [MenuItem("Flight Sim/Environment/Redraw Cloud Texture")]
        static void Redraw() => DrawTexture();

        static Material CloudMaterial()
        {
            string path = Folder + "/Clouds.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            m = new Material(Shader.Find("Flight Sim/Clouds"));
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "/Clouds.png");
            m.SetTexture("_Clouds", texture != null ? texture : DrawTexture());
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        // ---------- Where the clouds are ----------

        static Mesh CloudMesh()
        {
            string path = Folder + "/Clouds.asset";
            var random = new System.Random(11);
            float Range(float a, float b) => a + (b - a) * (float)random.NextDouble();
            var placed = new List<(Vector3 centre, float half)>();
            Scatter(70, 1500f, 10000f, 260f, 600f);
            Scatter(110, 10000f, 32000f, 500f, 1100f);

            void Scatter(int count, float from, float to, float smallest, float largest)
            {
                for (int n = 0, tries = 0; n < count && tries < 5000; tries++)
                {
                    float angle = Range(0f, Mathf.PI * 2f), r = Mathf.Sqrt(Range(from * from, to * to));
                    float x = Mathf.Cos(angle) * r + 300f, z = Mathf.Sin(angle) * r + 2500f, half = Range(smallest, largest);
                    float bottom = 780f + Range(-60f, 180f);
                    if (new Vector2(x, z).magnitude < 1800f) continue;   // none straight above the parked jet
                    if (IslandShape.Height(x, z) > bottom - 250f) continue;   // keep off the mountains
                    if (placed.Exists(c => new Vector2(c.centre.x - x, c.centre.z - z).magnitude < (c.half + half) * 0.75f)) continue;
                    placed.Add((new Vector3(x, bottom + half * 0.5f, z), half));
                    n++;
                }
            }

            var vertices = new List<Vector3>();
            var corners = new List<Vector4>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            var bounds = new Bounds(placed[0].centre, Vector3.zero);
            foreach (var cloud in placed)
            {
                int cell = random.Next(Columns * Rows), start = vertices.Count;
                float width = cloud.half * Range(0.85f, 1.1f);
                float u0 = cell % Columns / (float)Columns, v0 = cell / Columns / (float)Rows, half = cloud.half;
                foreach (var c in new[] { new Vector2(-1, -1), new Vector2(-1, 1), new Vector2(1, 1), new Vector2(1, -1) })
                {
                    vertices.Add(cloud.centre);
                    corners.Add(new Vector4(c.x, c.y, width, half * 0.5f));
                    uvs.Add(new Vector2(u0 + (c.x * 0.5f + 0.5f) / Columns, v0 + (c.y * 0.5f + 0.5f) / Rows));
                }
                triangles.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
                bounds.Encapsulate(new Bounds(cloud.centre, Vector3.one * half * 2.3f));
            }

            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool isNew = mesh == null;
            if (isNew) mesh = new Mesh();
            mesh.Clear();
            mesh.name = "Clouds";
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, corners);
            mesh.SetUVs(1, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.bounds = bounds;
            if (isNew) AssetDatabase.CreateAsset(mesh, path); else EditorUtility.SetDirty(mesh);
            return mesh;
        }

        // ---------- What they look like ----------

        static Texture2D DrawTexture()
        {
            var pixels = new Color[Columns * CellWidth * Rows * CellHeight];
            for (int cell = 0; cell < Columns * Rows; cell++) DrawCloud(cell, pixels);
            var texture = new Texture2D(Columns * CellWidth, Rows * CellHeight, TextureFormat.RGBA32, false, true);
            texture.SetPixels(pixels);
            string path = Folder + "/Clouds.png";
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.sRGBTexture = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Trilinear;
            importer.maxTextureSize = 1024;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings
                { name = "Android", overridden = true, maxTextureSize = 1024, format = TextureImporterFormat.ASTC_6x6 });
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>One cumulus, 2 wide x 1 high x 1 deep: overlapping balls with a flat base, eroded by noise.</summary>
        static void DrawCloud(int cell, Color[] pixels)
        {
            var random = new System.Random(100 + cell);
            float Range(float a, float b) => a + (b - a) * (float)random.NextDouble();
            var balls = new Vector4[14];
            for (int i = 0; i < balls.Length; i++)
            {
                float x = Range(0.35f, 1.65f), middle = 1f - Mathf.Abs(x - 1f) / 0.75f;
                float radius = Mathf.Lerp(0.12f, 0.27f, middle) * Range(0.8f, 1.15f);
                balls[i] = new Vector4(x, 0.2f + Range(0f, 0.36f) * middle, 0.5f + Range(-0.18f, 0.18f), radius);
            }

            var density = new float[GridX * GridY * GridZ];
            int At(int x, int y, int z) => (z * GridY + y) * GridX + x;
            Parallel.For(0, GridZ, k =>
            {
                for (int j = 0; j < GridY; j++)
                    for (int i = 0; i < GridX; i++)
                    {
                        var p = new Vector3((i + 0.5f) / GridY, (j + 0.5f) / GridY, (k + 0.5f) / GridY);
                        float shape = -1f;
                        foreach (Vector4 b in balls) shape = Mathf.Max(shape, 1f - Vector3.Distance(p, b) / b.w);
                        if (shape < -0.6f) continue;
                        float noise = Fbm(p * 7f, 5, cell * 31) - 0.5f;
                        float flat = Mathf.Clamp01((p.y - 0.1f) / 0.07f);
                        float edge = Mathf.Clamp01(Mathf.Min(Mathf.Min(p.x, 2f - p.x), Mathf.Min(1f - p.y, p.y)) / 0.05f);
                        density[At(i, j, k)] = Mathf.Clamp01((shape + noise * 1.25f) * 3.2f) * flat * edge;
                    }
            });

            // Sunlight that reaches each point from the right, from above and from the left.
            float[] right = new float[density.Length], top = new float[density.Length], left = new float[density.Length];
            const float thickness = 9f / GridY;
            float Light(float depth) => 0.72f * Mathf.Exp(-depth) + 0.28f * Mathf.Exp(-depth * 0.2f);   // the second part: light scattered around inside
            Parallel.For(0, GridZ, k =>
            {
                for (int j = 0; j < GridY; j++)
                {
                    float d = 0f;
                    for (int i = GridX - 1; i >= 0; i--) { d += density[At(i, j, k)] * thickness; right[At(i, j, k)] = Light(d); }
                    d = 0f;
                    for (int i = 0; i < GridX; i++) { d += density[At(i, j, k)] * thickness; left[At(i, j, k)] = Light(d); }
                }
                for (int i = 0; i < GridX; i++)
                {
                    float d = 0f;
                    for (int j = GridY - 1; j >= 0; j--) { d += density[At(i, j, k)] * thickness; top[At(i, j, k)] = Light(d); }
                }
            });

            // Look through the cloud from the front.
            var seen = new Color[GridX * GridY];
            Parallel.For(0, GridY, j =>
            {
                for (int i = 0; i < GridX; i++)
                {
                    float through = 1f, r = 0f, g = 0f, b = 0f;
                    for (int k = 0; k < GridZ && through > 0.004f; k++)
                    {
                        int at = At(i, j, k);
                        if (density[at] <= 0f) continue;
                        float stop = through * (1f - Mathf.Exp(-density[at] * 22f / GridY));
                        r += stop * right[at]; g += stop * top[at]; b += stop * left[at];
                        through -= stop;
                    }
                    float a = 1f - through;
                    seen[j * GridX + i] = a > 0.01f ? new Color(r / a, g / a, b / a, a) : new Color(0.85f, 0.85f, 0.85f, 0f);
                }
            });

            int x0 = cell % Columns * CellWidth, y0 = cell / Columns * CellHeight;
            for (int y = 0; y < CellHeight; y++)
                for (int x = 0; x < CellWidth; x++)
                {
                    float gx = Mathf.Clamp((x + 0.5f) * GridX / CellWidth - 0.5f, 0f, GridX - 1.001f), gy = Mathf.Clamp((y + 0.5f) * GridY / CellHeight - 0.5f, 0f, GridY - 1.001f);
                    int i = (int)gx, j = (int)gy;
                    Color low = Color.Lerp(seen[j * GridX + i], seen[j * GridX + i + 1], gx - i), high = Color.Lerp(seen[(j + 1) * GridX + i], seen[(j + 1) * GridX + i + 1], gx - i);
                    pixels[(y0 + y) * Columns * CellWidth + x0 + x] = Color.Lerp(low, high, gy - j);
                }
        }

        // ---------- 3D noise ----------

        static float Fbm(Vector3 p, int octaves, int seed)
        {
            float sum = 0f, amplitude = 0.5f, total = 0f;
            for (int i = 0; i < octaves; i++, p *= 2.03f, amplitude *= 0.55f) { sum += Noise(p, seed + i * 17) * amplitude; total += amplitude; }
            return sum / total;
        }

        static float Noise(Vector3 p, int seed)
        {
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
            float u = Fade(p.x - x), v = Fade(p.y - y), w = Fade(p.z - z);
            float Row(int j, int k) => Mathf.Lerp(Hash(x, j, k, seed), Hash(x + 1, j, k, seed), u);
            return Mathf.Lerp(Mathf.Lerp(Row(y, z), Row(y + 1, z), v), Mathf.Lerp(Row(y, z + 1), Row(y + 1, z + 1), v), w);
        }

        static float Fade(float t) => t * t * (3f - 2f * t);

        static float Hash(int x, int y, int z, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + z * 1440662683 + seed * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffff) / 65535f;
            }
        }
    }
}
