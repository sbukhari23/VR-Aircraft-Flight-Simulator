using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace FlightSim.EnvironmentTools
{
    /// <summary>Generates the environments' small tiling textures and palettes once, as PNG assets. Use the menu item to redraw them in place after changing the code.</summary>
    static class AirportTextures
    {
        static string FolderOf(string name) => name.StartsWith("Terrain_")
            ? "Assets/_Project/Environments/Terrain/Textures" : AirportLayoutBuilder.Folder + "/Textures";

        /// <summary>Gives a material a generated tiling texture (UVs are in metres) unless it already has one.</summary>
        public static void Assign(Material m, string texture, float metresPerTile)
        {
            if (m.GetTexture("_BaseMap") != null) return;
            m.SetTexture("_BaseMap", Get(texture));
            m.SetTextureScale("_BaseMap", Vector2.one / metresPerTile);
            EditorUtility.SetDirty(m);
        }

        /// <summary>
        /// Bumps that match the colour texture, and slow light and dark patches (much larger than one tile) that hide the repetition.
        /// </summary>
        public static void AddRelief(Material m, string normalMap, float patchMetres)
        {
            if (normalMap != null)
            {
                m.SetTexture("_BumpMap", Get(normalMap));   // follows the tiling of the colour texture
                m.SetFloat("_BumpScale", 1f);
                m.EnableKeyword("_NORMALMAP");
            }
            if (patchMetres > 0f)
            {
                m.SetTexture("_DetailAlbedoMap", Get("Ground_Patches"));
                m.SetTextureScale("_DetailAlbedoMap", Vector2.one / patchMetres);
                m.EnableKeyword("_DETAIL_MULX2");
            }
            EditorUtility.SetDirty(m);
        }

        [MenuItem("Flight Sim/Environment/Add Surface Relief")]
        public static void AddRelief()
        {
            Material Load(string name) => AssetDatabase.LoadAssetAtPath<Material>(AirportLayoutBuilder.Folder + "/Materials/" + name + ".mat");
            AddRelief(Load("Airport_Concrete"), "Ground_Concrete_Normal", 170f);
            AddRelief(Load("Airport_Asphalt"), "Ground_Asphalt_Normal", 130f);
            AddRelief(Load("Airport_Grass"), null, 610f);
            AddRelief(Load("Airport_Metal"), "Metal_Corrugated_Normal", 0f);
            // Normal maps need tangents. MeshKit adds them to new meshes; this is for meshes saved before.
            foreach (string name in new[] { "Ground_Apron", "Ground_Runway", "Ground_Taxiway_A", "Ground_Taxiway_B", "Ground_Taxiway_C", "Ground_Taxiway_Parallel", "Hangar", "Warehouse" })
            {
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(AirportLayoutBuilder.Folder + "/Meshes/" + name + ".asset");
                mesh.RecalculateTangents();
                EditorUtility.SetDirty(mesh);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[Environment] Surface relief added.");
        }

        [MenuItem("Flight Sim/Environment/Redraw Generated Textures")]
        static void RedrawAll()
        {
            foreach (string name in new[] { "Ground_Grass", "Ground_Concrete", "Ground_Asphalt", "Metal_Corrugated", "Palette_Props", "Palette_PropsGlow", "Palette_Lamps",
                "Terrain_Fields", "Terrain_Forest", "Terrain_Rock", "Terrain_Snow",
                "Ground_Concrete_Normal", "Ground_Asphalt_Normal", "Metal_Corrugated_Normal", "Ground_Patches" })
                Draw(name);
            Debug.Log("[Environment] Textures redrawn.");
        }

        public static Texture2D Get(string name)
        {
            string path = FolderOf(name) + "/" + name + ".png";
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            return existing != null ? existing : Draw(name);
        }

        static Texture2D Draw(string name)
        {
            string path = FolderOf(name) + "/" + name + ".png";
            AirportLayoutBuilder.EnsureFolder(FolderOf(name));

            bool palette = name.StartsWith("Palette"), normal = name.EndsWith("_Normal");
            int size = palette ? 16 : name == "Terrain_Fields" ? 1024 : 512;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    pixels[y * size + x] = normal ? Bump(name, x, y, size) : Pixel(name, x, y, size);
            tex.SetPixels(pixels);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);

            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (normal) importer.textureType = TextureImporterType.NormalMap;
            if (name == "Ground_Patches") importer.sRGBTexture = false;   // 0.5 means unchanged
            importer.maxTextureSize = size < 32 ? 32 : size;
            importer.wrapMode = palette ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            importer.filterMode = palette ? FilterMode.Point : FilterMode.Trilinear;
            importer.mipmapEnabled = !palette;
            if (!palette && !normal) importer.alphaSource = TextureImporterAlphaSource.None;
            importer.anisoLevel = palette ? 0 : 4;
            if (palette) importer.textureCompression = TextureImporterCompression.Uncompressed;
            else importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings
                { name = "Android", overridden = true, maxTextureSize = size, format = TextureImporterFormat.ASTC_6x6 });
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Color Pixel(string name, int x, int y, int size)
        {
            float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
            switch (name)
            {
                case "Ground_Grass":
                    float g = Fbm(u, v, 4, 5, 1), tint = Fbm(u, v, 3, 3, 9) - 0.5f;
                    float l = 0.86f + 0.24f * g;
                    return new Color(l * (1f + tint * 0.2f), l, l * (1f - tint * 0.1f), 1f);
                case "Ground_Concrete":
                    float c = 0.8f + 0.22f * Fbm(u, v, 4, 6, 2);
                    // Joints every 5 m (two slabs per tile), each slab a slightly different shade.
                    float ju = Mathf.Abs(Mathf.Repeat(u * 2f, 1f) - 0.5f), jv = Mathf.Abs(Mathf.Repeat(v * 2f, 1f) - 0.5f);
                    c *= 1f + 0.05f * (Hash((int)(u * 2f), (int)(v * 2f), 5) - 0.5f);
                    if (ju > 0.493f || jv > 0.493f) c *= 0.62f;
                    return Grey(c);
                case "Ground_Asphalt":
                    return Grey(0.72f + 0.35f * Fbm(u, v, 8, 6, 3));
                case "Ground_Patches":
                    return Grey(0.5f + 0.95f * (Fbm(u, v, 3, 6, 51) - 0.5f));
                case "Metal_Corrugated":   // 2 m tile, ribs every 0.25 m, panel seam every 2 m
                    float rib = Mathf.Sin(u * Mathf.PI * 2f * 8f);
                    float s = 0.88f + 0.1f * rib + 0.05f * (Fbm(u, v, 4, 4, 4) - 0.5f);
                    return Grey(v < 0.006f ? s * 0.75f : s);
                case "Terrain_Fields": return Field(x, y, u, v);
                case "Terrain_Forest":
                    float canopy = Fbm(u, v, 48, 3, 21), patch = Fbm(u, v, 4, 3, 22);
                    return Shade(new Color(0.17f, 0.25f, 0.12f), 0.55f + 0.75f * canopy + 0.25f * (patch - 0.5f));
                case "Terrain_Rock":
                    float strata = Fbm(u, v, 5, 6, 31), grain = Fbm(u, v, 40, 3, 32);
                    return Shade(new Color(0.41f, 0.38f, 0.34f), 0.6f + 0.6f * strata + 0.25f * (grain - 0.5f));
                case "Terrain_Snow": return Shade(new Color(0.9f, 0.93f, 0.97f), 0.9f + 0.12f * Fbm(u, v, 6, 5, 41));
                case "Palette_Props": return Props[CellIndex(u, v)];
                case "Palette_PropsGlow": return CellIndex(u, v) == MeshKit.Glass ? new Color(1f, 0.78f, 0.45f) : Color.black;   // lit windows
                case "Palette_Lamps": return Lamps[Mathf.Min(CellIndex(u, v), Lamps.Length - 1)];
                default: throw new ArgumentException("Unknown texture " + name);
            }
        }

        // ---------- Normal maps: the slope of a height in metres ----------

        static Color Bump(string name, int x, int y, int size)
        {
            float step = 1f / size, u = (x + 0.5f) * step, v = (y + 0.5f) * step;
            float metres = name == "Ground_Concrete_Normal" ? 10f : name == "Ground_Asphalt_Normal" ? 8f : 2f;   // size of one tile
            float dx = Height(name, Mathf.Repeat(u + step, 1f), v) - Height(name, Mathf.Repeat(u - step, 1f), v);
            float dy = Height(name, u, Mathf.Repeat(v + step, 1f)) - Height(name, u, Mathf.Repeat(v - step, 1f));
            float run = 2f * step * metres;
            Vector3 n = new Vector3(-dx / run, -dy / run, 1f).normalized;
            return new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
        }

        static float Height(string name, float u, float v)
        {
            switch (name)
            {
                case "Ground_Concrete_Normal":   // same joints as the colour texture, rounded and 1.5 cm deep, in slightly uneven slabs
                    float ju = Mathf.Abs(Mathf.Repeat(u * 2f, 1f) - 0.5f), jv = Mathf.Abs(Mathf.Repeat(v * 2f, 1f) - 0.5f);
                    float joint = Mathf.InverseLerp(0.488f, 0.497f, Mathf.Max(ju, jv));
                    return 0.05f * Fbm(u, v, 6, 3, 2) + 0.006f * Fbm(u, v, 96, 2, 6) - 0.015f * Mathf.SmoothStep(0f, 1f, joint);
                case "Ground_Asphalt_Normal": return 0.05f * Fbm(u, v, 8, 3, 3) + 0.012f * Fbm(u, v, 128, 2, 7);
                case "Metal_Corrugated_Normal":   // ribs every 0.25 m, 2.4 cm deep; panel seam every 2 m
                    return 0.012f * Mathf.Sin(u * Mathf.PI * 2f * 8f) - (v < 0.008f ? 0.006f : 0f);
                default: throw new ArgumentException("Unknown texture " + name);
            }
        }

        // ---------- Farmland: the tile is split into rectangular fields with hedges between them ----------

        const int FieldPixels = 1024;
        static int[] fieldOf;      // field index per pixel, -1 on a hedge
        static readonly Color[] Crops =
        {
            new Color(0.3f, 0.4f, 0.18f), new Color(0.36f, 0.45f, 0.2f), new Color(0.27f, 0.36f, 0.17f), new Color(0.42f, 0.46f, 0.23f),
            new Color(0.55f, 0.5f, 0.28f), new Color(0.5f, 0.42f, 0.25f), new Color(0.38f, 0.31f, 0.21f), new Color(0.33f, 0.42f, 0.2f)
        };

        static Color Field(int x, int y, float u, float v)
        {
            if (fieldOf == null)
            {
                fieldOf = new int[FieldPixels * FieldPixels];
                int count = 0;
                Split(0, 0, FieldPixels, FieldPixels, new System.Random(7), ref count);
            }
            int field = fieldOf[y * FieldPixels + x];
            float noise = 0.85f + 0.3f * Fbm(u, v, 24, 4, 11);
            if (field < 0) return Shade(new Color(0.17f, 0.24f, 0.12f), noise);
            // Faint crop rows, along or across the field.
            float rows = 1f + 0.05f * Mathf.Sin((Hash(field, 3, 12) > 0.5f ? x : y) * 1.3f);
            Color crop = Color.Lerp(Crops[(int)(Hash(field, 1, 12) * 0.999f * Crops.Length)], new Color(0.36f, 0.4f, 0.23f), 0.35f);
            return Shade(crop, noise * rows * (0.92f + 0.16f * Hash(field, 2, 12)));
        }

        static void Split(int x, int y, int w, int h, System.Random random, ref int count)
        {
            bool wide = w > h;
            int length = wide ? w : h;
            if (length > 190 || (length > 95 && random.NextDouble() < 0.6))
            {
                int cut = (int)(length * (0.35 + 0.3 * random.NextDouble()));
                if (wide) { Split(x, y, cut, h, random, ref count); Split(x + cut, y, w - cut, h, random, ref count); }
                else { Split(x, y, w, cut, random, ref count); Split(x, y + cut, w, h - cut, random, ref count); }
                return;
            }
            int id = count++;
            for (int j = y; j < y + h; j++)
                for (int i = x; i < x + w; i++)
                    fieldOf[j * FieldPixels + i] = i < x + 2 || j < y + 2 ? -1 : id;
        }

        static Color Shade(Color c, float l) => new Color(c.r * l, c.g * l, c.b * l, 1f);

        static int CellIndex(float u, float v) =>
            (int)(v * MeshKit.PaletteColumns) * MeshKit.PaletteColumns + (int)(u * MeshKit.PaletteColumns);

        // Order matches the MeshKit surface constants. Alpha is smoothness.
        static readonly Color[] Props =
        {
            C(0.86f, 0.87f, 0.86f, 0.25f), C(0.66f, 0.68f, 0.69f, 0.25f), C(0.44f, 0.46f, 0.48f, 0.25f), C(0.2f, 0.21f, 0.23f, 0.25f),
            C(0.06f, 0.06f, 0.07f, 0.2f), C(0.13f, 0.27f, 0.47f, 0.35f), C(0.68f, 0.12f, 0.09f, 0.35f), C(0.93f, 0.7f, 0.08f, 0.3f),
            C(0.93f, 0.38f, 0.07f, 0.25f), C(0.32f, 0.36f, 0.24f, 0.2f), C(0.1f, 0.17f, 0.22f, 0.92f), C(0.29f, 0.3f, 0.32f, 0.05f),
            C(0.17f, 0.29f, 0.14f, 0f), C(0.12f, 0.22f, 0.11f, 0f), C(0.27f, 0.2f, 0.14f, 0f), C(0.52f, 0.52f, 0.5f, 0.15f)
        };
        static readonly Color[] Lamps = { C(1f, 0.95f, 0.82f, 1f), C(0.12f, 0.3f, 1f, 1f), C(0.1f, 0.95f, 0.35f, 1f), C(1f, 0.1f, 0.06f, 1f) };

        static Color C(float r, float g, float b, float a) => new Color(r, g, b, a);
        static Color Grey(float l) => new Color(l, l, l, 1f);

        // ---------- Tileable value noise ----------

        static float Fbm(float u, float v, int cells, int octaves, int seed)
        {
            float sum = 0f, amplitude = 0.5f, total = 0f;
            for (int i = 0; i < octaves; i++, cells *= 2, amplitude *= 0.6f)
            {
                sum += Noise(u * cells, v * cells, cells, seed + i * 17) * amplitude;
                total += amplitude;
            }
            return sum / total;
        }

        static float Noise(float x, float y, int period, int seed)
        {
            int x0 = (int)x, y0 = (int)y;
            float fx = Mathf.SmoothStep(0f, 1f, x - x0), fy = Mathf.SmoothStep(0f, 1f, y - y0);
            int x1 = (x0 + 1) % period, y1 = (y0 + 1) % period;
            return Mathf.Lerp(Mathf.Lerp(Hash(x0, y0, seed), Hash(x1, y0, seed), fx),
                              Mathf.Lerp(Hash(x0, y1, seed), Hash(x1, y1, seed), fx), fy);
        }

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffff) / 65535f;
            }
        }
    }
}
