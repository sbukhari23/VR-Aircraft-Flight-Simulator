using UnityEngine;

namespace FlightSim.EnvironmentTools
{
    /// <summary>
    /// Height of the cruise world in metres above sea level at any world x/z: an island about 80 km across with
    /// farmland around the airport, two mountain ranges and sea all round. Pure maths, safe to call from many threads.
    /// </summary>
    static class IslandShape
    {
        /// <summary>Airport plain, a little under y = 0 so the pavement (top at exactly 0) stays on top.</summary>
        public const float PlainHeight = -0.2f;
        static readonly Rect Plain = Rect.MinMaxRect(-1800f, -1600f, 2200f, 4800f);
        const float PlainBlend = 5000f;

        public static float Height(float x, float z)
        {
            // Coastline: a warped ellipse. "inland" is 0 at the shore and grows towards the middle.
            float wx = x + (Fbm(x, z, 15000f, 3, 11f) - 0.5f) * 14000f, wz = z + (Fbm(x, z, 15000f, 3, 47f) - 0.5f) * 14000f;
            float r = Mathf.Sqrt(wx * wx / (44000f * 44000f) + wz * wz / (42000f * 42000f));
            float inland = 0.92f - r + (Fbm(x, z, 9000f, 4, 83f) - 0.5f) * 0.16f;
            float land = Smooth(0f, 0.14f, inland);
            float h = Mathf.Clamp(inland * 700f, -160f, 45f);

            h += land * (Fbm(x, z, 7000f, 4, 5f) * 130f + Fbm(x, z, 1600f, 3, 29f) * 30f);

            // Two ranges, both well away from the runway's take-off and approach paths.
            float range = Mathf.Max(Range(wx, wz, 21000f, -27000f, 31000f, 19000f, 11500f), Range(wx, wz, -31000f, -6000f, -17000f, 31000f, 10500f));
            if (range > 0f)
            {
                float ridge = Ridged(wx, wz, 9000f, 6);
                h += land * range * (180f + 2500f * Mathf.Pow(ridge, 1.6f));
            }

            float dx = Mathf.Max(Plain.xMin - x, x - Plain.xMax, 0f), dz = Mathf.Max(Plain.yMin - z, z - Plain.yMax, 0f);
            float away = Mathf.Sqrt(dx * dx + dz * dz);
            return away >= PlainBlend ? h : Mathf.Lerp(PlainHeight, h, Smooth(0f, PlainBlend, away));
        }

        /// <summary>0..1: how wooded a place is, before height and slope are considered.</summary>
        public static float Woodland(float x, float z)
        {
            float dx = Mathf.Max(Plain.xMin - x, x - Plain.xMax, 0f), dz = Mathf.Max(Plain.yMin - z, z - Plain.yMax, 0f);
            float clear = Smooth(200f, 1500f, Mathf.Sqrt(dx * dx + dz * dz));
            return clear * Smooth(0.5f, 0.57f, Fbm(x, z, 4200f, 5, 61f));
        }

        /// <summary>Strength of a mountain range drawn as a line from a to b, 1 on the line and 0 beyond "width".</summary>
        static float Range(float x, float z, float ax, float az, float bx, float bz, float width)
        {
            float vx = bx - ax, vz = bz - az;
            float t = Mathf.Clamp01(((x - ax) * vx + (z - az) * vz) / (vx * vx + vz * vz));
            float dx = x - ax - vx * t, dz = z - az - vz * t;
            return 1f - Smooth(width * 0.15f, width, Mathf.Sqrt(dx * dx + dz * dz));
        }

        static float Ridged(float x, float z, float size, int octaves)
        {
            float sum = 0f, amplitude = 0.5f, total = 0f, weight = 1f;
            for (int i = 0; i < octaves; i++, size *= 0.5f, amplitude *= 0.5f)
            {
                float n = 1f - Mathf.Abs(Noise(x, z, size, 131f + i * 19f) * 2f - 1f);
                n *= n * weight;
                weight = Mathf.Clamp01(n * 1.8f);   // detail gathers on the ridges, valleys stay smooth
                sum += n * amplitude;
                total += amplitude;
            }
            return sum / total;
        }

        public static float Fbm(float x, float z, float size, int octaves, float seed)
        {
            float sum = 0f, amplitude = 0.5f, total = 0f;
            for (int i = 0; i < octaves; i++, size *= 0.5f, amplitude *= 0.5f)
            {
                sum += Noise(x, z, size, seed + i * 7f) * amplitude;
                total += amplitude;
            }
            return sum / total;
        }

        // Offsets keep the coordinates positive (Perlin noise mirrors at 0) and away from whole numbers.
        static float Noise(float x, float z, float size, float seed) =>
            Mathf.PerlinNoise((x + 100000f) / size + seed + 0.37f, (z + 100000f) / size + seed * 1.7f + 0.61f);

        public static float Smooth(float from, float to, float value)
        {
            float t = Mathf.Clamp01((value - from) / (to - from));
            return t * t * (3f - 2f * t);
        }
    }
}
