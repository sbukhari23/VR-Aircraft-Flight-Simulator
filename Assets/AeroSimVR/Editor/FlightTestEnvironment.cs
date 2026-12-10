using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace AeroSimVR.Editor
{
    /// <summary>
    /// Speed-reference scenery for the flight test field (2026-11-25: "nothing to reference the speed with"):
    /// a tiled patchwork-field ground texture, low-poly trees and buildings scattered in 1 km chunks (one static mesh
    /// per chunk, two submeshes, so frustum culling still works) and runway distance boards every 300 m. Everything is
    /// generated from a fixed seed; meshes are saved in one asset so the scene stays small. Stand-in until the
    /// procedural terrain module exists.
    /// </summary>
    public static class FlightTestEnvironment
    {
        public const string Dir = ProjectSetup.Root + "/Art/Environment";
        public const string GroundTexture = Dir + "/Ground_Fields.png";
        public const string PropsAsset = Dir + "/SpeedReferenceProps.asset";
        public const float FieldSize = 12000f, ChunkSize = 1000f, TileMetres = 250f;
        /// <summary>Ground slab edge (120 km, beyond the 40 km view distance from anywhere near the field).</summary>
        public const float GroundSize = 120000f;
        /// <summary>Distant hills ring (one mesh): gives a horizon and far reference at the longer view distance.</summary>
        public const int HillCount = 36;
        public const float HillRingInner = 12000f, HillRingOuter = 34000f;
        public const int TreesPerChunk = 50, BuildingsPerChunk = 4, Seed = 20261125;

        /// <summary>Builds the scenery under a new root in the open scene. runwayZ0/Z1 bound the runway strip kept clear.</summary>
        public static GameObject Build(float centreZ, float runwayZ0, float runwayZ1, Material groundMaterial)
        {
            ProjectSetup.Folder(Dir);
            ConfigureGround(groundMaterial);
            var treeMat = Lit("Env_Tree", new Color(0.16f, 0.28f, 0.14f));
            var buildingMat = Lit("Env_Building", new Color(0.62f, 0.6f, 0.56f));
            var boardMat = Lit("Env_Board", new Color(0.08f, 0.08f, 0.08f));
            var hillMat = Lit("Env_Hill", new Color(0.30f, 0.36f, 0.30f));

            // Fresh props asset each time (meshes are deterministic).
            AssetDatabase.DeleteAsset(PropsAsset);
            var holder = new Mesh { name = "SpeedReferenceProps" };   // empty main asset; chunk meshes are sub-assets
            AssetDatabase.CreateAsset(holder, PropsAsset);

            var root = new GameObject("Speed Reference Scenery");
            var rng = new System.Random(Seed);
            int n = Mathf.RoundToInt(FieldSize / ChunkSize);
            int trees = 0, buildings = 0;
            for (int ix = 0; ix < n; ix++)
            for (int iz = 0; iz < n; iz++)
            {
                float x0 = -FieldSize / 2 + ix * ChunkSize, z0 = centreZ - FieldSize / 2 + iz * ChunkSize;
                var tv = new List<Vector3>(); var tt = new List<int>();
                var bt = new List<int>();
                for (int k = 0; k < TreesPerChunk; k++)
                {
                    var p = new Vector3(x0 + (float)rng.NextDouble() * ChunkSize, 0f, z0 + (float)rng.NextDouble() * ChunkSize);
                    if (NearRunway(p, runwayZ0, runwayZ1, 140f)) continue;
                    float h = 8f + (float)rng.NextDouble() * 10f, r = 2.5f + (float)rng.NextDouble() * 2.5f;
                    AddPyramid(tv, tt, p, r, h, (float)rng.NextDouble() * 90f);
                    trees++;
                }
                for (int k = 0; k < BuildingsPerChunk; k++)
                {
                    var p = new Vector3(x0 + (float)rng.NextDouble() * ChunkSize, 0f, z0 + (float)rng.NextDouble() * ChunkSize);
                    if (NearRunway(p, runwayZ0, runwayZ1, 220f)) continue;
                    var size = new Vector3(10f + (float)rng.NextDouble() * 25f, 6f + (float)rng.NextDouble() * 18f, 10f + (float)rng.NextDouble() * 25f);
                    AddBox(tv, bt, p + Vector3.up * size.y * 0.5f, size, (float)rng.NextDouble() * 90f);
                    buildings++;
                }
                if (tt.Count == 0 && bt.Count == 0) continue;
                var mesh = new Mesh { name = $"Props_{ix}_{iz}", indexFormat = IndexFormat.UInt16 };
                mesh.SetVertices(tv); mesh.subMeshCount = 2;
                mesh.SetTriangles(tt, 0); mesh.SetTriangles(bt, 1);
                mesh.RecalculateNormals(); mesh.RecalculateBounds();
                AssetDatabase.AddObjectToAsset(mesh, holder);
                var go = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(root.transform, false);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterials = new[] { treeMat, buildingMat };
                mr.shadowCastingMode = ShadowCastingMode.Off;
                go.isStatic = true;
            }

            // Runway distance boards: one every 300 m on both sides, 2 m x 3 m, facing the approach.
            var boards = new GameObject("Runway Distance Boards").transform;
            boards.SetParent(root.transform, false);
            for (float z = runwayZ0 + 300f; z < runwayZ1; z += 300f)
                foreach (float x in new[] { -40f, 40f })
                {
                    var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    b.name = $"Board_{z:0}_{(x < 0 ? "L" : "R")}";
                    Object.DestroyImmediate(b.GetComponent<Collider>());
                    b.transform.SetParent(boards, false);
                    b.transform.position = new Vector3(x, 1.6f, z);
                    b.transform.localScale = new Vector3(3f, 2.4f, 0.3f);
                    b.GetComponent<Renderer>().sharedMaterial = boardMat;
                    b.isStatic = true;
                }

            // Distant hills: low faceted cones on a ring around the field, one static mesh, no shadows.
            {
                var hv = new List<Vector3>(); var ht = new List<int>();
                var hr = new System.Random(Seed + 2);
                for (int k = 0; k < HillCount; k++)
                {
                    float ang = (k + (float)hr.NextDouble() * 0.6f) / HillCount * Mathf.PI * 2f;
                    float dist = Mathf.Lerp(HillRingInner, HillRingOuter, (float)hr.NextDouble());
                    var c = new Vector3(Mathf.Sin(ang) * dist, 0f, centreZ + Mathf.Cos(ang) * dist);
                    float h = 300f + (float)hr.NextDouble() * 1300f, r = 1800f + (float)hr.NextDouble() * 2600f;
                    AddHill(hv, ht, c, r, h, hr);
                }
                var hm = new Mesh { name = "Horizon_Hills", indexFormat = IndexFormat.UInt16 };
                hm.SetVertices(hv); hm.SetTriangles(ht, 0); hm.RecalculateNormals(); hm.RecalculateBounds();
                AssetDatabase.AddObjectToAsset(hm, holder);
                var hg = new GameObject("Horizon Hills", typeof(MeshFilter), typeof(MeshRenderer));
                hg.transform.SetParent(root.transform, false);
                hg.GetComponent<MeshFilter>().sharedMesh = hm;
                var hmr = hg.GetComponent<MeshRenderer>(); hmr.sharedMaterial = hillMat; hmr.shadowCastingMode = ShadowCastingMode.Off;
                hg.isStatic = true;
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[AeroSim] Speed reference scenery: {trees} trees, {buildings} buildings in {root.transform.childCount - 2} chunks, {HillCount} horizon hills.");
            return root;
        }

        static bool NearRunway(Vector3 p, float z0, float z1, float clearance) =>
            Mathf.Abs(p.x) < clearance && p.z > z0 - 600f && p.z < z1 + 600f;

        static void AddPyramid(List<Vector3> v, List<int> t, Vector3 basePos, float r, float h, float yawDeg)
        {
            int i = v.Count;
            var q = Quaternion.Euler(0f, yawDeg, 0f);
            v.Add(basePos + Vector3.up * h);
            for (int k = 0; k < 4; k++) v.Add(basePos + q * (Quaternion.Euler(0f, 90f * k, 0f) * new Vector3(r, 0f, 0f)));
            for (int k = 0; k < 4; k++) { t.Add(i); t.Add(i + 1 + (k + 1) % 4); t.Add(i + 1 + k); }
        }

        /// <summary>Faceted hill: a 10-sided cone with a jittered mid ring and a slightly offset peak.</summary>
        static void AddHill(List<Vector3> v, List<int> t, Vector3 c, float r, float h, System.Random rng)
        {
            const int sides = 10;
            int i = v.Count;
            v.Add(c + new Vector3(((float)rng.NextDouble() - 0.5f) * r * 0.3f, h, ((float)rng.NextDouble() - 0.5f) * r * 0.3f));
            for (int k = 0; k < sides; k++)
            {
                float a = k * Mathf.PI * 2f / sides;
                float m = 0.45f + (float)rng.NextDouble() * 0.2f;
                v.Add(c + new Vector3(Mathf.Sin(a) * r * m, h * (0.45f + (float)rng.NextDouble() * 0.2f), Mathf.Cos(a) * r * m));
            }
            for (int k = 0; k < sides; k++)
            {
                float a = k * Mathf.PI * 2f / sides;
                v.Add(c + new Vector3(Mathf.Sin(a) * r, -2f, Mathf.Cos(a) * r));
            }
            for (int k = 0; k < sides; k++)
            {
                int m0 = i + 1 + k, m1 = i + 1 + (k + 1) % sides, b0 = i + 1 + sides + k, b1 = i + 1 + sides + (k + 1) % sides;
                t.Add(i); t.Add(m1); t.Add(m0);                                  // same winding as the trees
                t.Add(m0); t.Add(b1); t.Add(b0); t.Add(m0); t.Add(m1); t.Add(b1);
            }
        }

        static void AddBox(List<Vector3> v, List<int> t, Vector3 c, Vector3 s, float yawDeg)
        {
            var q = Quaternion.Euler(0f, yawDeg, 0f);
            Vector3 P(float x, float y, float z) => c + q * Vector3.Scale(new Vector3(x, y, z), s * 0.5f);
            // four walls and a roof, each face with its own vertices (flat shading)
            var faces = new[]
            {
                new[] { P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1) },
                new[] { P(1, -1, -1), P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1) },
                new[] { P(1, -1, 1), P(1, -1, -1), P(1, 1, -1), P(1, 1, 1) },
                new[] { P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1) },
                new[] { P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1), P(-1, 1, -1) },
            };
            foreach (var f in faces)
            {
                int i = v.Count; v.AddRange(f);
                t.Add(i); t.Add(i + 2); t.Add(i + 1); t.Add(i); t.Add(i + 3); t.Add(i + 2);
            }
        }

        static Material Lit(string name, Color c)
        {
            string path = ProjectSetup.Root + "/Materials/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", 0.1f); m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Patchwork-field texture (fields of varied green/brown with darker hedge lines) tiled every TileMetres.</summary>
        static void ConfigureGround(Material ground)
        {
            if (!File.Exists(GroundTexture))
            {
                const int size = 512, cells = 4;
                var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
                var rng = new System.Random(Seed + 1);
                var palette = new[] { new Color(0.33f, 0.42f, 0.22f), new Color(0.40f, 0.46f, 0.25f), new Color(0.47f, 0.43f, 0.28f),
                                      new Color(0.29f, 0.37f, 0.20f), new Color(0.52f, 0.49f, 0.33f) };
                var cellColour = new Color[cells, cells];
                for (int a = 0; a < cells; a++) for (int b = 0; b < cells; b++) cellColour[a, b] = palette[rng.Next(palette.Length)];
                int cell = size / cells;
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var c = cellColour[x / cell, y / cell];
                    float noise = Mathf.PerlinNoise(x * 0.05f, y * 0.05f) * 0.12f - 0.06f;
                    bool hedge = x % cell < 3 || y % cell < 3;
                    if (hedge) c = new Color(0.17f, 0.24f, 0.13f);
                    else if (((x + y) / 6) % 2 == 0) c *= 0.96f;          // crop rows
                    tex.SetPixel(x, y, new Color(c.r + noise, c.g + noise, c.b + noise));
                }
                File.WriteAllBytes(GroundTexture, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(GroundTexture);
            }
            var ti = (TextureImporter)AssetImporter.GetAtPath(GroundTexture);
            ti.wrapMode = TextureWrapMode.Repeat; ti.mipmapEnabled = true; ti.anisoLevel = 8; ti.maxTextureSize = 512;
            ti.SaveAndReimport();
            if (ground == null) return;
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(GroundTexture);
            ground.SetTexture("_BaseMap", t); ground.mainTexture = t;
            ground.SetColor("_BaseColor", Color.white);
            float tiles = GroundSize / TileMetres;
            ground.SetTextureScale("_BaseMap", new Vector2(tiles, tiles));
            EditorUtility.SetDirty(ground);
        }
    }
}
