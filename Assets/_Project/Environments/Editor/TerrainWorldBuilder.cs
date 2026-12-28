using System.Collections.Generic;
using AeroSimVR.Editor;
using System.Threading.Tasks;
using FlightSim.Environments;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using static FlightSim.EnvironmentTools.AirportLayoutBuilder;

namespace FlightSim.EnvironmentTools
{
    /// <summary>
    /// Builds the cruise world (Task 2.1) in the Terrain scene under Environment_Terrain/World: a 100 km Unity Terrain
    /// (built-in LOD, one draw pass), sea at y = 0, towns, woodland and a copy of the airport at the same coordinates as in
    /// the Airport scene, so a jet keeps its bearings when the scenes swap. The shape comes from IslandShape.
    /// Rebuilding replaces everything under World. Does not save the scene.
    /// </summary>
    public static class TerrainWorldBuilder
    {
        const string ScenePath = "Assets/_Project/Scenes/Terrain.unity";
        const string Folder = "Assets/_Project/Environments/Terrain";
        const string RootName = "Environment_Terrain", WorldName = "World";

        const float Size = 100000f, Bottom = -200f, Range = 3200f;
        const int HeightRes = 2049, SplatRes = 1024;
        const float SeaSize = 400000f;
        /// <summary>The sea has a hole here (all dry land), because the airport plain is a few centimetres below y = 0.</summary>
        static readonly Rect SeaHole = Rect.MinMaxRect(-4200f, -4000f, 4600f, 7200f);

        [MenuItem("Flight Sim/Environment/Rebuild Terrain World")]
        public static void Build()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                Debug.LogError("[Terrain] Open " + ScenePath + " first.");
                return;
            }
            int ground = LayerMask.NameToLayer(GroundLayer);
            if (ground < 0) { Debug.LogError("[Terrain] The Ground layer is missing."); return; }
            foreach (string f in new[] { "/Data", "/Materials", "/Meshes", "/Prefabs" }) EnsureFolder(Folder + f);
            var clock = System.Diagnostics.Stopwatch.StartNew();

            Transform root = null;
            foreach (GameObject go in scene.GetRootGameObjects())
            {
                if (go.name == RootName) root = go.transform;
                // The player arrives with the Cockpit scene, so this scene must not have its own camera.
                else if (go.name == "Main Camera") Object.DestroyImmediate(go);
            }
            if (root == null) root = new GameObject(RootName).transform;
            Transform old = root.Find(WorldName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            Transform world = Child(root, WorldName);

            TerrainData data = Land(world, ground);
            Sea(world);
            Airport(world, ground);
            Towns(world, data);
            LightingBuilder.SetUp();   // sun, sky and the fog that hides the edge of the world

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"[Terrain] World rebuilt in {clock.Elapsed.TotalSeconds:0} s: {data.treeInstanceCount} tree clumps.");
        }

        // ---------- Land ----------

        static TerrainData Land(Transform parent, int layer)
        {
            var heights = new float[HeightRes, HeightRes];
            Parallel.For(0, HeightRes, j =>
            {
                for (int i = 0; i < HeightRes; i++)
                    heights[j, i] = Mathf.Clamp01((IslandShape.Height(World(i, HeightRes), World(j, HeightRes)) - Bottom) / Range);
            });

            string path = Folder + "/Data/IslandTerrain.asset";
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
            if (data == null)
            {
                data = new TerrainData();
                AssetDatabase.CreateAsset(data, path);
            }
            data.heightmapResolution = HeightRes;
            data.alphamapResolution = SplatRes;
            data.baseMapResolution = 1024;
            data.SetDetailResolution(32, 32);
            data.size = new Vector3(Size, Range, Size);
            data.SetHeights(0, 0, heights);
            data.terrainLayers = new[]
            {
                Layer("Terrain_Fields", 2600f), Layer("Terrain_Forest", 420f), Layer("Terrain_Rock", 1100f), Layer("Terrain_Snow", 700f)
            };
            float[,,] splat = Paint(heights);
            data.SetAlphamaps(0, 0, splat);
            data.treeInstances = new TreeInstance[0];
            data.treePrototypes = new[] { new TreePrototype { prefab = TreeClump() } };
            data.RefreshPrototypes();
            data.SetTreeInstances(Woods(heights), true);
            EditorUtility.SetDirty(data);

            GameObject go = Terrain.CreateTerrainGameObject(data);
            go.name = "Island";
            go.layer = layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(-Size * 0.5f, Bottom, -Size * 0.5f);
            GameObjectUtility.SetStaticEditorFlags(go, 0);

            var terrain = go.GetComponent<Terrain>();
            terrain.materialTemplate = TerrainMaterial();
            terrain.drawInstanced = true;
            terrain.heightmapPixelError = 8f;           // LOD: higher is coarser and faster
            terrain.basemapDistance = 20000f;          // beyond this a single low-resolution texture is used
            terrain.drawTreesAndFoliage = false;       // WoodlandRenderer draws them, instanced
            terrain.shadowCastingMode = ShadowCastingMode.Off;
            terrain.reflectionProbeUsage = ReflectionProbeUsage.Off;
            terrain.allowAutoConnect = false;

            GameObject clump = data.treePrototypes[0].prefab;
            var woods = go.AddComponent<WoodlandRenderer>();
            woods.clump = clump.GetComponent<MeshFilter>().sharedMesh;
            woods.material = clump.GetComponent<MeshRenderer>().sharedMaterial;
            woods.Rebuild();

            // Height of the ground for weapons, computer-flown jets and the map displays.
            var world = go.AddComponent<AeroSimVR.World.WorldTerrain>();
            world.heights = data; world.origin = go.transform.position; world.lowest = 0f; world.dry = SeaHole;
            world.canyonRoute = System.Array.ConvertAll(IslandShape.Fjord, p => new Vector3(p.x, 0f, p.y)); world.lakeCentre = world.canyonRoute[0];
            return data;
        }

        static float World(int index, int resolution) => index * Size / (resolution - 1) - Size * 0.5f;

        static float Metres(float[,] heights, int i, int j) => heights[j, i] * Range + Bottom;

        /// <summary>Weights of fields, forest, rock and snow from height, slope and noise.</summary>
        static float[,,] Paint(float[,] heights)
        {
            var w = new float[SplatRes, SplatRes, 4];
            const int step = (HeightRes - 1) / SplatRes;
            Parallel.For(0, SplatRes, j =>
            {
                for (int i = 0; i < SplatRes; i++)
                {
                    int hi = i * step + step / 2, hj = j * step + step / 2;
                    float x = World(hi, HeightRes), z = World(hj, HeightRes), h = Metres(heights, hi, hj);
                    float slope = Slope(heights, hi, hj);
                    float ragged = (IslandShape.Fbm(x, z, 900f, 3, 91f) - 0.5f) * 400f;
                    float rock = Mathf.Max(IslandShape.Smooth(0.32f, 0.55f, slope), IslandShape.Smooth(1000f, 1350f, h + ragged),
                                           1f - IslandShape.Smooth(1f, 7f, h));
                    // The airport plain is slightly below sea level but it is grass, not beach.
                    if (h < 7f && SeaHole.Contains(new Vector2(x, z))) rock = 0f;
                    float snow = IslandShape.Smooth(1450f, 1750f, h + ragged) * (1f - IslandShape.Smooth(0.75f, 1.1f, slope));
                    float forest = Forest(x, z, h, slope);
                    float left = 1f - snow;
                    w[j, i, 3] = snow;
                    w[j, i, 2] = left * rock; left *= 1f - rock;
                    w[j, i, 1] = left * forest;
                    w[j, i, 0] = left * (1f - forest);
                }
            });
            return w;
        }

        static float Forest(float x, float z, float h, float slope)
        {
            float hills = IslandShape.Smooth(0.09f, 0.2f, slope);   // too steep to farm
            return Mathf.Max(IslandShape.Woodland(x, z), hills) * IslandShape.Smooth(6f, 20f, h) * (1f - IslandShape.Smooth(900f, 1250f, h));
        }

        static float Slope(float[,] heights, int i, int j)
        {
            int i0 = Mathf.Max(i - 1, 0), i1 = Mathf.Min(i + 1, HeightRes - 1), j0 = Mathf.Max(j - 1, 0), j1 = Mathf.Min(j + 1, HeightRes - 1);
            const float cell = Size / (HeightRes - 1);
            float dx = (Metres(heights, i1, j) - Metres(heights, i0, j)) / ((i1 - i0) * cell);
            float dz = (Metres(heights, i, j1) - Metres(heights, i, j0)) / ((j1 - j0) * cell);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        static TerrainLayer Layer(string texture, float tile)
        {
            string path = Folder + "/Data/" + texture + ".terrainlayer";
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (layer == null)
            {
                layer = new TerrainLayer();
                AssetDatabase.CreateAsset(layer, path);
            }
            layer.diffuseTexture = AirportTextures.Get(texture);
            layer.tileSize = new Vector2(tile, tile);
            layer.metallic = 0f;
            layer.smoothness = 0f;
            layer.smoothnessSource = TerrainLayerSmoothnessSource.Constant;   // else the picture's alpha (1) makes the land a mirror
            EditorUtility.SetDirty(layer);
            return layer;
        }

        static Material TerrainMaterial()
        {
            string path = Folder + "/Materials/Terrain_Land.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            m = new Material(Shader.Find("Flight Sim/Far Land")) { enableInstancing = true };
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        // ---------- Woodland (speed cue when flying low) ----------

        static TreeInstance[] Woods(float[,] heights)
        {
            var random = new System.Random(5);
            var trees = new List<TreeInstance>();
            for (int n = 0; n < 420000; n++)
            {
                float u = (float)random.NextDouble(), v = (float)random.NextDouble(), pick = (float)random.NextDouble();
                float scale = 0.8f + 0.5f * (float)random.NextDouble(), turn = (float)random.NextDouble() * Mathf.PI * 2f;
                int i = Mathf.RoundToInt(u * (HeightRes - 1)), j = Mathf.RoundToInt(v * (HeightRes - 1));
                float h = Metres(heights, i, j);
                if (h < 8f) continue;
                float slope = Slope(heights, i, j);
                if (slope > 0.45f || Forest(u * Size - Size * 0.5f, v * Size - Size * 0.5f, h, slope) < 0.3f + 0.6f * pick) continue;
                trees.Add(new TreeInstance
                {
                    position = new Vector3(u, 0f, v), prototypeIndex = 0, widthScale = scale, heightScale = scale, rotation = turn,
                    color = Color.white, lightmapColor = Color.white
                });
            }
            return trees.ToArray();
        }

        /// <summary>Seven conifers about 60 m across, rooted deep enough for slopes. Drawn as one instance by WoodlandRenderer.</summary>
        static GameObject TreeClump()
        {
            var kit = new MeshKit();
            var random = new System.Random(3);
            for (int i = 0; i < 7; i++)
            {
                float a = i * 0.9f * Mathf.PI, d = i == 0 ? 0f : 14f + 16f * (float)random.NextDouble(), h = 15f + 9f * (float)random.NextDouble();
                var at = new Vector3(Mathf.Cos(a) * d, 0f, Mathf.Sin(a) * d);
                kit.Cylinder(at + Vector3.down * 9f, at + Vector3.up * h, h * 0.42f, 0f, 5, i % 2 == 0 ? MeshKit.Leaf : MeshKit.LeafDark, false);
            }
            Material material = PropsMaterial("Terrain_Trees");
            GameObject temp = MeshObject("TreeClump", kit, material);
            var renderer = temp.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            // Unity asks for its legacy tree shader on tree prefabs without a LODGroup.
            var lod = temp.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(0.001f, new Renderer[] { renderer }) });
            lod.RecalculateBounds();
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(temp, Folder + "/Prefabs/TreeClump.prefab");
            Object.DestroyImmediate(temp);
            return prefab;
        }

        // ---------- Sea ----------

        static void Sea(Transform parent)
        {
            string path = Folder + "/Materials/Terrain_Sea.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Flight Sim/Far Lit"));
                material.SetColor("_BaseColor", new Color(0.05f, 0.17f, 0.26f));
                material.SetFloat("_Smoothness", 0.75f);
                AssetDatabase.CreateAsset(material, path);
            }
            Transform sea = Child(parent, "Sea");
            const float e = SeaSize * 0.5f;
            Water(sea, "Sea_West", -e, SeaHole.xMin, -e, e);
            Water(sea, "Sea_East", SeaHole.xMax, e, -e, e);
            Water(sea, "Sea_South", SeaHole.xMin, SeaHole.xMax, -e, SeaHole.yMin);
            Water(sea, "Sea_North", SeaHole.xMin, SeaHole.xMax, SeaHole.yMax, e);
            var go = MeshObject("SeaSurface", Visible(e), material);
            go.layer = LayerMask.NameToLayer("Water"); go.transform.SetParent(sea, false);
            go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>
        /// The water that can be seen: only cells with ground near or below sea level, and their neighbours. Water under dry
        /// land would shine through it far away, where a 24-bit depth buffer cannot tell the two apart.
        /// </summary>
        static MeshKit Visible(float e)
        {
            const float cell = 500f, half = Size * 0.5f; const int n = (int)(Size / cell);
            var wet = new bool[n, n];
            Parallel.For(0, n, j =>
            {
                for (int i = 0; i < n; i++)
                    for (int k = 0; k < 81 && !wet[i, j]; k++)
                        wet[i, j] = IslandShape.Height((i - 0.25f + k % 9 * 0.1875f) * cell - half, (j - 0.25f + k / 9 * 0.1875f) * cell - half) < 1f;
            });
            var plain = Rect.MinMaxRect(SeaHole.xMin - cell, SeaHole.yMin - cell, SeaHole.xMax, SeaHole.yMax);
            var kit = new MeshKit(); var used = new bool[n, n];
            bool Free(int i, int j) => wet[i, j] && !used[i, j] && !plain.Contains(new Vector2(i * cell - half, j * cell - half));
            void Sheet(float x0, float x1, float z0, float z1) =>
                kit.Quad(new Vector3(x0, 0, z0), new Vector3(x0, 0, z1), new Vector3(x1, 0, z1), new Vector3(x1, 0, z0), Vector3.up, MeshKit.Metres);
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    if (!Free(i, j)) continue;
                    int w = 1, d = 1; while (i + w < n && Free(i + w, j)) w++;
                    for (bool more = true; more && j + d < n;) { for (int k = 0; k < w && more; k++) more = Free(i + k, j + d); if (more) d++; }
                    for (int a = 0; a < w; a++) for (int b = 0; b < d; b++) used[i + a, j + b] = true;
                    Sheet(i * cell - half, (i + w) * cell - half, j * cell - half, (j + d) * cell - half);
                }
            Sheet(-e, -half, -e, e); Sheet(half, e, -e, e); Sheet(-half, half, -e, -half); Sheet(-half, half, half, e);
            return kit;
        }

        /// <summary>Only the collider, so a crash into the sea registers.</summary>
        static void Water(Transform parent, string name, float x0, float x1, float z0, float z1)
        {
            var go = new GameObject(name) { layer = LayerMask.NameToLayer("Water") };
            go.transform.SetParent(parent, false);
            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3((x0 + x1) * 0.5f, -5f, (z0 + z1) * 0.5f);
            box.size = new Vector3(x1 - x0, 10f, z1 - z0);
        }

        // ---------- Airport, seen from the air ----------

        /// <summary>Reuses the Airport scene's pavement, lamps and main buildings at the same coordinates (no signs or vehicles).</summary>
        static void Airport(Transform parent, int layer)
        {
            Transform airport = Child(parent, "Airport_Distant");
            string source = AirportLayoutBuilder.Folder;
            (string mesh, string material)[] parts =
            {
                ("Ground_Apron", "Airport_Concrete"), ("Ground_Runway", "Airport_Asphalt"), ("Ground_Taxiway_A", "Airport_Asphalt"),
                ("Ground_Taxiway_Parallel", "Airport_Asphalt"), ("Ground_Taxiway_B", "Airport_Asphalt"), ("Ground_Taxiway_C", "Airport_Asphalt"),
                ("Markings_White", "Airport_PaintWhite"), ("Markings_Yellow", "Airport_PaintYellow"),
                ("Trees_East", "Airport_Props"), ("Trees_EastFar", "Airport_Props"), ("Trees_South", "Airport_Props"), ("Trees_West", "Airport_Props"), ("Trees_NorthWest", "Airport_Props")
            };
            foreach (var part in parts)
            {
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(source + "/Meshes/" + part.mesh + ".asset");
                var material = AssetDatabase.LoadAssetAtPath<Material>(source + "/Materials/" + part.material + ".mat");
                if (mesh == null || material == null) { Debug.LogError("[Terrain] Build the airport first: missing " + part.mesh); continue; }
                var go = new GameObject(part.mesh, typeof(MeshFilter), typeof(MeshRenderer)) { layer = layer };
                go.transform.SetParent(airport, false);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                if (part.mesh.StartsWith("Markings")) go.transform.localPosition = new Vector3(0f, 0.03f, 0f);
                else if (part.mesh.StartsWith("Ground"))
                {
                    var box = go.AddComponent<BoxCollider>();
                    box.center = mesh.bounds.center;
                    box.size = mesh.bounds.size;
                }
            }
            // Mown grass around the airport, at the same height as in the Airport scene, instead of crop fields.
            var field = new MeshKit();
            // Only where there is no pavement: a few centimetres of difference in height flicker when seen from far away.
            Lawn(field, Rect.MinMaxRect(-600f, -700f, 800f, 3900f), -0.05f, new[]
            {
                Rect.MinMaxRect(-ApronHalfWidth, -ApronHalfDepth, ApronHalfWidth, ApronHalfDepth), Rect.MinMaxRect(RunwayWest, RunwayStart, RunwayX + RunwayWidth * 0.5f, RunwayEnd),
                Rect.MinMaxRect(ApronHalfWidth, TaxiAZ - TaxiHalf, RunwayWest, TaxiAZ + TaxiHalf), Rect.MinMaxRect(ParallelX - TaxiHalf, TaxiAZ + TaxiHalf, ParallelX + TaxiHalf, TaxiCZ - TaxiHalf),
                Rect.MinMaxRect(ParallelX + TaxiHalf, TaxiBZ - TaxiHalf, RunwayWest, TaxiBZ + TaxiHalf), Rect.MinMaxRect(ParallelX - TaxiHalf, TaxiCZ - TaxiHalf, RunwayWest, TaxiCZ + TaxiHalf)
            });
            GameObject grass = MeshObject("Airfield_Grass", field, AssetDatabase.LoadAssetAtPath<Material>(source + "/Materials/Airport_Grass.mat"));
            grass.layer = layer;
            grass.transform.SetParent(airport, false);
            grass.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            var grassBox = grass.AddComponent<BoxCollider>();
            grassBox.center = new Vector3(100f, -0.55f, 1600f);
            grassBox.size = new Vector3(1400f, 1f, 4600f);

            (string prefab, float x, float z, float yaw)[] buildings =
            {
                ("Hangar", -70f, -102f, 0f), ("Hangar", 0f, -102f, 0f), ("Hangar", 70f, -102f, 0f), ("Hangar", 122f, -20f, 270f),
                ("ControlTower", -150f, 55f, 90f), ("OperationsBuilding", -138f, -5f, 90f), ("FireStation", -65f, 118f, 180f), ("Warehouse", 10f, 124f, 180f)
            };
            foreach (var b in buildings)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(source + "/Prefabs/" + b.prefab + ".prefab");
                if (prefab == null) { Debug.LogError("[Terrain] Build the airport first: missing " + b.prefab); continue; }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, airport);
                go.transform.localPosition = new Vector3(b.x, 0f, b.z);
                go.transform.localRotation = Quaternion.Euler(0f, b.yaw, 0f);
            }
            FadeOut(airport.gameObject, 0.012f);

            // The lamps are seen from much farther than the buildings: added after the distance limit.
            var lights = AssetDatabase.LoadAssetAtPath<Mesh>(GameContent.LightMeshPath(AirportDressingBuilder.LightMesh));
            if (lights == null) { Debug.LogError("[Terrain] Run Rebuild Runway Lights and Paint in the Airport scene first."); return; }
            var points = new GameObject("Light Points", typeof(MeshFilter), typeof(MeshRenderer)) { layer = layer };
            points.transform.SetParent(airport, false);
            points.GetComponent<MeshFilter>().sharedMesh = lights;
            var glow = points.GetComponent<MeshRenderer>();
            glow.sharedMaterial = GameContent.LightMaterial();
            glow.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>Grass on a rectangle except on the paved areas: cut along all their edges, which gives a few dozen pieces.</summary>
        static void Lawn(MeshKit kit, Rect all, float y, Rect[] paved)
        {
            var xs = new SortedSet<float> { all.xMin, all.xMax }; var zs = new SortedSet<float> { all.yMin, all.yMax };
            foreach (Rect p in paved) { xs.Add(p.xMin); xs.Add(p.xMax); zs.Add(p.yMin); zs.Add(p.yMax); }
            var x = new List<float>(xs); var z = new List<float>(zs);
            for (int i = 0; i + 1 < x.Count; i++)
                for (int j = 0; j + 1 < z.Count; j++)
                {
                    var middle = new Vector2((x[i] + x[i + 1]) * 0.5f, (z[j] + z[j + 1]) * 0.5f);
                    if (System.Array.Exists(paved, p => p.Contains(middle))) continue;
                    kit.Quad(new Vector3(x[i], y, z[j]), new Vector3(x[i], y, z[j + 1]), new Vector3(x[i + 1], y, z[j + 1]), new Vector3(x[i + 1], y, z[j]), Vector3.up, MeshKit.Metres);
                }
        }

        // ---------- Towns (landmarks for navigation) ----------

        static void Towns(Transform parent, TerrainData data)
        {
            Transform towns = Child(parent, "Towns");
            Material material = PropsMaterial("Terrain_Towns");
            var random = new System.Random(21);
            var centres = new List<Vector2>();
            for (int attempt = 0; attempt < 6000 && centres.Count < 14; attempt++)
            {
                var c = new Vector2(Mathf.Lerp(-36000f, 36000f, (float)random.NextDouble()), Mathf.Lerp(-36000f, 36000f, (float)random.NextDouble()));
                float h = IslandShape.Height(c.x, c.y);
                if (h < 15f || h > 260f || data.GetSteepness(c.x / Size + 0.5f, c.y / Size + 0.5f) > 3f) continue;
                if (Mathf.Abs(c.x - RunwayX) < 2500f && Mathf.Abs(c.y) < 16000f) continue;   // not under the approaches
                if (centres.Exists(o => Vector2.Distance(o, c) < 9000f)) continue;
                centres.Add(c);
            }
            for (int t = 0; t < centres.Count; t++)
            {
                var kit = new MeshKit();
                float turn = (float)random.NextDouble() * 90f;
                int size = 5 + random.Next(4);
                for (int row = -size; row <= size; row++)
                    for (int col = -size; col <= size; col++)
                    {
                        float distance = Mathf.Sqrt(row * row + col * col) / size;
                        if (random.NextDouble() < 0.25 + 0.6 * distance * distance) continue;
                        Vector3 local = Quaternion.Euler(0, turn, 0) * new Vector3(col * 62f + 14f * (float)random.NextDouble(), 0, row * 48f + 10f * (float)random.NextDouble());
                        float x = centres[t].x + local.x, z = centres[t].y + local.z;
                        // Meshes are relative to the town centre at y = 0 to keep vertex precision.
                        float ground = data.GetInterpolatedHeight(x / Size + 0.5f, z / Size + 0.5f) + Bottom;
                        bool tall = distance < 0.35f && random.NextDouble() < 0.45;
                        House(kit, new Vector3(local.x, ground, local.z), turn + (random.Next(2) * 90f), tall, random);
                    }
                GameObject go = MeshObject("Town_" + (t + 1), kit, material);
                go.transform.SetParent(towns, false);
                go.transform.localPosition = new Vector3(centres[t].x, 0f, centres[t].y);
                go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                FadeOut(go, 0.03f);
            }
        }

        static void House(MeshKit k, Vector3 at, float yaw, bool tall, System.Random random)
        {
            Quaternion q = Quaternion.Euler(0f, yaw, 0f);
            float w = 13f + 8f * (float)random.NextDouble(), d = 10f + 4f * (float)random.NextDouble();
            int[] walls = { MeshKit.White, MeshKit.LightGrey, MeshKit.Floor, MeshKit.White }, roofs = { MeshKit.Red, MeshKit.Bark, MeshKit.Grey, MeshKit.Red };
            int wall = walls[random.Next(4)], roof = roofs[random.Next(4)];
            float h = tall ? 18f + 22f * (float)random.NextDouble() : 6f + 2f * (float)random.NextDouble();
            k.Box(at + Vector3.up * (h * 0.5f - 2f), new Vector3(w, h + 4f, d), wall, q);   // 4 m of foundation for slopes
            if (tall) return;
            Vector3 V(float x, float y, float z) => at + q * new Vector3(x, y, z);
            float hw = w * 0.5f + 0.5f, hd = d * 0.5f + 0.5f, ridge = h + 4f;
            foreach (float s in new[] { -1f, 1f })
            {
                k.Quad(V(-hw, h, s * hd), V(hw, h, s * hd), V(hw, ridge, 0), V(-hw, ridge, 0), q * new Vector3(0, 1, s), roof);
                k.Quad(V(s * hw, h, -hd), V(s * hw, h, hd), V(s * hw, ridge, 0), V(s * hw, ridge, 0), q * new Vector3(s, 0, 0), wall);
            }
        }

        // ---------- Helpers ----------

        static GameObject MeshObject(string name, MeshKit kit, Material material)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.GetComponent<MeshFilter>().sharedMesh = kit.Save(Folder + "/Meshes/" + name + ".asset", out _);
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        /// <summary>Stops drawing a group once it covers less than the given fraction of the view height.</summary>
        static void FadeOut(GameObject go, float screenHeight)
        {
            var lod = go.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(screenHeight, go.GetComponentsInChildren<Renderer>()) });
            lod.RecalculateBounds();
        }

        /// <summary>Palette material (same colours as the airport props) with GPU instancing.</summary>
        static Material PropsMaterial(string name)
        {
            string path = Folder + "/Materials/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { enableInstancing = true };
            m.SetTexture("_BaseMap", AirportTextures.Get("Palette_Props"));
            m.SetFloat("_Smoothness", 0.05f);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }
    }
}
