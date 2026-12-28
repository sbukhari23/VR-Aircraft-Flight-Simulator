using System;
using System.Collections.Generic;
using UnityEngine;

namespace AeroSimVR.Editor
{
    /// <summary>
    /// Lights and paint of a precision runway along z, the same for every airfield of the project (2026-12-28).
    /// Layout after public standards: approach lights ALSF-1 (UFC 3-535-01, 900 m), edge lights that turn amber over the last
    /// 610 m, green thresholds that are red from the runway side, centre line lights that count down the last 900 m, touchdown
    /// zone lights, PAPI for 3 degrees; paint after the FAA precision runway pattern (150 ft wide). Every lamp that means
    /// something else from the other side is two lamps, each facing its own way.
    /// </summary>
    public static class AirfieldStandard
    {
        public static readonly Color Warm = new(1f, .93f, .78f), White = new(1f, .97f, .90f), Blue = new(.2f, .38f, 1f), Green = new(.05f, 1f, .32f), Red = new(1f, .10f, .06f), Amber = new(1f, .68f, .12f), Flash = new(.82f, .90f, 1f);
        const float Ft = .3048f;
        public const float AmberLength = 2000 * Ft, CentreMixed = 900f, CentreRed = 300f, ApproachLength = 900f, PapiDistance = 300f;
        /// <summary>Approach-path angles of the four PAPI units, the one next to the runway first.</summary>
        public static readonly float[] PapiAngles = { 3.5f, 3.17f, 2.83f, 2.5f };

        public sealed class Runway
        {
            public float x, z0, z1, half = 22.5f;
            /// <summary>Length of the approach lights before each end.</summary>
            public float approach0 = ApproachLength, approach1 = ApproachLength;
            /// <summary>Height of the ground beside the runway, and paved places where nothing may stand up.</summary>
            public Func<float, float, float> ground = (_, _) => 0f; public Func<float, float, bool> paved = (_, _) => false;
            /// <summary>Exits: z of the taxiway's middle and x of its holding position.</summary>
            public (float z, float hold)[] exits = Array.Empty<(float, float)>();
            public float Length => z1 - z0;
        }

        /// <summary>All lamps of the runway. housing gets the foot and size of every box that carries them.</summary>
        public static void Lights(Runway r, List<GameContent.Lamp> l, Action<Vector3, Vector3> housing)
        {
            Vector3 north = Vector3.forward, south = Vector3.back;
            void Add(float x, float y, float z, Color c, float size, Vector3 facing = default, float period = 0, float lit = 0, float phase = 0, float path = 0) =>
                l.Add(new GameContent.Lamp { at = new Vector3(x, y, z), colour = c, size = size, facing = facing, period = period, lit = lit, phase = phase, pathAngle = path, flashes = 1 });
            // a lamp that shows a to a pilot flying north and b to one flying south
            void Both(float x, float y, float z, Color a, Color b, float size) { if (a == b) Add(x, y, z, a, size); else { Add(x, y, z, a, size, south); Add(x, y, z, b, size, north); } }

            int n = Mathf.CeilToInt(r.Length / (200 * Ft));
            for (int i = 1; i < n; i++) foreach (float s in new[] { -1f, 1f })
            {
                float z = r.z0 + r.Length * i / n, x = r.x + s * (r.half + 1.5f); bool flush = r.paved(x, z);
                Both(x, flush ? .08f : .4f, z, r.z1 - z <= AmberLength ? Amber : Warm, z - r.z0 <= AmberLength ? Amber : Warm, .4f);
                if (!flush) housing(new Vector3(x, 0, z), new Vector3(.25f, .32f, .25f));
            }
            for (int i = 1; i * 15f < r.Length; i++)
            {
                float z = r.z0 + i * 15f; Color C(float left) => left <= CentreRed || left <= CentreMixed && i % 2 == 0 ? Red : White;
                Both(r.x + .75f, .06f, z, C(r.z1 - z), C(z - r.z0), .13f);
            }
            foreach (var (end, inward, length) in new[] { (r.z0, 1f, r.approach0), (r.z1, -1f, r.approach1) })
            {
                Vector3 outside = inward > 0 ? south : north; float left = -inward;      // left of a pilot who lands on this end
                float Out(float d) => end - inward * d;
                // threshold: green for whoever arrives, and red across the end for whoever is about to run off it
                for (int i = 0; i <= 30; i++) Add(r.x - r.half + r.half * i / 15f, .35f, Out(1.6f), Green, .4f, outside);
                for (int i = 0; i <= 15; i++) Add(r.x - r.half + r.half * i / 7.5f, .35f, Out(1.0f), Red, .5f, -outside);
                for (int i = 0; i <= 15; i++) housing(new Vector3(r.x - r.half + r.half * i / 7.5f, 0, Out(1.3f)), new Vector3(.3f, .28f, .4f));
                // touchdown zone: rows of three on both sides, 900 m
                for (int i = 1; i <= 30; i++) foreach (float s in new[] { -1f, 1f }) for (int k = 0; k < 3; k++) Add(r.x + s * (36 * Ft + k * 1.5f), .06f, Out(-30f * i), White, .13f, outside);
                for (int i = 0; i < PapiAngles.Length; i++)
                {
                    float x = r.x + left * (r.half + 15f + i * 9f), z = Out(-PapiDistance);
                    Add(x, .8f, z - inward * .7f, White, 1.1f, outside, path: PapiAngles[i]); housing(new Vector3(x, 0, z), new Vector3(1.4f, .7f, 1.1f));
                }
                // ALSF-1: a bar of five every 30 m; red bars at 30 and 60 m; crossbar at 300 m; running flash from there outward
                for (int st = 1; st * 30f <= length + .1f; st++)
                {
                    float z = Out(st * 30f), g = Mathf.Max(0f, r.ground(r.x, z)), y = g + (st < 3 ? .3f : .9f);
                    void Bar(float centre, int count, float step, Color c)
                    {
                        for (int k = 0; k < count; k++) Add(r.x + centre + (k - (count - 1) * .5f) * step, y, z, c, .38f, outside);
                        housing(new Vector3(r.x + centre, y - .16f, z + inward * .1f), new Vector3((count - 1) * step + .3f, .1f, .12f)); if (st > 2) housing(new Vector3(r.x + centre, g, z + inward * .1f), new Vector3(.12f, .76f, .12f));
                    }
                    Bar(0, 5, 1.05f, White);
                    foreach (float s in new[] { -1f, 1f })
                    {
                        if (st == 1) Bar(s * (75 * Ft + 2.1f), 5, 1.05f, Red);
                        if (st == 2) Bar(s * 6f, 3, 1.5f, Red);
                        if (st == 10) Bar(s * 9.75f, 8, 1.5f, White);
                    }
                    if (st >= 10) Add(r.x, y + .5f, z, Flash, 2.4f, outside, .5f, .13f, 1f - .7f * (30 - st) / 21f);      // twice a second, outermost first
                }
            }
            foreach (var (z, hold) in r.exits)
            {
                // the way off the runway: green and amber in turn up to the holding position; there two amber lamps wink at each side
                foreach (float from in new[] { -1f, 1f })
                {
                    if (from < 0 ? z - r.z0 < 40f : r.z1 - z < 40f) continue;
                    var path = Exit(r, z, hold, from); float walked = 0, next = 0; int k = 0;
                    for (int i = 0; i + 1 < path.Count; i++)
                    {
                        float len = Vector2.Distance(path[i], path[i + 1]);
                        while (next <= walked + len) { Vector2 p = Vector2.Lerp(path[i], path[i + 1], (next - walked) / len); if (from < 0 || k * 7.5f < 48f || z - r.z0 < 40f) Add(p.x, .06f, p.y, k % 2 == 0 ? Green : Amber, .11f); k++; next += 7.5f; }
                        walked += len;
                    }
                }
                foreach (float s in new[] { -12.7f, 12.7f }) for (int k = 0; k < 2; k++) { Add(hold, .8f, z + s + k * .5f, Amber, .5f, default, 1.4f, .5f, k * .5f); housing(new Vector3(hold, 0, z + s + k * .5f), new Vector3(.3f, .62f, .3f)); }
            }
        }

        /// <summary>Line from the runway's centre line (30 m before the exit) in a quarter turn to the holding position. from = side it comes from.</summary>
        public static List<Vector2> Exit(Runway r, float z, float hold, float from)
        {
            const float radius = 30f; float side = Mathf.Sign(hold - r.x), x = r.x + side * .9f; var p = new List<Vector2>();
            for (int i = 0; i <= 8; i++) { float a = i * Mathf.PI / 16f; p.Add(new Vector2(x + side * radius * (1 - Mathf.Cos(a)), z + from * radius * (1 - Mathf.Sin(a)))); }
            p.Add(new Vector2(hold, z)); return p;
        }

        /// <summary>White paint. quad gets four corners (x, z): near left, far left, far right, near right.</summary>
        public static void Paint(Runway r, string number0, string number1, Action<Vector2, Vector2, Vector2, Vector2> quad)
        {
            void Rect(float x, float z, float w, float len) => quad(new(x - w / 2, z - len / 2), new(x - w / 2, z + len / 2), new(x + w / 2, z + len / 2), new(x + w / 2, z - len / 2));
            const float stripe = 36.6f, gap = 24.4f, begin = 310 * Ft;       // centre line: 120 ft, 80 ft; starts 40 ft after the number
            float run = r.Length - 2 * begin; int n = Mathf.RoundToInt((run + gap) / (stripe + gap)); float step = (run - stripe) / (n - 1);
            for (int i = 0; i < n; i++) Rect(r.x, r.z0 + begin + stripe / 2 + i * step, .9f, stripe);
            foreach (float s in new[] { -1f, 1f }) Rect(r.x + s * (r.half - .5f), (r.z0 + r.z1) / 2, .9f, r.Length);
            foreach (var (end, inward, number) in new[] { (r.z0, 1f, number0), (r.z1, -1f, number1) })
            {
                float Z(float d) => end + inward * d;
                Rect(r.x, Z(1.5f), 2 * r.half, 3f);                                                                        // threshold bar
                foreach (float s in new[] { -1f, 1f })
                {
                    for (int i = 0; i < 6; i++) Rect(r.x + s * (2.63f + i * 3.5f), Z(6.1f + 22.85f), 1.75f, 45.7f);           // twelve stripes: 45 m wide
                    Rect(r.x + s * (36 * Ft + 4.57f), Z(1020 * Ft + 22.85f), 9.14f, 45.7f);                                  // aiming point
                    foreach (var (d, count) in new[] { (500, 3), (1500, 2), (2000, 2), (2500, 1), (3000, 1) })               // touchdown zone, every 500 ft
                        for (int i = 0; i < count; i++) Rect(r.x + s * (36 * Ft + .91f + i * 3.35f), Z(d * Ft + 11.43f), 1.83f, 22.86f);
                }
                // number, 18.3 m high, read by the pilot who lands here
                const float w = 6.1f, h = 18.3f, line = 1.5f, space = 2.3f; Vector2 right = new(inward, 0), up = new(0, inward), foot = new(r.x, Z(64f));
                for (int i = 0; i < number.Length; i++)
                    foreach (var part in SortieWorldBuilder.Strokes[number[i]].Split('|'))
                    {
                        var q = part.Split(' '); float at = (i - (number.Length - 1) * .5f) * (w + space) - w / 2 + line / 2;
                        Vector2 P(string k) => foot + right * (at + (k[0] - '0') * (w - line) / 2) + up * (line / 2 + (k[1] - '0') * (h - line) / 4);
                        for (int j = 0; j + 1 < q.Length; j++) { Vector2 a = P(q[j]), b = P(q[j + 1]), d = (b - a).normalized, o = new Vector2(d.y, -d.x) * line / 2; a -= d * line / 2; b += d * line / 2; quad(a - o, b - o, b + o, a + o); }
                    }
            }
        }

        /// <summary>Holding position across a taxiway: two solid lines on the taxiway's side, two broken ones toward the runway. toRunway = +1 or -1 in x.</summary>
        public static void Holding(float x, float z, float width, float toRunway, Action<Vector2, Vector2, Vector2, Vector2> quad)
        {
            void Rect(float cx, float cz, float w, float len) => quad(new(cx - w / 2, cz - len / 2), new(cx - w / 2, cz + len / 2), new(cx + w / 2, cz + len / 2), new(cx + w / 2, cz - len / 2));
            for (int i = 0; i < 2; i++) { Rect(x + toRunway * i * .6f, z, .3f, width); for (float o = -width / 2 + .45f; o < width / 2; o += 1.83f) Rect(x + toRunway * (1.2f + i * .6f), z + o, .3f, .91f); }
        }
    }
}
