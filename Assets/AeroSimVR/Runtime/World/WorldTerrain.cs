using UnityEngine;

namespace AeroSimVR.World
{
    /// <summary>
    /// The baked landscape of the scene: height queries for AI pilots, missiles and gun rounds, and the canyon route
    /// used by the missions. Scenes without it behave as flat ground at sea level.
    /// </summary>
    public sealed class WorldTerrain : MonoBehaviour
    {
        public TerrainData heights;
        [Tooltip("World position of the height field's corner.")]
        public Vector3 origin;
        [Tooltip("Centre line of the canyon floor, from the entrance to the lake.")]
        public Vector3[] canyonRoute = System.Array.Empty<Vector3>();
        public Vector3 lakeCentre;
        [Tooltip("Nothing is lower than this: the water of a landscape whose sea bed is part of the height field.")]
        public float lowest = -100000f;
        [Tooltip("Dry ground at the height of the sea (true x and z), so the map does not show it as water.")]
        public Rect dry;
        public bool IsDry(float x, float z) => dry.Contains(new Vector2(x + WorldOrigin.Offset.x, z + WorldOrigin.Offset.z));

        public static WorldTerrain Current { get; private set; }
        void OnEnable() { Current = this; WorldOrigin.Shifted += OnShift; }
        void OnDisable() { if (Current == this) Current = null; WorldOrigin.Shifted -= OnShift; }
        void OnShift(Vector3 by) { origin += by; lakeCentre += by; for (int i = 0; i < canyonRoute.Length; i++) canyonRoute[i] += by; }

        /// <summary>Where a line of sight meets the ground; false if it does not within this distance.</summary>
        public static bool Ray(Vector3 from, Vector3 dir, float reach, out Vector3 hit)
        {
            hit = from; dir.Normalize(); float a = 0f; if (HeightAt(from) >= from.y) return false;
            while (a < reach)
            {
                Vector3 p = from + dir * a; float b = Mathf.Min(reach, a + Mathf.Clamp((p.y - HeightAt(p)) * 0.5f, 15f, 120f)); Vector3 q = from + dir * b;
                if (HeightAt(q) < q.y) { a = b; continue; }
                for (int i = 0; i < 12; i++) { float m = (a + b) * 0.5f; q = from + dir * m; if (HeightAt(q) < q.y) a = m; else b = m; }
                hit = from + dir * b; hit.y = HeightAt(hit); return true;
            }
            return false;
        }

        public static float HeightAt(Vector3 p) => Current != null ? Current.Height(p.x, p.z) : 0f;

        public float Height(float x, float z)
        {
            if (heights == null) return 0f;
            Vector3 s = heights.size;
            return Mathf.Max(lowest, origin.y + heights.GetInterpolatedHeight((x - origin.x) / s.x, (z - origin.z) / s.z));
        }

        /// <summary>Highest ground along a straight look-ahead path.</summary>
        public static float HighestAhead(Vector3 p, Vector3 velocity, float seconds, int samples = 5)
        {
            float h = float.MinValue;
            for (int i = 0; i <= samples; i++) h = Mathf.Max(h, HeightAt(p + velocity * (seconds * i / samples)));
            return h;
        }

        /// <summary>True if the straight line between two points is not blocked by terrain.</summary>
        public static bool LineOfSight(Vector3 a, Vector3 b)
        {
            if (Current == null) return true;
            float d = Vector3.Distance(a, b);
            int n = Mathf.Clamp(Mathf.CeilToInt(d / 90f), 2, 160);
            for (int i = 1; i < n; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, i / (float)n);
                if (HeightAt(p) > p.y + 2f) return false;
            }
            return true;
        }
    }
}
