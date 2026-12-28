using UnityEngine;

namespace FlightSim.EnvironmentTools
{
    /// <summary>
    /// Height of the cruise world in metres above sea level at any world x/z: an island about 80 km across with
    /// farmland around the airport, mountain ranges on both sides of the valley it lies in, a fjord, lakes and sea all round. Pure maths, safe to call from many threads.
    /// </summary>
    static class IslandShape
    {
        /// <summary>Airport plain, a little under y = 0 so the pavement (top at exactly 0) stays on top.</summary>
        public const float PlainHeight = -0.2f;
        static readonly Rect Plain = Rect.MinMaxRect(-1800f, -1600f, 2200f, 4800f);
        const float PlainBlend = 5000f;
        /// <summary>The ground under the airfield itself lies deeper, so that it never shows through the pavement and the lawn.</summary>
        static readonly Rect Airfield = Rect.MinMaxRect(-460f, -560f, 660f, 3760f);
        const float UnderAirfield = -4f;
        /// <summary>Level ground for the practice targets (CombatKitBuilder.Centre).</summary>
        public static readonly Vector2 PracticeRange = new Vector2(-3200f, 10500f);
        /// <summary>Middle of the water, from the inner end at the airport valley to the open sea in the west.</summary>
        public static readonly Vector2[] Fjord =
        {
            new Vector2(-6800f, 5200f), new Vector2(-8600f, 6600f), new Vector2(-10400f, 6200f), new Vector2(-12300f, 4200f), new Vector2(-14600f, 3600f), new Vector2(-16800f, 5200f),
            new Vector2(-18600f, 7900f), new Vector2(-21000f, 8800f), new Vector2(-23800f, 7600f), new Vector2(-26500f, 4800f), new Vector2(-30000f, 3400f), new Vector2(-34500f, 2400f), new Vector2(-41000f, 1500f), new Vector2(-48000f, 1000f)
        };
        static readonly Vector3[] Lakes = { new Vector3(9200f, 7200f, 1100f), new Vector3(7600f, -10500f, 1300f), new Vector3(-7200f, -9800f, 900f), new Vector3(5200f, 21500f, 1200f) };   // x, z, radius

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

            // The valley of the airport (2026-12-27): steep ranges close by on both sides, a massif across its north end, and single
            // peaks in the lowland. All of it leaves the straight line of the runway free.
            float valley = Mathf.Max(Range(wx * 0.4f + x * 0.6f, wz * 0.4f + z * 0.6f, -13200f, -15000f, -12000f, 17000f, 5600f), Range(wx * 0.4f + x * 0.6f, wz * 0.4f + z * 0.6f, 14600f, -11000f, 13200f, 19000f, 5900f));
            valley = Mathf.Max(valley, 0.9f * Range(x, z, -9500f, 30500f, 11500f, 31500f, 5600f));
            if (valley > 0f) h += land * valley * (140f + 2150f * Mathf.Pow(Ridged(x, z, 5200f, 6), 1.35f));
            float lone = Smooth(0.60f, 0.78f, Fbm(x, z, 5200f, 2, 211f)) * Smooth(1500f, 3500f, Mathf.Abs(x - 300f));
            if (lone > 0f) h += land * lone * (60f + 620f * Ridged(x, z, 2600f, 5));

            // Water: a fjord through the western ranges, and lakes. The sea is drawn at height 0, so digging below it is enough.
            float shore = 480f + 420f * Fbm(x, z, 1900f, 2, 307f), river = float.MaxValue;
            for (int i = 0; i + 1 < Fjord.Length; i++) river = Mathf.Min(river, Along(x, z, Fjord[i], Fjord[i + 1]));
            float dug = 1f - Smooth(shore, shore + 1500f, river);
            if (dug > 0f) h = Mathf.Lerp(h, Mathf.Min(h, -30f + 60f * Smooth(shore * 0.7f, shore * 1.25f, river)), dug);
            foreach (Vector3 lake in Lakes)
            {
                float d = Mathf.Sqrt((x - lake.x) * (x - lake.x) + (z - lake.y) * (z - lake.y)) + (Fbm(x, z, 1500f, 3, 331f) - 0.5f) * 1100f;
                dug = 1f - Smooth(lake.z, lake.z + 1900f, d);
                if (dug > 0f) h = Mathf.Lerp(h, Mathf.Min(h, -18f + 34f * Smooth(lake.z * 0.75f, lake.z * 1.2f, d)), dug);
            }
            float level = 1f - Smooth(900f, 2300f, Mathf.Sqrt((x - PracticeRange.x) * (x - PracticeRange.x) + (z - PracticeRange.y) * (z - PracticeRange.y)));
            if (level > 0f) h = Mathf.Lerp(h, 34f, level);

            float dx = Mathf.Max(Plain.xMin - x, x - Plain.xMax, 0f), dz = Mathf.Max(Plain.yMin - z, z - Plain.yMax, 0f);
            float away = Mathf.Sqrt(dx * dx + dz * dz);
            if (away >= PlainBlend) return h;
            float inside = Mathf.Min(x - Airfield.xMin, Airfield.xMax - x, Mathf.Min(z - Airfield.yMin, Airfield.yMax - z));
            float plain = inside > 0f ? Mathf.Lerp(PlainHeight, UnderAirfield, Smooth(0f, 60f, inside)) : PlainHeight;
            return Mathf.Lerp(plain, h, Smooth(0f, PlainBlend, away));
        }

        /// <summary>0..1: how wooded a place is, before height and slope are considered.</summary>
        public static float Woodland(float x, float z)
        {
            float dx = Mathf.Max(Plain.xMin - x, x - Plain.xMax, 0f), dz = Mathf.Max(Plain.yMin - z, z - Plain.yMax, 0f);
            float clear = Smooth(200f, 1500f, Mathf.Sqrt(dx * dx + dz * dz));
            clear *= Smooth(700f, 1300f, Vector2.Distance(new Vector2(x, z), PracticeRange));
            return clear * Smooth(0.5f, 0.57f, Fbm(x, z, 4200f, 5, 61f));
        }

        /// <summary>Strength of a mountain range drawn as a line from a to b, 1 on the line and 0 beyond "width".</summary>
        static float Range(float x, float z, float ax, float az, float bx, float bz, float width)
        {
            return 1f - Smooth(width * 0.15f, width, Along(x, z, new Vector2(ax, az), new Vector2(bx, bz)));
        }

        /// <summary>Distance from the line between a and b.</summary>
        static float Along(float x, float z, Vector2 a, Vector2 b)
        {
            float vx = b.x - a.x, vz = b.y - a.y;
            float t = Mathf.Clamp01(((x - a.x) * vx + (z - a.y) * vz) / (vx * vx + vz * vz));
            float dx = x - a.x - vx * t, dz = z - a.y - vz * t;
            return Mathf.Sqrt(dx * dx + dz * dz);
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
