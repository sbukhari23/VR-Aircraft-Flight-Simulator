using System.Collections.Generic;
using AeroSimVR.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace FlightSim.Environments
{
    /// <summary>
    /// Draws the tree clumps stored in a Unity Terrain with GPU instancing, one draw call per 2 km cell near the camera.
    /// Unity's own terrain trees are switched off: in URP they cost one draw call each (about 18,000 in this world).
    /// Cells outside the view are culled by the engine through their bounds.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(Terrain))]
    public sealed class WoodlandRenderer : MonoBehaviour
    {
        const int MaxPerCall = 511;   // safe for instancing buffers on mobile GPUs

        public Mesh clump;
        [Tooltip("Needs GPU instancing enabled.")]
        public Material material;
        [Tooltip("Woods are drawn out to this distance; beyond it the ground texture alone shows the forest.")]
        [Min(500f)] public float distance = 14000f;
        [Min(500f)] public float cellSize = 2500f;

        struct Batch { public Matrix4x4[] matrices; public Bounds bounds; }
        readonly List<Batch> batches = new List<Batch>();


        void OnEnable()
        {
            GetComponent<Terrain>().drawTreesAndFoliage = false;
            Rebuild();
            RenderPipelineManager.beginCameraRendering += Draw;
            WorldOrigin.Shifted += OnShift;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Draw;
            WorldOrigin.Shifted -= OnShift;
        }

        // The world has been moved back towards zero: the trees go with it.
        void OnShift(Vector3 by)
        {
            for (int b = 0; b < batches.Count; b++)
            {
                Batch batch = batches[b];
                for (int i = 0; i < batch.matrices.Length; i++)
                {
                    batch.matrices[i].m03 += by.x; batch.matrices[i].m13 += by.y; batch.matrices[i].m23 += by.z;
                }
                batch.bounds.center += by;
                batches[b] = batch;
            }
        }

        /// <summary>Groups the terrain's tree instances into cells. Call after changing the trees.</summary>
        public void Rebuild()
        {
            batches.Clear();
            TerrainData data = GetComponent<Terrain>().terrainData;
            if (data == null || clump == null) return;

            var cells = new Dictionary<Vector2Int, List<Matrix4x4>>();
            Vector3 origin = transform.position, size = data.size;
            foreach (TreeInstance tree in data.treeInstances)
            {
                Vector3 p = origin + Vector3.Scale(tree.position, size);
                var key = new Vector2Int(Mathf.FloorToInt(p.x / cellSize), Mathf.FloorToInt(p.z / cellSize));
                if (!cells.TryGetValue(key, out List<Matrix4x4> list)) cells[key] = list = new List<Matrix4x4>();
                list.Add(Matrix4x4.TRS(p, Quaternion.Euler(0f, tree.rotation * Mathf.Rad2Deg, 0f),
                    new Vector3(tree.widthScale, tree.heightScale, tree.widthScale)));
            }

            float reach = clump.bounds.extents.magnitude * 3f;   // covers rotation and scale
            foreach (List<Matrix4x4> list in cells.Values)
                for (int start = 0; start < list.Count; start += MaxPerCall)
                {
                    Matrix4x4[] part = list.GetRange(start, Mathf.Min(MaxPerCall, list.Count - start)).ToArray();
                    var bounds = new Bounds(part[0].GetColumn(3), Vector3.zero);
                    foreach (Matrix4x4 m in part) bounds.Encapsulate((Vector3)m.GetColumn(3));
                    bounds.Expand(reach);
                    batches.Add(new Batch { matrices = part, bounds = bounds });
                }
        }

        void Draw(ScriptableRenderContext context, Camera cam)
        {
            if (clump == null || material == null || cam.cameraType == CameraType.Preview) return;
            if (cam.scene.IsValid() && cam.scene != gameObject.scene) return;   // prefab and preview stages
            var parameters = new RenderParams(material)
            {
                camera = cam, layer = gameObject.layer, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false
            };
            Vector3 eye = cam.transform.position;
            foreach (Batch batch in batches)
            {
                if (batch.bounds.SqrDistance(eye) > distance * distance) continue;
                parameters.worldBounds = batch.bounds;
                Graphics.RenderMeshInstanced(parameters, clump, 0, batch.matrices);
            }
        }
    }
}
