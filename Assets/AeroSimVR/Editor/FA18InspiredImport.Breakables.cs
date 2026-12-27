using System;
using System.Collections.Generic;
using System.Linq;
using AeroSimVR.Flight;
using UnityEditor;
using UnityEngine;

namespace AeroSimVR.Editor
{
    /// <summary>
    /// More break points without new models (2026-12-24): the import cuts slats, wing, fin and tail tips, radome, nose, tail,
    /// nozzles, intakes, LEX, spine, belly and engine covers out of the airframe meshes with planes. The skin stays closed
    /// while a part is on the jet, because both sides share the cut line. For every cut a ragged torn edge is prepared for the
    /// part and for the hole it leaves; it is only shown after the part has separated, so it costs nothing before that.
    /// </summary>
    public static partial class FA18InspiredImport
    {
        sealed class Cut
        {
            public string part, from; public Plane[] planes;
            public Cut(string part, string from, params Plane[] planes) { this.part = part; this.from = from; this.planes = planes; }
        }

        // Half-spaces in aircraft space (x right, y up, z forward); a point belongs to the part when it is on the positive side of all.
        static Plane Ahead(float z) => new(Vector3.forward, new Vector3(0, 0, z));
        static Plane Behind(float z) => new(Vector3.back, new Vector3(0, 0, z));
        static Plane Above(float y) => new(Vector3.up, new Vector3(0, y, 0));
        static Plane Below(float y) => new(Vector3.down, new Vector3(0, y, 0));
        static Plane Outside(float side, float x) => new(Vector3.right * side, new Vector3(side * x, 0, 0));
        static Plane Inside(float side, float x) => new(Vector3.left * side, new Vector3(side * x, 0, 0));

        /// <summary>Everything above the lower skin of the F/A-18 wing: keeps the pylons whole when the slat is cut.</summary>
        static Plane AboveWing(float side) => new(new Vector3(side * 0.0787f, 1f, 0f).normalized, new Vector3(side * 1.15f, 0.145f, 0f));

        static MeshFilter Skin(Transform root, string name) =>
            root.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(m => m.name == name) ?? throw new InvalidOperationException("Model is missing mesh part " + name);

        /// <summary>Most forward point of a part on a slice across an axis (0 = x, 1 = y), in aircraft space.</summary>
        static float FrontAt(Transform root, MeshFilter mf, int axis, float at)
        {
            var v = mf.sharedMesh.vertices.Select(q => root.InverseTransformPoint(mf.transform.TransformPoint(q))).ToArray(); var t = mf.sharedMesh.triangles; float best = float.NegativeInfinity;
            for (int k = 0; k < t.Length; k += 3)
                for (int e = 0; e < 3; e++)
                {
                    Vector3 a = v[t[k + e]], b = v[t[k + (e + 1) % 3]]; float da = a[axis] - at, db = b[axis] - at;
                    if (da * db > 0f || Mathf.Approximately(da, db)) continue;
                    best = Mathf.Max(best, Mathf.Lerp(a.z, b.z, da / (da - db)));
                }
            if (float.IsNegativeInfinity(best)) throw new InvalidOperationException($"{mf.name} has no slice at {at}");
            return best;
        }

        /// <summary>Everything ahead of the leading edge moved back by a depth: the slat.</summary>
        static Plane SlatLine(Transform root, MeshFilter wing, float side, float x0, float x1, float depth)
        {
            Vector3 a = new(side * x0, 0f, FrontAt(root, wing, 0, side * x0) - depth), b = new(side * x1, 0f, FrontAt(root, wing, 0, side * x1) - depth);
            var n = Vector3.Cross(b - a, Vector3.up).normalized; if (n.z < 0f) n = -n;
            return new Plane(n, a);
        }

        /// <summary>Everything ahead of the rudder hinge (plus a margin).</summary>
        static Plane AheadOfRudder(Transform root, MeshFilter rudder, float y0, float y1)
        {
            Vector3 a = new(0f, y0, FrontAt(root, rudder, 1, y0) + 0.05f), b = new(0f, y1, FrontAt(root, rudder, 1, y1) + 0.05f);
            var n = Vector3.Cross(b - a, Vector3.right).normalized; if (n.z < 0f) n = -n;
            return new Plane(n, a);
        }

        /// <summary>Cuts the extra parts of the current aircraft. Runs before colliders, parts and lights are fitted.</summary>
        static void SplitParts(GameObject root)
        {
            var rt = root.transform; bool raptor = spec.glassCockpit; var cuts = new List<Cut>();
            if (!raptor) { cuts.Add(new Cut("Jet_Tail", "Jet_Fuselage", Behind(-4.35f))); cuts.Add(new Cut("Jet_Nose", "Jet_Fuselage", Ahead(6.5f))); }
            cuts.Add(new Cut("Jet_Radome", "Jet_Nose", Ahead(raptor ? 7.35f : 7.65f)));
            foreach (var (tag, s) in new[] { ("L", -1f), ("R", 1f) })
            {
                if (raptor)
                {
                    cuts.Add(new Cut("EngineDeck_" + tag, "Jet_Tail", Above(0.15f), Outside(s, 0.10f), Inside(s, 1.12f), Behind(-4.75f), Ahead(-6.25f)));
                    cuts.Add(new Cut("Intake_" + tag, "Jet_Fuselage", Outside(s, 0.95f), Below(0.11f), Ahead(1.85f)));
                    cuts.Add(new Cut("Lex_" + tag, "Jet_Fuselage", Outside(s, 0.95f), Above(0.11f), Ahead(0.02f), Behind(3.6f)));
                }
                else
                {
                    cuts.Add(new Cut("Nozzle_" + tag, "Jet_Tail", Behind(-7.46f), Outside(s, 0f)));
                    cuts.Add(new Cut("EngineDeck_" + tag, "Jet_Tail", Above(0.2f), Outside(s, 0.12f), Inside(s, 0.70f), Behind(-4.6f), Ahead(-7.0f)));
                    cuts.Add(new Cut("Intake_" + tag, "Jet_Fuselage", Outside(s, 0.64f), Below(0.225f), Ahead(-0.35f), Behind(1.80f)));
                    cuts.Add(new Cut("Lex_" + tag, "Jet_Fuselage", Outside(s, 0.68f), Above(0.20f), Ahead(0.2f), Behind(4.6f)));
                }
                MeshFilter wing = Skin(rt, "Jet_Wing_" + tag), fold = Skin(rt, "WingFold_" + tag), rudder = Skin(rt, "Rudder_" + tag);
                float tip = raptor ? 6.00f : 6.18f, finCut = raptor ? 2.10f : 2.20f;
                cuts.Add(new Cut("WingTip_" + tag, "WingFold_" + tag, Outside(s, tip)));
                cuts.Add(new Cut("Slat_" + tag, "Jet_Wing_" + tag, raptor ? new[] { SlatLine(rt, wing, s, 2.6f, 4.1f, 0.38f), Outside(s, 2.35f) } : new[] { SlatLine(rt, wing, s, 2.75f, 4.4f, 0.38f), Outside(s, 2.1f), AboveWing(s) }));
                cuts.Add(new Cut("SlatOuter_" + tag, "WingFold_" + tag, raptor ? new[] { SlatLine(rt, fold, s, 4.4f, tip - 0.15f, 0.30f) } : new[] { SlatLine(rt, fold, s, 5.0f, tip - 0.15f, 0.30f), AboveWing(s) }));
                cuts.Add(new Cut("FinTip_" + tag, "Jet_Fin_" + tag, raptor ? new[] { Above(finCut), AheadOfRudder(rt, rudder, finCut, 2.60f) } : new[] { Above(finCut) }));      // the F/A-18 rudder ends below the tip
                cuts.Add(new Cut("StabTip_" + tag, "Stabilator_" + tag, Outside(s, raptor ? 3.55f : 3.20f)));
            }
            cuts.Add(raptor ? new Cut("Jet_Spine", "Jet_Fuselage", Above(0.5f), Outside(1f, -0.7f), Inside(1f, 0.7f), Ahead(-2.5f), Behind(2.2f))
                            : new Cut("Jet_Spine", "Jet_Fuselage", Above(0.45f), Outside(1f, -0.55f), Inside(1f, 0.55f), Ahead(-4.2f), Behind(1.15f)));
            cuts.Add(raptor ? new Cut("BellyPanel", "Jet_Fuselage", Below(-0.6f), Outside(1f, -0.7f), Inside(1f, 0.7f), Ahead(-4.35f), Behind(-2.8f))
                            : new Cut("BellyPanel", "Jet_Fuselage", Below(-0.6f), Outside(1f, -0.5f), Inside(1f, 0.5f), Ahead(-2.6f), Behind(1.0f)));
            var pieces = new Dictionary<MeshFilter, Mesh>();
            foreach (var c in cuts) Split(rt, c, pieces);
            foreach (var kv in pieces) kv.Key.sharedMesh = Store(kv.Value, spec.name + "_" + kv.Key.name);
            if (!raptor) foreach (var tag in new[] { "L", "R" }) Find(rt, "WingtipRail_" + tag).SetParent(Find(rt, "WingTip_" + tag), true);
        }

        /// <summary>Saves a cut mesh; the headset needs no copy in main memory.</summary>
        static Mesh Store(Mesh m, string file)
        {
            var saved = JetAssets.SaveMesh(m, file); var so = new SerializedObject(saved); so.FindProperty("m_IsReadable").boolValue = false; so.ApplyModifiedPropertiesWithoutUndo();
            return saved;
        }

        struct Corner { public Vector3 p, n; public Vector4 t; public Vector2 uv; }

        /// <summary>Moves the triangles inside the cut's planes to a new child of the source part, clipping those on the border.</summary>
        static void Split(Transform root, Cut cut, Dictionary<MeshFilter, Mesh> pieces)
        {
            var src = Skin(root, cut.from); var mesh = src.sharedMesh; var x = root.worldToLocalMatrix * src.transform.localToWorldMatrix;
            Vector3[] p = mesh.vertices, n = mesh.normals; var g = mesh.tangents; var uv = mesh.uv; var tri = mesh.triangles;
            if (mesh.subMeshCount != 1) throw new InvalidOperationException(cut.from + " has more than one material");
            var inside = new PieceBuilder(); var rest = new PieceBuilder();
            float D(Plane q, Vector3 local) { float d = q.GetDistanceToPoint(x.MultiplyPoint3x4(local)); return Mathf.Abs(d) < 2e-4f ? 0f : d; }
            for (int k = 0; k < tri.Length; k += 3)
            {
                var poly = new List<Corner>(); for (int e = 0; e < 3; e++) { int i = tri[k + e]; poly.Add(new Corner { p = p[i], n = n[i], t = g[i], uv = uv[i] }); }
                var whole = poly; var outside = new List<List<Corner>>();      // a triangle that misses the region stays in one piece
                foreach (var plane in cut.planes)
                {
                    var keep = new List<Corner>(); var off = new List<Corner>();
                    for (int e = 0; e < poly.Count; e++)
                    {
                        Corner a = poly[e], b = poly[(e + 1) % poly.Count]; float da = D(plane, a.p), db = D(plane, b.p);
                        if (da >= 0f) keep.Add(a); if (da <= 0f) off.Add(a);
                        if (da * db >= 0f) continue;
                        // always from the same end, so that neighbours that share this edge get exactly the same point
                        bool swap = Later(a.p, b.p); if (swap) { (a, b) = (b, a); (da, db) = (db, da); }
                        float u = da / (da - db);
                        var m = new Corner { p = Vector3.Lerp(a.p, b.p, u), n = Vector3.Lerp(a.n, b.n, u).normalized, uv = Vector2.Lerp(a.uv, b.uv, u) };
                        var tg = Vector3.Lerp(a.t, b.t, u).normalized; m.t = new Vector4(tg.x, tg.y, tg.z, a.t.w); keep.Add(m); off.Add(m);
                    }
                    if (keep.Count >= 3 && poly.Any(c => D(plane, c.p) > 0f)) { if (off.Count >= 3 && poly.Any(c => D(plane, c.p) < 0f)) outside.Add(off); poly = keep; }
                    else { poly = null; break; }
                }
                if (poly != null) { inside.Add(poly); foreach (var o in outside) rest.Add(o); } else rest.Add(whole);
            }
            if (inside.Triangles < 4 || rest.Triangles < 4) throw new InvalidOperationException($"{spec.name}: cut {cut.part} from {cut.from} gives {inside.Triangles}/{rest.Triangles} triangles");
            var go = new GameObject(cut.part); go.transform.SetParent(src.transform, false); go.layer = src.gameObject.layer;
            var mf = go.AddComponent<MeshFilter>(); mf.sharedMesh = pieces[mf] = inside.Build(cut.part);
            var from = src.GetComponent<MeshRenderer>(); var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterials = from.sharedMaterials; mr.shadowCastingMode = from.shadowCastingMode; mr.receiveShadows = from.receiveShadows;
            src.sharedMesh = pieces[src] = rest.Build(cut.from);
        }

        static bool Later(Vector3 a, Vector3 b) => a.x != b.x ? a.x > b.x : a.y != b.y ? a.y > b.y : a.z > b.z;

        sealed class PieceBuilder
        {
            readonly List<Vector3> v = new(), n = new(); readonly List<Vector4> g = new(); readonly List<Vector2> uv = new(); readonly List<int> tri = new();
            readonly Dictionary<Corner, int> known = new();
            public int Triangles => tri.Count / 3;
            int Index(Corner c) { if (known.TryGetValue(c, out int i)) return i; known[c] = i = v.Count; v.Add(c.p); n.Add(c.n); g.Add(c.t); uv.Add(c.uv); return i; }
            public void Add(List<Corner> poly)
            {
                for (int i = 1; i + 1 < poly.Count; i++)
                {
                    if (Vector3.Cross(poly[i].p - poly[0].p, poly[i + 1].p - poly[0].p).sqrMagnitude < 1e-14f) continue;
                    tri.Add(Index(poly[0])); tri.Add(Index(poly[i])); tri.Add(Index(poly[i + 1]));
                }
            }
            public Mesh Build(string name)
            {
                var m = new Mesh { name = name }; m.SetVertices(v); m.SetNormals(n); m.SetTangents(g); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateBounds(); m.Optimize(); return m;
            }
        }

        // ------------------------------------------------------------------ torn edges
        static (int, int, int) Key(Vector3 p) => (Mathf.RoundToInt(p.x * 500f), Mathf.RoundToInt(p.y * 500f), Mathf.RoundToInt(p.z * 500f));

        /// <summary>Open border edges of a mesh in aircraft space.</summary>
        static List<(Vector3 a, Vector3 b)> Border(Transform root, MeshFilter mf)
        {
            var v = mf.sharedMesh.vertices.Select(q => root.InverseTransformPoint(mf.transform.TransformPoint(q))).ToArray(); var t = mf.sharedMesh.triangles;
            var count = new Dictionary<((int, int, int), (int, int, int)), (int n, Vector3 a, Vector3 b)>();
            for (int k = 0; k < t.Length; k += 3)
                for (int e = 0; e < 3; e++)
                {
                    Vector3 a = v[t[k + e]], b = v[t[k + (e + 1) % 3]]; var ka = Key(a); var kb = Key(b); if (ka.Equals(kb)) continue;
                    var key = ka.CompareTo(kb) < 0 ? (ka, kb) : (kb, ka); count[key] = count.TryGetValue(key, out var o) ? (o.n + 1, o.a, o.b) : (1, a, b);
                }
            return count.Values.Where(o => o.n == 1).Select(o => (o.a, o.b)).ToList();
        }

        /// <summary>
        /// The torn section between a part and what it is mounted on: the border both meshes share, closed by dark structure
        /// and fringed with bent skin. Two versions, in the local space of the part and of its host.
        /// </summary>
        /// <summary>The outline of a part where a plane crosses it (aircraft space).</summary>
        static List<(Vector3 a, Vector3 b)> Slice(Transform root, MeshFilter mf, Plane plane)
        {
            var v = mf.sharedMesh.vertices.Select(q => root.InverseTransformPoint(mf.transform.TransformPoint(q))).ToArray(); var t = mf.sharedMesh.triangles; var list = new List<(Vector3, Vector3)>();
            for (int k = 0; k < t.Length; k += 3)
            {
                var hit = new List<Vector3>();
                for (int e = 0; e < 3; e++)
                {
                    Vector3 a = v[t[k + e]], b = v[t[k + (e + 1) % 3]]; float da = plane.GetDistanceToPoint(a), db = plane.GetDistanceToPoint(b);
                    if (da * db < 0f) hit.Add(Vector3.Lerp(a, b, da / (da - db)));
                }
                if (hit.Count == 2) list.Add((hit[0], hit[1]));
            }
            return list;
        }

        /// <summary>Torn roots of the panels that were modelled as parts of their own and only touch the body: outline at the skin.</summary>
        static bool TornRoot(Transform root, MeshFilter part, MeshFilter host, out Mesh onPart, out Mesh onHost)
        {
            onPart = onHost = null; bool raptor = spec.glassCockpit; float s = part.name.EndsWith("_L") ? -1f : 1f; string n = part.name.TrimEnd('L', 'R').TrimEnd('_');
            Plane? at = n switch
            {
                "Jet_Wing" => Outside(s, raptor ? 2.24f : 1.42f), "WingFold" => Outside(s, raptor ? 4.32f : 4.67f), "Stabilator" => Outside(s, raptor ? 2.02f : 1.30f),
                "Jet_Fin" => Above(raptor ? 0.42f : 0.46f), "Jet_Nose" => Ahead(6.41f), "Jet_Tail" => Behind(raptor ? -4.56f : -4.39f), "Nozzle" => Behind(-7.50f), _ => null,
            };
            if (at == null) return false;
            var edges = Slice(root, part, at.Value); if (edges.Count < 3) return false;
            Vector3 centre = root.InverseTransformPoint(part.transform.TransformPoint(part.sharedMesh.bounds.center));
            onHost = Store(Ragged(root, host.transform, edges, centre, 1f), spec.name + "_Hole_" + part.name);
            if (n is "Jet_Nose" or "Jet_Tail") onPart = Store(Ragged(root, part.transform, edges, centre, -1f), spec.name + "_Torn_" + part.name);
            return true;
        }

        static bool TornEdges(Transform root, MeshFilter part, MeshFilter host, out Mesh onPart, out Mesh onHost)
        {
            onPart = onHost = null;
            var there = new HashSet<(int, int, int)>(Border(root, host).SelectMany(e => new[] { Key(e.a), Key(e.b) }));
            bool Shared(Vector3 p) { var k = Key(p); for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) for (int l = -1; l <= 1; l++) if (there.Contains((k.Item1 + i, k.Item2 + j, k.Item3 + l))) return true; return false; }
            var edges = Border(root, part).Where(e => Shared(e.a) && Shared(e.b)).ToList();
            if (edges.Count < 3) return TornRoot(root, part, host, out onPart, out onHost);
            Vector3 partCentre = root.InverseTransformPoint(part.transform.TransformPoint(part.sharedMesh.bounds.center));
            onPart = Store(Ragged(root, part.transform, edges, partCentre, -1f), spec.name + "_Torn_" + part.name);
            onHost = Store(Ragged(root, host.transform, edges, partCentre, 1f), spec.name + "_Hole_" + part.name);
            return true;
        }

        static Mesh Ragged(Transform root, Transform space, List<(Vector3 a, Vector3 b)> edges, Vector3 partCentre, float sign)
        {
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>(); var rng = new System.Random(edges.Count * 7919 + (sign > 0 ? 1 : 0));
            var length = edges.Sum(e => (e.b - e.a).magnitude); var centre = edges.Aggregate(Vector3.zero, (s, e) => s + (e.a + e.b) * 0.5f * (e.b - e.a).magnitude) / Mathf.Max(length, 1e-4f);
            Color dark = new(0.035f, 0.035f, 0.04f), structure = new(0.13f, 0.125f, 0.11f), metal = new(0.42f, 0.43f, 0.45f), burnt = new(0.10f, 0.095f, 0.09f);
            Vector3 outward = (partCentre - centre).normalized * sign;
            void Tri(Vector3 p, Vector3 q, Vector3 r, Color cp, Color cq, Color cr)
            { foreach (var (o, k) in new[] { (p, cp), (q, cq), (r, cr) }) { t.Add(v.Count); v.Add(space.InverseTransformPoint(root.TransformPoint(o))); c.Add(k); } }
            void Both(Vector3 p, Vector3 q, Vector3 r, Color cp, Color cq, Color cr) { Tri(p, q, r, cp, cq, cr); Tri(p, r, q, cp, cr, cq); }
            foreach (var (a, b) in edges)
            {
                int steps = Mathf.Clamp(Mathf.CeilToInt((b - a).magnitude / 0.16f), 1, 24); float last = Teeth(a);
                for (int i = 0; i < steps; i++)
                {
                    Vector3 p = Vector3.Lerp(a, b, i / (float)steps), q = Vector3.Lerp(a, b, (i + 1f) / steps); float next = i + 1 == steps ? Teeth(b) : 0.015f + (float)rng.NextDouble() * 0.11f;
                    Vector3 pt = p + outward * last, qt = q + outward * next; last = next;
                    Both(p, q, qt, metal, metal, burnt); Both(p, qt, pt, metal, burnt, burnt);
                    Both(p, q, centre - outward * 0.03f, structure, i % 3 == 0 ? structure : dark, dark);
                }
            }
            // the same height at a shared corner from both sides, so that the fringe has no gaps there
            float Teeth(Vector3 p) { var k = Key(p); return 0.015f + 0.11f * Mathf.Repeat(k.Item1 * 0.317f + k.Item2 * 0.713f + k.Item3 * 0.173f, 1f); }
            var m = new Mesh { name = "Torn" }; m.SetVertices(v); m.SetColors(c); m.SetUVs(0, new List<Vector2>(new Vector2[v.Count])); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds(); return m;
        }
    }
}
