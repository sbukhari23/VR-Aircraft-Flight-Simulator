using System.Collections.Generic;
using System.Linq;
using AeroSimVR.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace AeroSimVR.Editor
{
    // The main base (2026-12-25): the first island field, layout unchanged (runway, taxiway, links, apron, hangars, tower where
    // they were), finished as a working air base with the markings, signs and buildings of a real one. Our own design, no real
    // place. Everything is flat ground at height 0. One mesh per material; nothing is static (the world shifts).
    public static partial class SortieWorldBuilder
    {
        const float South = -100f, North = 2900f, TaxiX = -130f;
        static readonly float[] LinkZ = { -80f, 900f, 1900f, 2880f };
        static readonly Color Paint = new(.88f, .88f, .85f), Yellow = new(.85f, .66f, .15f), SignRed = new(.62f, .08f, .06f), Orange = new(.90f, .36f, .10f), Sheet = new(.44f, .48f, .52f), SheetDark = new(.36f, .40f, .44f), Brick = new(.50f, .40f, .33f), Tan = new(.55f, .52f, .45f);

        static void BuildAirfield(Transform root)
        {
            var f = new GameObject("Airfield").transform; f.SetParent(root, false);
            void Slab(string name, Vector3 top, Vector2 size)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = name; g.transform.SetParent(f, false); g.transform.position = top - Vector3.up * .3f; g.transform.localScale = new Vector3(size.x, .6f, size.y);
                Object.DestroyImmediate(g.GetComponent<MeshRenderer>()); Object.DestroyImmediate(g.GetComponent<MeshFilter>());      // ground to roll on; drawn below
                Pave(2, top.x - size.x * .5f, top.x + size.x * .5f, top.z - size.y * .5f, top.z + size.y * .5f);
            }
            // Paved areas by kind (0 worn asphalt, 1 concrete, 2 asphalt). A higher kind replaces a lower one: they never overlap,
            // because two coplanar surfaces cannot be kept apart by depth offsets alone (2026-12-25: black apron near the hangar).
            var areas = new List<(int kind, float x0, float x1, float z0, float z1)>(); const int worn = 0, concrete = 1;
            void Pave(int kind, float x0, float x1, float z0, float z1) => areas.Add((kind, x0, x1, z0, z1));
            Slab("Runway", new Vector3(0, .01f, 1400), new Vector2(45, 3000));
            Slab("Taxiway", new Vector3(TaxiX, .01f, 1400), new Vector2(23, 3000));
            foreach (float z in LinkZ) Slab("Link " + z, new Vector3(-70.5f, .01f, z), new Vector2(96, 23));

            PropMesh paint = new(), solid = new(), open = new();      // open: nothing to bump into
            // shoulders, blast pads, roads: under everything else
            Pave(worn, -30, 30, South - 60, North + 60); Pave(worn, TaxiX - 15.5f, TaxiX + 15.5f, South - 4, North + 4); foreach (float z in LinkZ) Pave(worn, -119, -22, z - 15.5f, z + 15.5f);
            Pave(worn, -344, -140, 34, 806);
            Pave(worn, -488, -480, -24, 1720); Pave(worn, -484, -141, 1712, 1720); Pave(worn, -484, -330, -24, -16); Pave(worn, -338, -330, -20, 40); Pave(worn, -560, -484, 896, 904); Pave(worn, -484, -347, 896, 904); Pave(worn, -484, -376, 700, 708);
            Pave(worn, -446, -392, 912, 962);                                                         // car park
            Pave(concrete, -330, -140, 40, 800);                                                      // main apron
            for (int i = 0; i < 4; i++) Pave(concrete, -377, -329, 98.8f + i * 165, 161.2f + i * 165);
            Pave(concrete, -282, -141, 916, 948);                                                     // fire station forecourt
            for (int i = 0; i < 6; i++) { float z = 1060 + i * 110; Pave(concrete, -212, -141, z - 9, z + 9); Pave(concrete, -262, -210, z - 17, z + 17); }      // shelters

            Markings(paint); FieldFurniture(paint, open); Hangars(solid, paint); Buildings(solid, open); Vehicles(solid); Fence(open);
            BuildAirfieldLights(f);
            var paved = PavedMeshes(areas);
            Obj("Shoulders and Roads", GameContent.SaveMesh(paved[0].Build("Airfield Shoulders"), "Airfield_Shoulders"), GameContent.ShoulderMaterial(), f);
            Obj("Aprons", GameContent.SaveMesh(paved[1].Build("Airfield Aprons"), "Airfield_Aprons"), GameContent.ConcreteMaterial(), f);
            Obj("Paving", GameContent.SaveMesh(paved[2].Build("Airfield Paving"), "Airfield_Paving"), GameContent.PavingMaterial(), f);
            Obj("Markings and Lights", GameContent.SaveMesh(paint.Build("Airfield Markings"), "Airfield_Markings"), GameContent.Mat("World_Markings", "AeroSim/Props", m => m.SetFloat("_Layer", -40f)), f);
            Obj("Field Furniture", GameContent.SaveMesh(open.Build("Airfield Furniture"), "Airfield_Furniture"), GameContent.PropMaterial(), f);
            Obj("Buildings", GameContent.SaveMesh(solid.Build("Airfield Buildings"), "Airfield_Buildings"), GameContent.PropMaterial(), f).AddComponent<MeshCollider>();
            Debug.Log($"[AeroSim] Airfield: {paved.Sum(m => m.Triangles) + paint.Triangles + solid.Triangles + open.Triangles} triangles");
        }

        /// <summary>One mesh per kind of paving on a shared grid, tiles of at most 60 m, every tile owned by the highest kind on it.</summary>
        static PropMesh[] PavedMeshes(List<(int kind, float x0, float x1, float z0, float z1)> areas)
        {
            static List<float> Grid(IEnumerable<float> at)
            {
                var l = new List<float>(); foreach (float a in at.OrderBy(a => a)) { if (l.Count > 0 && a - l[^1] < .01f) continue; if (l.Count > 0) { float from = l[^1]; int n = Mathf.CeilToInt((a - from) / 60f); for (int i = 1; i < n; i++) l.Add(from + (a - from) * i / n); } l.Add(a); }
                return l;
            }
            var xs = Grid(areas.SelectMany(a => new[] { a.x0, a.x1 })); var zs = Grid(areas.SelectMany(a => new[] { a.z0, a.z1 })); var m = new[] { new PropMesh(), new PropMesh(), new PropMesh() };
            for (int j = 0; j + 1 < zs.Count; j++)
                for (int i = 0; i + 1 < xs.Count; i++)
                {
                    float x = (xs[i] + xs[i + 1]) * .5f, z = (zs[j] + zs[j + 1]) * .5f; int kind = -1;
                    foreach (var a in areas) if (a.kind > kind && x > a.x0 && x < a.x1 && z > a.z0 && z < a.z1) kind = a.kind;
                    if (kind >= 0) m[kind].Quad(new Vector3(xs[i], .01f, zs[j]), new Vector3(xs[i], .01f, zs[j + 1]), new Vector3(xs[i + 1], .01f, zs[j + 1]), new Vector3(xs[i + 1], .01f, zs[j]), Color.white);
                }
            return m;
        }

        // ---------------------------------------------------------------- painting
        static void Flat(PropMesh p, float x, float z, float w, float l, Color k, float yaw = 0) => p.Box(new Vector3(x, .012f, z), new Vector3(w, .012f, l), k, yaw);

        /// <summary>Painted line through points on the ground.</summary>
        static void Line(PropMesh p, float width, Color k, params Vector2[] at)
        {
            for (int i = 0; i + 1 < at.Length; i++) { Vector2 d = at[i + 1] - at[i], m = (at[i] + at[i + 1]) * .5f; Flat(p, m.x, m.y, width, d.magnitude + width * .3f, k, Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg); }
        }

        /// <summary>Quarter turn between two straight lines, from a along da into the direction db.</summary>
        static void Turn(PropMesh p, float width, Color k, Vector2 corner, Vector2 from, Vector2 to, float r)
        {
            var q = new Vector2[9]; Vector2 c = corner - from * r + to * r;
            for (int i = 0; i < q.Length; i++) { float a = i * Mathf.PI * .5f / (q.Length - 1); q[i] = c - to * r * Mathf.Cos(a) + from * r * Mathf.Sin(a); }
            Line(p, width, k, q);
        }

        // Digits and letters as strokes on a 2 x 4 grid.
        internal static readonly Dictionary<char, string> Strokes = new()
        {
            ['0'] = "00 04 24 20 00", ['1'] = "03 14 10", ['2'] = "04 24 22 02 00 20", ['3'] = "04 24 20 00|02 22", ['4'] = "04 02 22|24 20", ['5'] = "24 04 02 22 20 00", ['6'] = "24 04 00 20 22 02", ['7'] = "04 24 10", ['8'] = "00 04 24 20 00|02 22", ['9'] = "22 02 04 24 20 00",
            ['A'] = "00 03 14 23 20|02 22", ['B'] = "00 04 14 23 12 02|12 21 10 00", ['C'] = "24 04 00 20", ['D'] = "00 04 14 23 21 10 00", ['-'] = "02 22",
        };
        /// <summary>Writes characters on a plane given by its right and up directions; at = middle of the lower edge.</summary>
        static void Write(PropMesh p, string text, Vector3 at, Vector3 right, Vector3 up, float height, float stroke, Color k)
        {
            float cell = height / 4f, step = cell * 2f + stroke + cell * .9f; Vector3 n = Vector3.Cross(up, right), start = at - right * (step * (text.Length - 1) * .5f + cell);
            for (int i = 0; i < text.Length; i++)
                foreach (var part in Strokes[text[i]].Split('|'))
                {
                    var q = part.Split(' ');
                    for (int j = 0; j + 1 < q.Length; j++)
                    {
                        Vector3 P(string s) => start + right * (step * i + (s[0] - '0') * cell) + up * ((s[1] - '0') * cell);
                        Vector3 a = P(q[j]), b = P(q[j + 1]), d = (b - a).normalized, o = Vector3.Cross(n, d) * stroke * .5f; a -= d * stroke * .5f; b += d * stroke * .5f;
                        p.Quad(a - o, b - o, b + o, a + o, k); 
                    }
                }
        }

        static AirfieldStandard.Runway MainRunway() => Synced(new()
        {
            x = 0, z0 = South, z1 = North, exits = LinkZ.Select(z => (z, -58f)).ToArray(), paved = (x, z) => x < 0 && LinkZ.Any(k => Mathf.Abs(z - k) < 15.5f),
            ground = (x, z) => Physics.Raycast(new Vector3(x, 900, z), Vector3.down, out var hit, 1000f) ? hit.point.y : 0f
        });
        static AirfieldStandard.Runway Synced(AirfieldStandard.Runway r) { Physics.SyncTransforms(); return r; }      // the ground colliders have only just been made

        static void Markings(PropMesh p)
        {
            AirfieldStandard.Paint(MainRunway(), "36", "18", (a, b, c, d) => p.Quad(On(a), On(b), On(c), On(d), Paint)); static Vector3 On(Vector2 v) => new(v.x, .024f, v.y);
            foreach (float s in new[] { -1f, 1f }) foreach (float e in new[] { -1f, 1f })                    // chevrons: blast pad, not for use
                for (int i = 0; i < 4; i++) { float z = (e < 0 ? South : North) + e * (8 + i * 15), d = -e; Line(p, .9f, Yellow, new Vector2(0, z + d * 8), new Vector2(21 * s, z - d * 5)); }
            // taxiway: centre line, double edge lines with gaps at the links, turns onto the runway
            Flat(p, TaxiX, 1400, .3f, 2990, Yellow); Edge(TaxiX - 11, South + 2, 40); Edge(TaxiX - 11, 800, 916); Edge(TaxiX - 11, 948, 1051); for (int i = 0; i < 5; i++) Edge(TaxiX - 11, 1069 + i * 110, 1161 + i * 110); Edge(TaxiX - 11, 1619, North - 2);
            for (int i = 0; i + 1 < LinkZ.Length; i++) Edge(TaxiX + 11, LinkZ[i] + 12, LinkZ[i + 1] - 12);
            void Edge(float x, float z0, float z1) { foreach (float o in new[] { -.2f, .2f }) Flat(p, x + o, (z0 + z1) * .5f, .15f, z1 - z0, Yellow); }
            foreach (float z in LinkZ)
            {
                bool south = z < 0, north = z > 2800; Vector2 east = Vector2.right, up = Vector2.up;
                Flat(p, -80, z, 100, .3f, Yellow);
                foreach (float s in new[] { -1f, 1f }) { foreach (float o in new[] { -.2f, .2f }) if (!(south && s < 0) && !(north && s > 0)) Flat(p, -70.5f, z + s * 11 + o, 94, .15f, Yellow); }
                if (!south) { Turn(p, .3f, Yellow, new Vector2(TaxiX, z), up, east, 24); Turn(p, .3f, Yellow, new Vector2(-.9f, z), east, -up, 30); }
                if (!north) { Turn(p, .3f, Yellow, new Vector2(TaxiX, z), -up, east, 24); Turn(p, .3f, Yellow, new Vector2(-.9f, z), east, up, 30); }
                // holding position: two solid lines on the taxi side, two broken ones on the runway side
                foreach (float o in new[] { 0f, .6f }) { Flat(p, -58 + o, z, .3f, 22, Yellow); for (int i = -5; i <= 5; i++) Flat(p, -56.8f + o, z + i * 2, .3f, 1, Yellow); }
                Flat(p, -58, z + 5.5f, 3.4f, 9f, SignRed); Write(p, "36-18", new Vector3(-59f, .026f, z + 5.5f), Vector3.back, Vector3.right, 1.7f, .22f, Paint);
            }
            // apron: taxi lane, lines into the hangars, stands with numbers, vehicle lane along the hangars
            Flat(p, -200, 420, .3f, 700, Yellow); foreach (float z in new[] { 74f, 766f }) Flat(p, -165, z, 70, .3f, Yellow);
            foreach (float z in new[] { 119f, 141f, 295f, 460f, 625f }) { Flat(p, -264, z, 128, .3f, Yellow); }
            for (int i = 0; i < 9; i++)
            {
                float z = 130 + i * 70; Line(p, .3f, Yellow, new Vector2(-200, z - 20), new Vector2(-190, z - 5), new Vector2(-180, z), new Vector2(-156, z)); Flat(p, -156, z, .5f, 6, Yellow);
                foreach (float s in new[] { -1f, 1f }) Flat(p, -167, z + 11 * s, 26, .2f, Paint); Write(p, ((i + 1) % 10).ToString(), new Vector3(-183, .026f, z + 6), Vector3.forward, Vector3.left, 3, .5f, Yellow);
            }
            foreach (float x in new[] { -321f, -313f }) for (int i = 0; i < 62; i++) Flat(p, x, 54 + i * 12, .2f, 6, Paint);
            for (int i = 0; i < 6; i++) { float z = 1060 + i * 110; Flat(p, -196, z, 132, .3f, Yellow); Write(p, (i + 1).ToString(), new Vector3(-205, .026f, z + 5), Vector3.forward, Vector3.left, 3, .5f, Yellow); }
            for (int i = 0; i < 145; i++) Flat(p, -484, -18 + i * 12, .15f, 4, Paint);                              // road
            for (int r = 0; r < 2; r++) for (int i = 0; i <= 15; i++) Flat(p, -431 + r * 25, 915 + i * 3, 5.4f, .12f, Paint);
            for (int i = 0; i < 9; i++) foreach (float z in new[] { 262f, 2538f }) p.Disc(new Vector3(-18 + i * 4.5f, .024f, z), Vector3.up, 1.1f, 12, Yellow);      // arrestor cable marks
        }

        /// <summary>Lamps' housings, cables, signs, distance boards, windsocks, antennas: things beside the paving that nobody collides with.</summary>
        static void FieldFurniture(PropMesh p, PropMesh o)
        {
            AirfieldStandard.Lights(MainRunway(), new List<GameContent.Lamp>(), (at, size) => o.Box(at, size, Dark));
            for (int i = 0; i <= 50; i++) foreach (float s in new[] { -1f, 1f }) p.Box(new Vector3(TaxiX + 12.5f * s, 0, -100 + i * 60), new Vector3(.25f, .3f, .25f), Lamp(.25f, .45f, 1f));
            foreach (float z in new[] { 262f, 2538f })                                                                                // arrestor cables between their brake houses
            { o.Rod(new Vector3(-31, .06f, z), new Vector3(31, .06f, z), .025f, 5, Dark); foreach (float s in new[] { -1f, 1f }) { o.Box(new Vector3(34 * s, 0, z), new Vector3(4, 1.3f, 5), Olive); o.Box(new Vector3(34 * s, 1.3f, z), new Vector3(3, .3f, 4), Dark); } }
            void Board(Vector3 at, float w, float h, Color back, Color ink, string text, float yaw, bool both = false)
            {
                var q = Quaternion.Euler(0, yaw, 0); foreach (float s in new[] { -.35f, .35f }) o.Box(at + q * new Vector3(w * s, 0, 0), new Vector3(.08f, .5f, .08f), Dark, yaw); o.Box(at + Vector3.up * .45f, new Vector3(w, h, .16f), back, yaw);
                Write(o, text, at + q * new Vector3(0, .45f + h * .18f, -.10f), q * Vector3.right, Vector3.up, h * .64f, h * .10f, ink);
                if (both) Write(o, text, at + q * new Vector3(0, .45f + h * .18f, .10f), q * Vector3.left, Vector3.up, h * .64f, h * .10f, ink);
            }
            for (int i = 1; i <= 9; i++)                                                                                             // runway left, thousands of feet, readable from both directions
            { float z = North - i * 304.8f; if (z > South + 60) Board(new Vector3(34, 0, z), 1.6f, 1.7f, Dark, Paint, i.ToString(), 0); float y = South + i * 304.8f; if (y < North - 60) Board(new Vector3(34, 0, y + .4f), 1.6f, 1.7f, Dark, Paint, i.ToString(), 180); }
            for (int i = 0; i < 4; i++)
            {
                float z = LinkZ[i]; string link = ((char)('A' + i)).ToString();
                Board(new Vector3(-60, 0, z + 14.5f), 3.6f, 1.1f, SignRed, Paint, "36-18", 90); Board(new Vector3(-60, 0, z - 14.5f), 3.6f, 1.1f, SignRed, Paint, "36-18", 90);
                Board(new Vector3(-112, 0, z + 14.5f), 1.6f, 1.1f, Yellow, Dark, link, 0, true); Board(new Vector3(26.5f + 6, 0, z + 14.5f), 1.6f, 1.1f, Yellow, Dark, link, 0, true);
            }
            foreach (float z in new[] { 170f, 2630f })                                                                               // windsocks in their ring
            {
                o.Rod(new Vector3(72, 0, z), new Vector3(72, 7, z), .09f, 6, White); for (int i = 0; i < 5; i++) o.Lathe(new Vector3(72, 6.7f - i * .10f, z + i * .85f), new Vector3(0, -.12f, 1).normalized, new[] { new Vector2(0, .52f - i * .06f), new Vector2(.86f, .46f - i * .06f) }, 10, i % 2 == 0 ? Orange : White);
                for (int i = 0; i < 12; i++) { float a = i * Mathf.PI / 6; Flat(p, 72 + Mathf.Cos(a) * 7, z + Mathf.Sin(a) * 7, .8f, 2.4f, Paint, -a * Mathf.Rad2Deg); }
            }
            for (int i = -6; i <= 6; i++) { o.Box(new Vector3(i * 2.4f, 0, North + 150), new Vector3(.12f, 2.4f, .12f), Orange); o.Box(new Vector3(i * 2.4f, 2.1f, North + 149.4f), new Vector3(1.1f, .5f, 1.6f), i % 2 == 0 ? Orange : White); }      // course antennas behind the far end
            o.Box(new Vector3(80, 0, 205), new Vector3(3, 2.6f, 4), Orange); foreach (float s in new[] { -.6f, .6f }) o.Rod(new Vector3(84, 0, 205 + s), new Vector3(84, 14, 205), .08f, 5, White); for (int i = 0; i < 3; i++) o.Box(new Vector3(84, 6 + i * 3.4f, 204), new Vector3(1.8f, .7f, .5f), White);      // glide path antenna
            for (int i = 0; i < 15; i++) { var at = new Vector3(-322 + i * 4.2f, 0, 30); o.Hull(new[] { at + new Vector3(-2, 0, -1.6f), at + new Vector3(-2, 0, 0), at + new Vector3(2, 0, 0), at + new Vector3(2, 0, -1.6f) }, new[] { at + new Vector3(-2, 3.2f, -1.7f), at + new Vector3(-2, 3.2f, -1.6f), at + new Vector3(2, 3.2f, -1.6f), at + new Vector3(2, 3.2f, -1.7f) }, i % 2 == 0 ? White : SignRed); }      // blast fence
        }

        // ---------------------------------------------------------------- buildings
        /// <summary>Pitched roof over a rectangle, ridge along z.</summary>
        static void Roof(PropMesh m, Vector3 b, float w, float l, float h, Color k)
        {
            Vector3 P(float x, float y, float z) => b + new Vector3(x * w * .5f, y, z * l * .5f);
            m.Hull(new[] { P(-1, 0, -1), P(-1, 0, 1), P(1, 0, 1), P(1, 0, -1) }, new[] { P(-.02f, h, -1), P(-.02f, h, 1), P(.02f, h, 1), P(.02f, h, -1) }, k);
        }

        static void Windows(PropMesh m, Vector3 c, Vector3 size, int floors, bool lit)
        {
            for (int y = 0; y < floors; y++)
            {
                float h = 1.1f + y * 3.2f; int n = Mathf.Max(2, (int)(size.z / 3.4f)), e = Mathf.Max(2, (int)(size.x / 3.4f));
                for (int i = 0; i < n; i++) foreach (float s in new[] { -1f, 1f }) m.Box(c + new Vector3(s * (size.x * .5f + .02f), h, (i - (n - 1) * .5f) * 3.4f), new Vector3(.12f, 1.5f, 1.9f), lit && (i * 7 + y * 3) % 5 < 2 ? Lamp(1f, .85f, .55f) : Glass);
                for (int i = 0; i < e; i++) foreach (float s in new[] { -1f, 1f }) m.Box(c + new Vector3((i - (e - 1) * .5f) * 3.4f, h, s * (size.z * .5f + .02f)), new Vector3(1.9f, 1.5f, .12f), Glass);
            }
        }

        static void Hangars(PropMesh m, PropMesh paint)
        {
            for (int i = 0; i < 4; i++)
            {
                var c = new Vector3(-350, 0, 130 + i * 165);
                if (i == 0) OpenHangar(m, c);
                else
                {
                    m.Box(c, new Vector3(52, 12, 62), Sheet); m.Box(c + new Vector3(26.1f, 10, 0), new Vector3(.4f, 1.2f, 50), SheetDark);
                    for (int d = 0; d < 6; d++) m.Box(c + new Vector3(26.15f + d % 2 * .22f, 0, -20 + d * 8f), new Vector3(.3f, 10, 7.9f), d % 2 == 0 ? Dark : SheetDark);                // sliding doors
                }
                m.Box(c + new Vector3(0, 12, 0), new Vector3(42, 4, 62), SheetDark); Roof(m, c + new Vector3(0, 16, 0), 42, 62, 1.6f, SheetDark);
                foreach (float s in new[] { -1f, 1f })
                {
                    for (int k = 0; k < 7; k++) m.Box(c + new Vector3(-24 + k * 8, 0, 31.2f * s), new Vector3(.4f, 12, .5f), SheetDark);                                               // wall ribs
                    for (int k = 0; k < 6; k++) m.Box(c + new Vector3(-20 + k * 8, 8.6f, 31.1f * s), new Vector3(5, 1.6f, .15f), Glass);
                    m.Box(c + new Vector3(-10, 0, 34.5f * s), new Vector3(24, 4.2f, 6), Tan); m.Box(c + new Vector3(-10, 4.2f, 34.5f * s), new Vector3(24.6f, .3f, 6.6f), Dark);         // workshops along the sides
                    for (int k = 0; k < 4; k++) m.Box(c + new Vector3(-18 + k * 5, 1.4f, 37.55f * s), new Vector3(2.4f, 1.3f, .12f), Glass);
                    for (int k = 0; k < 3; k++) m.Cylinder(c + new Vector3(12 * s, 16.9f, -20 + k * 20), .7f, .9f, 1.2f, 8, White);
                }
                m.Box(c + new Vector3(26.5f, 10.4f, 0), new Vector3(.5f, .5f, 40), Lamp(1f, .9f, .7f));
                Write(m, (i + 1).ToString(), c + new Vector3(26.6f, 12.3f, 0), Vector3.forward, Vector3.up, 3f, .5f, Paint);
                if (i < 3) Mast(m, new Vector3(-326, 0, c.z + 82.5f), 18);
            }
        }

        static void Mast(PropMesh m, Vector3 b, float h)
        {
            m.Cylinder(b, .32f, .18f, h, 8, White); m.Box(b + Vector3.up * h, new Vector3(.4f, .3f, 4.4f), Dark);
            for (int i = -2; i <= 2; i++) m.Box(b + new Vector3(.35f, h - .35f, i * .9f), new Vector3(.35f, .6f, .7f), Lamp(1f, .93f, .78f));
        }

        static void Buildings(PropMesh m, PropMesh open)
        {
            // operations building with a glazed front, tower beside it (positions of the first field)
            var ops = new Vector3(-330, 0, 860); m.Box(ops, new Vector3(34, 9, 46), Concrete); m.Box(ops + new Vector3(0, 9, 0), new Vector3(35, .7f, 47), Dark); m.Box(ops + new Vector3(-4, 9.7f, -8), new Vector3(16, 3, 18), Concrete); Windows(m, ops, new Vector3(34, 9, 46), 2, true);
            m.Box(ops + new Vector3(19, 3.4f, 0), new Vector3(5, .35f, 12), White); foreach (float s in new[] { -5f, 5f }) m.Cylinder(ops + new Vector3(21, 0, s), .2f, .2f, 3.4f, 8, White); for (int i = 0; i < 3; i++) { m.Box(ops + new Vector3(8, 9.7f, 6 + i * 5), new Vector3(3, 1.5f, 2.4f), White); }
            m.Cylinder(ops + new Vector3(4, 12.7f, -10), .08f, .05f, 9, 5, White); m.Cylinder(ops + new Vector3(-6, 12.7f, -10), 1.6f, 1.6f, .3f, 12, White);
            var t = new Vector3(-300, 0, 800); m.Box(t + new Vector3(-6, 0, 0), new Vector3(16, 5, 16), Concrete); m.Box(t + new Vector3(-6, 5, 0), new Vector3(16.6f, .5f, 16.6f), Dark);
            m.Cylinder(t, 4.2f, 3.6f, 27, 12, Concrete); for (int i = 0; i < 6; i++) m.Box(t + new Vector3(3.95f - i * .08f, 5 + i * 3.6f, 0), new Vector3(.3f, 1.7f, 1.1f), Glass);
            m.Cylinder(t + Vector3.up * 27, 3.6f, 7.2f, 2.6f, 12, Concrete); m.Cylinder(t + Vector3.up * 29.6f, 8.2f, 8.2f, .35f, 12, Dark); m.Cylinder(t + Vector3.up * 29.95f, 6.0f, 7.3f, 4.6f, 12, Glass);
            for (int i = 0; i < 12; i++) { float a = i * Mathf.PI / 6; Vector3 d = new(Mathf.Cos(a), 0, Mathf.Sin(a)); m.Rod(t + d * 6.05f + Vector3.up * 29.95f, t + d * 7.35f + Vector3.up * 34.6f, .10f, 4, White); m.Rod(t + d * 8f + Vector3.up * 29.9f, t + d * 8f + Vector3.up * 31, .04f, 4, White); }
            m.Cylinder(t + Vector3.up * 31, 8.05f, 8.05f, .06f, 12, White, false); m.Cylinder(t + Vector3.up * 34.6f, 7.9f, 7.3f, 1.1f, 12, White); m.Box(t + Vector3.up * 35.7f, new Vector3(.3f, 7, .3f), Dark); m.Box(t + Vector3.up * 42.8f, new Vector3(.7f, .7f, .7f), Lamp(1f, .15f, .1f));
            foreach (float s in new[] { -1f, 1f }) { m.Cylinder(t + new Vector3(3 * s, 35.7f, 2), .06f, .04f, 5, 4, White); m.Cylinder(t + new Vector3(2.4f * s, 35.7f, -3), .7f, .7f, 1.0f, 10, White); }

            // fuel farm in its bund, pump house, pipes to the apron
            for (int i = 0; i < 3; i++) { var c = new Vector3(-420, 0, 780 + i * 34); m.Cylinder(c, 11, 11, 9, 20, White); m.Cylinder(c + Vector3.up * 9, 11.1f, .6f, 1.4f, 20, SheetDark); m.Cylinder(c + Vector3.up * 7.6f, 11.12f, 11.12f, .5f, 20, SignRed, false); for (int k = 0; k < 14; k++) { float a = k * .1f + 2.4f; m.Box(c + new Vector3(Mathf.Cos(a) * 11.6f, k * .62f, Mathf.Sin(a) * 11.6f), new Vector3(1.2f, .12f, 1.1f), Yellow, -a * Mathf.Rad2Deg); } }
            foreach (float s in new[] { -1f, 1f }) m.Box(new Vector3(-420 + 15.5f * s, 0, 814), new Vector3(.4f, 1.3f, 104), Concrete); foreach (float z in new[] { 762f, 866f }) m.Box(new Vector3(-420, 0, z), new Vector3(31.4f, 1.3f, .4f), Concrete);
            m.Box(new Vector3(-394, 0, 770), new Vector3(9, 4, 12), Brick); m.Box(new Vector3(-394, 4, 770), new Vector3(9.6f, .3f, 12.6f), Dark); for (int i = 0; i < 3; i++) open.Rod(new Vector3(-409, .5f + i * .35f, 780 + i * 34), new Vector3(-398, .5f + i * .35f, 774), .14f, 6, White);

            // fire station: four doors to the taxiway
            var fire = new Vector3(-300, 0, 932); m.Box(fire, new Vector3(36, 7, 44), Brick); m.Box(fire + Vector3.up * 7, new Vector3(37, .6f, 45), White); for (int i = 0; i < 4; i++) { m.Box(fire + new Vector3(18.05f, 0, -15 + i * 10), new Vector3(.3f, 5.2f, 7.6f), i == 1 ? Dark : SignRed); m.Box(fire + new Vector3(18.2f, 3f, -15 + i * 10), new Vector3(.2f, .9f, 6.4f), Glass); }
            m.Box(fire + new Vector3(-10, 0, 27), new Vector3(7, 15, 7), Brick); m.Box(fire + new Vector3(-10, 15, 27), new Vector3(7.8f, .5f, 7.8f), White); Windows(m, fire + new Vector3(-10, 6, 27), new Vector3(7, 9, 7), 2, false);

            // aircraft shelters: ribbed concrete arches under a skirt of earth, doors standing open
            for (int i = 0; i < 6; i++)
            {
                var c = new Vector3(-262, 0, 1060 + i * 110); const int n = 12; Vector3 P(float x, int k, float r) { float a = Mathf.PI * k / n; return c + new Vector3(x, Mathf.Sin(a) * r * .74f, Mathf.Cos(a) * r); }
                void Q(Vector3 a, Vector3 b, Vector3 e, Vector3 d, Color q) => m.Quad(d, e, b, a, q); void T(Vector3 a, Vector3 b, Vector3 e, Color q) => m.Tri(e, b, a, q);
                for (int k = 0; k < n; k++)
                {
                    Q(P(-34, k, 14), P(-34, k + 1, 14), P(0, k + 1, 14), P(0, k, 14), k is < 2 or > 9 ? Olive : Tan); Q(P(-34, k, 12.8f), P(0, k, 12.8f), P(0, k + 1, 12.8f), P(-34, k + 1, 12.8f), Concrete); Q(P(0, k, 12.8f), P(0, k, 14), P(0, k + 1, 14), P(0, k + 1, 12.8f), Concrete);
                    T(P(-34, k + 1, 14), P(-34, k, 14), c + new Vector3(-34, 0, 0), Concrete); T(P(-33.8f, k, 12.8f), P(-33.8f, k + 1, 12.8f), c + new Vector3(-33.8f, 0, 0), Concrete);
                    foreach (float x in new[] { -28f, -18f, -8f }) Q(P(x - .5f, k, 14.25f), P(x - .5f, k + 1, 14.25f), P(x + .5f, k + 1, 14.25f), P(x + .5f, k, 14.25f), Concrete);
                }
                foreach (float s in new[] { -1f, 1f }) { m.Box(c + new Vector3(1.6f, 0, 17.6f * s), new Vector3(1.4f, 8, 8.5f), SheetDark); m.Box(c + new Vector3(.5f, 0, 14.2f * s), new Vector3(2.4f, 1.1f, 1.2f), Yellow); }
                m.Box(c + new Vector3(-37, 0, 0), new Vector3(5, 5, 9), Concrete); m.Box(c + new Vector3(.3f, 11, 0), new Vector3(.4f, .4f, 3), Lamp(1f, .9f, .7f));
            }

            // quarters and offices behind the hangars, water tower, power house, radar dome, gate
            for (int i = 0; i < 4; i++) { var c = new Vector3(-440, 0, 110 + i * 120); var size = new Vector3(18, 7, 58); m.Box(c, size, i % 2 == 0 ? Tan : Brick); Roof(m, c + Vector3.up * 7, 20, 60, 4, i % 2 == 0 ? Rust * .8f : Dark); Windows(m, c, size, 2, true); m.Box(c + new Vector3(-9.8f, 0, 0), new Vector3(2, 3, 3.4f), White); }
            var w = new Vector3(-440, 0, 640); for (int i = 0; i < 6; i++) { float a = i * Mathf.PI / 3; Vector3 d = new(Mathf.Cos(a), 0, Mathf.Sin(a)); m.Rod(w + d * 6, w + d * 4.4f + Vector3.up * 24, .28f, 6, White); m.Rod(w + d * 5.4f + Vector3.up * 9, w + new Vector3(Mathf.Cos(a + Mathf.PI / 3), 0, Mathf.Sin(a + Mathf.PI / 3)) * 4.9f + Vector3.up * 17, .07f, 4, White); }
            m.Cylinder(w, .7f, .7f, 24, 8, White); m.Lathe(w + Vector3.up * 23, Vector3.up, new[] { new Vector2(0, .8f), new Vector2(1.6f, 5), new Vector2(3.4f, 6.4f), new Vector2(7.4f, 6.4f), new Vector2(9f, 5), new Vector2(10.4f, .3f) }, 18, White); m.Cylinder(w + Vector3.up * 27.4f, 6.5f, 6.5f, 1.6f, 18, SignRed, false);
            var pw = new Vector3(-400, 0, 670); m.Box(pw, new Vector3(16, 5, 12), Concrete); foreach (float s in new[] { -4f, 0f, 4f }) m.Cylinder(pw + new Vector3(s, 5, 3), .5f, .4f, 4, 8, Dark);
            var dome = new Vector3(-440, 0, 1060); m.Box(dome, new Vector3(16, 5, 16), Concrete); m.Cylinder(dome + Vector3.up * 5, 4.4f, 3.8f, 12, 12, White); var ball = new Vector2[11]; for (int i = 0; i < ball.Length; i++) { float a = Mathf.PI * (.12f + .88f * i / (ball.Length - 1)); ball[i] = new Vector2(7.2f - Mathf.Cos(a) * 7.6f, Mathf.Max(.02f, Mathf.Sin(a) * 7.6f)); } m.Lathe(dome + Vector3.up * 16.5f, Vector3.up, ball, 20, White);
            var gate = new Vector3(-548, 0, 900); m.Box(gate + new Vector3(0, 0, 7.5f), new Vector3(5, 3, 4), White); m.Box(gate + new Vector3(0, 3, 7.5f), new Vector3(6.4f, .3f, 5.4f), Dark); m.Box(gate + new Vector3(2.55f, 1.1f, 7.5f), new Vector3(.12f, 1.1f, 3), Glass); m.Box(gate + new Vector3(0, .9f, 0), new Vector3(.15f, .15f, 8.4f), SignRed); m.Box(gate + new Vector3(0, 5.2f, 0), new Vector3(3, .4f, 22), SheetDark); foreach (float s in new[] { -10.6f, 10.6f }) m.Cylinder(gate + new Vector3(0, 0, s), .25f, .25f, 5.2f, 8, White);
            // ammunition bunkers under earth, far from everything
            for (int i = 0; i < 4; i++) { var c = new Vector3(-450, 0, 1240 + i * 60); Vector3 Q(float x, float y, float z) => c + new Vector3(x, y, z); m.Hull(new[] { Q(-18, 0, -15), Q(-18, 0, 15), Q(8, 0, 15), Q(8, 0, -15) }, new[] { Q(-8, 6, -5), Q(-8, 6, 5), Q(7, 6, 5), Q(7, 6, -5) }, new Color(.25f, .33f, .18f)); m.Box(Q(8, 0, 0), new Vector3(1, 6.4f, 16), Concrete); m.Box(Q(8.6f, 0, 0), new Vector3(.3f, 4, 5), Dark); }
        }

        // ---------------------------------------------------------------- vehicles, one parked transport
        static void Vehicles(PropMesh m)
        {
            void Truck(float x, float z, float yaw, Color cab, Color body, bool tank, float len = 9)
            {
                m.at = Matrix4x4.TRS(new Vector3(x, 0, z), Quaternion.Euler(0, yaw, 0), Vector3.one);
                m.Box(new Vector3(0, .55f, 0), new Vector3(2.3f, .35f, len), Dark); m.Box(new Vector3(0, .9f, len * .5f - 1), new Vector3(2.5f, 1.9f, 2), cab); m.Box(new Vector3(0, 1.75f, len * .5f - .1f), new Vector3(2.2f, .8f, .3f), Glass); foreach (float s in new[] { -1f, 1f }) m.Box(new Vector3(1.26f * s, 1.75f, len * .5f - .9f), new Vector3(.06f, .75f, 1.1f), Glass);
                if (tank) { m.Lathe(new Vector3(0, 1.95f, -len * .5f + .1f), Vector3.forward, new[] { new Vector2(0, .05f), new Vector2(.05f, 1.0f), new Vector2(len - 2.8f, 1.0f), new Vector2(len - 2.75f, .05f) }, 14, body); m.Box(new Vector3(0, 2.9f, -1), new Vector3(.7f, .18f, len - 4), Dark); }
                else m.Box(new Vector3(0, .9f, -1.2f), new Vector3(2.5f, 2.2f, len - 2.7f), body);
                foreach (float s in new[] { -1f, 1f }) foreach (float q in new[] { len * .5f - 1.3f, -len * .5f + 1.2f, -len * .5f + 2.5f }) m.Lathe(new Vector3(1.0f * s, .5f, q), Vector3.right * s, new[] { new Vector2(0, .5f), new Vector2(.32f, .5f), new Vector2(.33f, .01f) }, 10, Dark);
                m.at = Matrix4x4.identity;
            }
            void Car(float x, float z, float yaw, Color k)
            {
                m.at = Matrix4x4.TRS(new Vector3(x, 0, z), Quaternion.Euler(0, yaw, 0), Vector3.one);
                m.Box(new Vector3(0, .35f, 0), new Vector3(1.8f, .62f, 4.4f), k); m.Hull(new[] { new Vector3(-.85f, .97f, -1.8f), new Vector3(-.85f, .97f, 1), new Vector3(.85f, .97f, 1), new Vector3(.85f, .97f, -1.8f) }, new[] { new Vector3(-.7f, 1.5f, -1.4f), new Vector3(-.7f, 1.5f, .3f), new Vector3(.7f, 1.5f, .3f), new Vector3(.7f, 1.5f, -1.4f) }, Glass);
                foreach (float s in new[] { -1f, 1f }) foreach (float q in new[] { -1.35f, 1.4f }) m.Lathe(new Vector3(.72f * s, .33f, q), Vector3.right * s, new[] { new Vector2(0, .33f), new Vector2(.2f, .33f), new Vector2(.21f, .01f) }, 8, Dark);
                m.at = Matrix4x4.identity;
            }
            void Tug(float x, float z, float yaw) { m.at = Matrix4x4.TRS(new Vector3(x, 0, z), Quaternion.Euler(0, yaw, 0), Vector3.one); m.Box(new Vector3(0, .35f, 0), new Vector3(2, .8f, 3.6f), Yellow); m.Box(new Vector3(0, 1.15f, -.6f), new Vector3(1.5f, .9f, 1.2f), Glass); m.Box(new Vector3(0, 2.05f, -.6f), new Vector3(1.6f, .1f, 1.4f), Yellow); m.Box(new Vector3(0, .3f, 3.6f), new Vector3(.12f, .12f, 3.6f), SignRed); foreach (float s in new[] { -.85f, .85f }) foreach (float q in new[] { -1.1f, 1.1f }) m.Lathe(new Vector3(s - .15f, .4f, q), Vector3.right, new[] { new Vector2(0, .01f), new Vector2(.01f, .4f), new Vector2(.3f, .4f), new Vector2(.31f, .01f) }, 10, Dark); m.at = Matrix4x4.identity; }
            void Cart(float x, float z, float yaw) { m.at = Matrix4x4.TRS(new Vector3(x, 0, z), Quaternion.Euler(0, yaw, 0), Vector3.one); m.Box(new Vector3(0, .35f, 0), new Vector3(1.4f, 1.1f, 2.4f), Olive); m.Box(new Vector3(0, 1.45f, .2f), new Vector3(1.0f, .15f, 1.2f), Dark); m.Box(new Vector3(.72f, .7f, .4f), new Vector3(.05f, .5f, .9f), White); m.Box(new Vector3(0, .1f, 0), new Vector3(1.6f, .28f, .4f), Dark); m.at = Matrix4x4.identity; }
            for (int i = 0; i < 4; i++) Truck(-309, 215 + i * 9, 90, i < 3 ? White : Olive, i < 3 ? White * .95f : Olive, true); Truck(-309, 380, 90, Olive, Olive, false); Truck(-309, 390, 90, Olive, Tan, false, 7.5f);
            Truck(-270, 917 + 10, 90, SignRed, SignRed, false, 10.5f); Truck(-270, 917 + 21, 90, SignRed, SignRed, true, 10.5f);
            Tug(-306, 176, 60); Tug(-306, 335, 100); Tug(-306, 500, 90); for (int i = 0; i < 5; i++) Cart(-311, 345 + i * 4, 90); for (int i = 0; i < 4; i++) Cart(-311, 510 + i * 4, 90);
            var body = new[] { White, Dark, new Color(.45f, .08f, .07f), new Color(.12f, .22f, .42f), new Color(.45f, .47f, .50f), Olive }; for (int r = 0; r < 2; r++) for (int i = 0; i < 15; i++) if ((i * 5 + r * 3) % 7 != 0) Car(-431 + r * 25, 916.5f + i * 3, r == 0 ? 90 : 270, body[(i * 11 + r * 4) % body.Length]);
            for (int i = 0; i < 4; i++) Car(-303, 846 + i * 3.2f, 90, body[i % 5]);
            Transport(m, new Vector3(-178, 0, 690), 90);
        }

        /// <summary>A twin-engine turboprop transport of no particular make, parked on the north stands.</summary>
        static void Transport(PropMesh m, Vector3 at, float yaw)
        {
            m.at = Matrix4x4.TRS(at, Quaternion.Euler(0, yaw, 0), Vector3.one); var grey = new Color(.50f, .53f, .55f);
            m.Lathe(new Vector3(0, 2.9f, 12.4f), Vector3.back, new[] { new Vector2(0, .02f), new Vector2(.35f, .75f), new Vector2(1.3f, 1.35f), new Vector2(2.9f, 1.72f), new Vector2(15.5f, 1.72f), new Vector2(20f, 1.15f), new Vector2(24.2f, .30f) }, 18, grey);
            m.Box(new Vector3(0, 3.75f, 10.75f), new Vector3(1.9f, .62f, .9f), Glass); for (int i = 0; i < 6; i++) foreach (float s in new[] { -1f, 1f }) m.Box(new Vector3(1.70f * s, 3.0f, 7 - i * 2.2f), new Vector3(.08f, .45f, .42f), Glass);
            foreach (float s in new[] { -1f, 1f })
            {
                Vector3[] W(float x0, float x1, float z0a, float z1a, float z0b, float z1b, float y0, float y1) { var q = new[] { new Vector3(x0, y0, z1a), new Vector3(x0, y0, z0a), new Vector3(x1, y1, z0b), new Vector3(x1, y1, z1b) }; return s > 0 ? q : new[] { V(q[3]), V(q[2]), V(q[1]), V(q[0]) }; }
                Vector3 V(Vector3 a) => new(-a.x, a.y, a.z);
                m.Hull(W(0, 13.4f, 3.6f, .6f, 3.0f, 1.3f, 4.35f, 4.55f), W(0, 13.4f, 3.4f, .7f, 2.9f, 1.4f, 4.80f, 4.68f), grey); m.Hull(W(0, 4.9f, -9.2f, -11.4f, -10.1f, -11.5f, 3.9f, 3.9f), W(0, 4.9f, -9.3f, -11.3f, -10.2f, -11.4f, 4.1f, 4.02f), grey);
                var e = new Vector3(4.4f * s, 4.25f, 5.3f); m.Lathe(e, Vector3.back, new[] { new Vector2(0, .05f), new Vector2(.55f, .32f), new Vector2(.6f, .52f), new Vector2(1.6f, .62f), new Vector2(4.6f, .36f), new Vector2(5f, .1f) }, 12, grey);
                for (int i = 0; i < 6; i++) { float a = i * Mathf.PI / 3 + .3f; var d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0); Vector3 o = Vector3.Cross(d, Vector3.forward) * .13f; m.Quad(e + d * .2f - o + Vector3.back * .4f, e + d * 1.95f - o + Vector3.back * .4f, e + d * 1.95f + o + Vector3.back * .45f, e + d * .2f + o + Vector3.back * .45f, Dark); m.Quad(e + d * .2f + o + Vector3.back * .45f, e + d * 1.95f + o + Vector3.back * .45f, e + d * 1.95f - o + Vector3.back * .4f, e + d * .2f - o + Vector3.back * .4f, Dark); }
                m.Box(new Vector3(1.75f * s, .9f, 1.2f), new Vector3(.9f, 1.4f, 4.6f), grey); foreach (float q in new[] { .4f, 1.9f }) m.Lathe(new Vector3(1.75f * s - .22f, .55f, q), Vector3.right, new[] { new Vector2(0, .01f), new Vector2(.01f, .55f), new Vector2(.43f, .55f), new Vector2(.44f, .01f) }, 12, Dark);
            }
            m.Hull(new[] { new Vector3(-.16f, 3.9f, -11.8f), new Vector3(-.16f, 3.9f, -7.4f), new Vector3(.16f, 3.9f, -7.4f), new Vector3(.16f, 3.9f, -11.8f) }, new[] { new Vector3(-.08f, 8.6f, -12.0f), new Vector3(-.08f, 8.6f, -10.4f), new Vector3(.08f, 8.6f, -10.4f), new Vector3(.08f, 8.6f, -12.0f) }, grey);
            m.Cylinder(new Vector3(0, .4f, 9.4f), .1f, .1f, 1.4f, 6, White); foreach (float s in new[] { -.3f, .1f }) m.Lathe(new Vector3(s, .4f, 9.4f), Vector3.right, new[] { new Vector2(0, .01f), new Vector2(.01f, .4f), new Vector2(.2f, .4f), new Vector2(.21f, .01f) }, 10, Dark);
            m.at = Matrix4x4.identity;
        }

        /// <summary>Fence on the land side, open at the gate.</summary>
        static void Fence(PropMesh o)
        {
            void Run(Vector2 a, Vector2 b)
            {
                Vector2 d = (b - a).normalized; float len = (b - a).magnitude, yaw = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg; int n = Mathf.Max(1, Mathf.RoundToInt(len / 15));
                for (int i = 0; i <= n; i++) { var p = a + d * (len * i / n); o.Box(new Vector3(p.x, 0, p.y), new Vector3(.12f, 2.6f, .12f), Sheet); }
                for (int i = 0; i < n; i += 4) { int k = Mathf.Min(4, n - i); var p = a + d * (len * (i + k * .5f) / n); foreach (float h in new[] { .15f, .9f, 1.65f, 2.4f }) o.Box(new Vector3(p.x, h, p.y), new Vector3(.05f, .06f, len * k / n), Sheet, yaw); }
            }
            Run(new Vector2(-548, -60), new Vector2(-548, 889)); Run(new Vector2(-548, 911), new Vector2(-548, 1760)); Run(new Vector2(-548, -60), new Vector2(-160, -60)); Run(new Vector2(-548, 1760), new Vector2(-160, 1760));
        }

        /// <summary>Glow points for every lamp on the field, floodlit apron, tower beacon. One mesh, one draw call.</summary>
        static void BuildAirfieldLights(Transform f)
        {
            var l = new List<GameContent.Lamp>(); Color warm = new(1f, .90f, .68f), white = new(1f, .95f, .85f), blue = new(.2f, .38f, 1f), green = new(.1f, 1f, .35f), red = new(1f, .12f, .08f);
            void Add(float x, float y, float z, Color c, float size, Vector3 facing = default, float period = 0, float lit = 0, float phase = 0, float path = 0, int flashes = 1) =>
                l.Add(new GameContent.Lamp { at = new Vector3(x, y, z), colour = c, size = size, facing = facing, period = period, lit = lit, phase = phase, pathAngle = path, flashes = flashes });
            AirfieldStandard.Lights(MainRunway(), l, (_, _) => { });
            for (int i = 0; i <= 50; i++) foreach (float s in new[] { -1f, 1f }) Add(-130 + 12.5f * s, .35f, -100 + i * 60, blue, .35f);
            for (int i = 0; i < 4; i++) for (int k = -1; k <= 1; k++) Add(-323.2f, 10.6f, 130 + i * 165 + k * 15, white, 1.5f, Vector3.right);
            for (int i = 0; i < 3; i++) for (int k = -2; k <= 2; k++) Add(-325.3f, 18f, 212.5f + i * 165 + k * .9f, white, 1.2f, Vector3.right);      // apron masts
            for (int i = 0; i < 6; i++) Add(-261.2f, 11.2f, 1060 + i * 110, warm, 1f, Vector3.right); for (int i = 0; i < 18; i++) Add(-478, 6f, 20 + i * 100, warm, .9f);      // shelters, road
            Add(-440, 32f, 1060, red, .9f); Add(-440, 34f, 640, red, .9f); foreach (float z in new[] { 170f, 2630f }) Add(72, 7.3f, z, red, .5f); foreach (float s in new[] { -34f, 34f }) for (int i = 0; i < 2; i++) Add(s, 1.8f, i == 0 ? 262 : 2538, new Color(1f, .75f, .2f), .5f);
            Add(-300, 43.3f, 800, red, 1.1f); Add(-300, 37.5f, 800, white, 4f, default, 5f, .14f, 0, flashes: 2); Add(-300, 37.5f, 800, green, 4f, default, 5f, .06f, .5f);      // two white, one green: a military field
            var g = Obj("Light Points", GameContent.LightMesh("Airfield_Lights", l.ToArray()), GameContent.LightMaterial(), f); g.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            foreach (var (z, x) in new[] { (60f, -300f), (290f, -318f), (540f, -318f) })      // floodlights on the hangar fronts, night only
            {
                var a = new GameObject("Apron Floodlight " + z).AddComponent<SceneLamp>(); a.transform.SetParent(f, false); a.transform.SetPositionAndRotation(new Vector3(x, 16, z), Quaternion.LookRotation(new Vector3(75, -16, z < 100 ? -8 : 0)));
                a.colour = new Color(1f, .90f, .72f); a.intensity = 4f; a.range = 230f; a.outerAngle = 55f; a.innerAngle = 12f; a.nightOnly = true; a.viewDistance = 6000f;
            }
        }
    }
}
