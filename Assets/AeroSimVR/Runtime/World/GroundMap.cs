using UnityEngine;

namespace AeroSimVR.World
{
    /// <summary>Ground height from whatever Unity terrains are loaded, for the terrain map and the outside camera.</summary>
    public static class GroundMap
    {
        static Terrain[] tiles = System.Array.Empty<Terrain>(); static float next = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => next = -1f;

        /// <summary>Asking Unity for the terrains makes garbage, so it is done once a second.</summary>
        static void Refresh()
        {
            if (Application.isPlaying && Time.unscaledTime < next) return;
            next = Time.unscaledTime + 1f; tiles = Terrain.activeTerrains;
        }

        public static bool Any { get { Refresh(); return tiles.Length > 0; } }

        /// <summary>World height of the terrain at x, z; false beside all terrains.</summary>
        public static bool TryHeight(float x, float z, out float height)
        {
            Refresh();
            foreach (var t in tiles)
            {
                if (t == null || t.terrainData == null) continue;
                Vector3 o = t.transform.position, s = t.terrainData.size;
                if (x < o.x || z < o.z || x > o.x + s.x || z > o.z + s.z) continue;
                height = o.y + t.terrainData.GetInterpolatedHeight((x - o.x) / s.x, (z - o.z) / s.z); return true;
            }
            height = 0f; return false;
        }
    }
}
