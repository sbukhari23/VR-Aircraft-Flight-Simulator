using System;
using System.Collections.Generic;
using System.Linq;
using AeroSimVR.Flight;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace AeroSimVR.Editor
{
    /// <summary>Collects boxes, cylinders and cones into one vertex-coloured mesh.</summary>
    public sealed class PropMesh
    {
        public readonly List<Vector3> v = new(), n = new(); public readonly List<Color> c = new(); public readonly List<int> t = new();
        public Matrix4x4 at = Matrix4x4.identity;
        public int Triangles => t.Count / 3;

        void Face(Color k, params Vector3[] p)
        {
            var nn = Vector3.Cross(p[1] - p[0], p[2] - p[0]).normalized; int i = v.Count;
            foreach (var q in p) { v.Add(at.MultiplyPoint3x4(q)); n.Add(at.MultiplyVector(nn).normalized); c.Add(k); }
            for (int j = 1; j + 1 < p.Length; j++) { t.Add(i); t.Add(i + j); t.Add(i + j + 1); }
        }

        /// <summary>Box from its base centre.</summary>
        public void Box(Vector3 b, Vector3 s, Color k, float yaw = 0f)
        {
            var q = Quaternion.Euler(0, yaw, 0); Vector3 P(float x, float y, float z) => b + q * new Vector3(x * s.x * .5f, y * s.y, z * s.z * .5f);
            Face(k, P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1)); Face(k, P(-1, 0, -1), P(1, 0, -1), P(1, 0, 1), P(-1, 0, 1));
            Face(k, P(-1, 0, -1), P(-1, 1, -1), P(1, 1, -1), P(1, 0, -1)); Face(k, P(1, 0, 1), P(1, 1, 1), P(-1, 1, 1), P(-1, 0, 1));
            Face(k, P(-1, 0, 1), P(-1, 1, 1), P(-1, 1, -1), P(-1, 0, -1)); Face(k, P(1, 0, -1), P(1, 1, -1), P(1, 1, 1), P(1, 0, 1));
        }

        public void Tri(Vector3 a, Vector3 b, Vector3 e, Color k) => Face(k, a, b, e);
        public void Quad(Vector3 a, Vector3 b, Vector3 e, Vector3 d, Color k) => Face(k, a, b, e, d);

        /// <summary>Solid between two four-cornered outlines, both clockwise seen from above (roofs, wedges, wings).</summary>
        public void Hull(Vector3[] low, Vector3[] high, Color k)
        {
            Face(k, high); Face(k, low[3], low[2], low[1], low[0]);
            for (int i = 0; i < 4; i++) { int j = (i + 1) % 4; if ((high[i] - high[j]).sqrMagnitude < 1e-8f && (low[i] - low[j]).sqrMagnitude < 1e-8f) continue; if ((high[i] - high[j]).sqrMagnitude < 1e-8f) Face(k, low[i], high[i], low[j]); else Face(k, low[i], high[i], high[j], low[j]); }
        }

        /// <summary>Tapered cylinder along +Y (r1 = 0 gives a cone).</summary>
        public void Cylinder(Vector3 b, float r0, float r1, float h, int sides, Color k, bool cap = true)
        {
            Vector3 P(int i, float r, float y) { float a = i * Mathf.PI * 2f / sides; return b + new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r); }
            for (int i = 0; i < sides; i++)
                if (r1 > 0f) Face(k, P(i, r0, 0), P(i, r1, h), P(i + 1, r1, h), P(i + 1, r0, 0)); else Face(k, P(i, r0, 0), b + Vector3.up * h, P(i + 1, r0, 0));
            if (cap && r1 > 0f) Face(k, Enumerable.Range(0, sides).Select(i => P(sides - i, r1, h)).ToArray());
        }

        /// <summary>Smooth body of revolution; the profile is (distance along the axis, radius) and is seen from outside.</summary>
        public void Lathe(Vector3 origin, Vector3 axis, Vector2[] profile, int sides, Color k)
        {
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) < .9f ? Vector3.up : Vector3.forward).normalized, w = Vector3.Cross(axis, u);
            for (int j = 0; j + 1 < profile.Length; j++)
            {
                Vector2 d = (profile[j + 1] - profile[j]).normalized; int b = v.Count;
                for (int i = 0; i <= sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides; Vector3 r = u * Mathf.Cos(a) + w * Mathf.Sin(a), nn = (r * d.x - axis * d.y).normalized;
                    foreach (var q in new[] { profile[j], profile[j + 1] }) { v.Add(at.MultiplyPoint3x4(origin + axis * q.x + r * q.y)); n.Add(at.MultiplyVector(nn).normalized); c.Add(k); }
                    if (i < sides) { int e = b + i * 2; t.AddRange(new[] { e, e + 2, e + 1, e + 1, e + 2, e + 3 }); }
                }
            }
        }

        public void Disc(Vector3 p, Vector3 axis, float r, int sides, Color k)
        {
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) < .9f ? Vector3.up : Vector3.forward).normalized, w = Vector3.Cross(axis, u);
            Face(k, Enumerable.Range(0, sides).Select(i => { float a = i * Mathf.PI * 2f / sides; return p + (u * Mathf.Cos(a) + w * Mathf.Sin(a)) * r; }).ToArray());
        }

        public void Rod(Vector3 a, Vector3 b, float r, int sides, Color k) => Lathe(a, (b - a).normalized, new[] { new Vector2(0, r), new Vector2((b - a).magnitude, r) }, sides, k);

        public Mesh Build(string name)
        {
            var m = new Mesh { name = name }; if (v.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(v); m.SetNormals(n); m.SetColors(c); m.SetTriangles(t, 0); m.RecalculateBounds(); m.UploadMeshData(false);
            return m;
        }
    }

    /// <summary>Generated assets shared by both aircraft: effect materials, lamps, exhaust plumes, vapour trails.</summary>
    public static class JetAssets
    {
        public const string Dir = ProjectSetup.Root + "/Art/Effects";

        public static Material Mat(string name, string shader, Action<Material> setup)
        {
            ProjectSetup.Folder(Dir);
            string path = Dir + "/" + name + ".mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var s = Shader.Find(shader) ?? throw new InvalidOperationException("Missing shader " + shader);
            if (m == null) { m = new Material(s) { name = name }; AssetDatabase.CreateAsset(m, path); }
            m.shader = s; setup?.Invoke(m); EditorUtility.SetDirty(m);
            return m;
        }

        public static Texture2D Tex(string file, bool repeat, bool alpha)
        {
            string path = Dir + "/" + file + ".png";
            var ti = (TextureImporter)AssetImporter.GetAtPath(path) ?? throw new InvalidOperationException("Missing texture " + path);
            var wrap = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            if (repeat && ti.textureCompression != TextureImporterCompression.Uncompressed) { ti.textureCompression = TextureImporterCompression.Uncompressed; ti.wrapMode = TextureWrapMode.Mirror; }   // compression blocks showed up as square clouds
            if (ti.wrapMode != wrap || ti.sRGBTexture == repeat || ti.alphaIsTransparency != alpha)
            { ti.wrapMode = wrap; ti.sRGBTexture = !repeat; ti.alphaIsTransparency = alpha; ti.mipmapEnabled = true; ti.SaveAndReimport(); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static void Blend(Material m, BlendMode src, BlendMode dst, float lit, float fogKeep, string tex)
        {
            m.SetFloat("_Src", (float)src); m.SetFloat("_Dst", (float)dst); m.SetFloat("_ZW", 0f); m.SetFloat("_Lit", lit); m.SetFloat("_FogKeep", fogKeep);
            if (tex != null) m.SetTexture("_BaseMap", Tex(tex, false, true));
        }

        public static Material GlowMaterial() => Mat("FX_Glow", "AeroSim/FX", m => { Blend(m, BlendMode.SrcAlpha, BlendMode.One, 0f, 0f, "FX_Glow"); m.SetColor("_Tint", new Color(1.6f, 1.6f, 1.6f, 1f)); });
        public static Material SmokeMaterial() => Mat("FX_Smoke", "AeroSim/FX", m => Blend(m, BlendMode.SrcAlpha, BlendMode.OneMinusSrcAlpha, 1f, 1f, "FX_Smoke"));
        public static Material TrailMaterial() => Mat("FX_Trail", "AeroSim/FX", m => { Blend(m, BlendMode.SrcAlpha, BlendMode.OneMinusSrcAlpha, 1f, 1f, null); m.SetFloat("_NearFade", 45f); });      // no pale wedges when flying through smoke
        public static Material PlumeMaterial() => Mat("FX_Plume", "AeroSim/FX", m => { Blend(m, BlendMode.SrcAlpha, BlendMode.One, 0f, 0f, null); m.SetColor("_Tint", new Color(1.5f, 1.5f, 1.5f, 1f)); });
        /// <summary>Boards that lie over the cockpit (pause).</summary>
        public static Material BoardMaterial() => Mat("UI_Board", "AeroSim/FX", m => { Blend(m, BlendMode.SrcAlpha, BlendMode.OneMinusSrcAlpha, 0f, 1f, null); m.SetFloat("_ZT", 8f); m.renderQueue = 4001; });
        public static Material VisorMaterial() => Mat("UI_Visor", "AeroSim/Visor", null);
        public static Material DisplayMaterial() => Mat("MFD_Tactical", "AeroSim/FX", m => { Blend(m, BlendMode.One, BlendMode.Zero, 0f, 1f, null); m.SetFloat("_ZW", 0f); m.SetFloat("_Bias", -2f); m.renderQueue = 2450; /* no depth writes: shapes layer in drawing order */ });
        public static Material LightMaterial() => Mat("FX_LightPoints", "AeroSim/LightPoints", null);
        public static Material FormationMaterial() => Mat("FX_Formation", "AeroSim/FX", m => { Blend(m, BlendMode.One, BlendMode.Zero, 0f, 0f, null); m.SetColor("_Tint", new Color(0.42f, 0.95f, 0.55f, 1f)); m.renderQueue = 2460; });
        public struct Lamp
        {
            public Vector3 at, facing; public Color colour; public float size, period, lit, phase, pathAngle; public int flashes;
        }

        /// <summary>Lamps for the AeroSim/LightPoints shader, two triangles each.</summary>
        public static Mesh LightMesh(string file, params Lamp[] lamps)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color>(); var a = new List<Vector4>(); var b = new List<Vector4>(); var t = new List<int>();
            foreach (var l in lamps)
            {
                int k = v.Count;
                foreach (var q in new[] { new Vector2(-1, -1), new Vector2(-1, 1), new Vector2(1, 1), new Vector2(1, -1) })
                { v.Add(l.at); n.Add(l.facing); c.Add(l.colour); a.Add(new Vector4(q.x, q.y, l.size, l.period)); b.Add(new Vector4(l.lit, l.phase, l.pathAngle, Mathf.Max(1, l.flashes))); }
                t.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
            }
            var m = new Mesh { name = file }; m.SetVertices(v); m.SetNormals(n); m.SetColors(c); m.SetUVs(0, a); m.SetUVs(1, b); m.SetTriangles(t, 0); m.RecalculateBounds();
            var box = m.bounds; box.Expand(lamps.Length > 6 ? 60f : lamps.Max(l => l.size) * 2f); m.bounds = box;      // room for the glow; the airfield's grow with range
            return SaveMesh(m, file);
        }

        public static Material PropMaterial() => Mat("World_Props", "AeroSim/Props", null);

        /// <summary>Replaces (or adds) a mesh in a container asset, keeping its file id so references survive.</summary>
        public static Mesh SaveMesh(Mesh m, string file)
        {
            ProjectSetup.Folder(Dir); m.name = file;      // Unity warns when the object and file names differ
            string path = Dir + "/" + file + ".asset"; var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (old == null) { AssetDatabase.CreateAsset(m, path); return m; }
            EditorUtility.CopySerialized(m, old); old.name = m.name; EditorUtility.SetDirty(old); return old;
        }

        static GameObject Holder(string name, Mesh mesh, params Material[] mats)
        {
            var g = new GameObject(name); g.AddComponent<MeshFilter>().sharedMesh = mesh; g.AddComponent<MeshRenderer>().sharedMaterials = mats; return g;
        }

        static Mesh PlumeMesh()
        {
            // unit plume along -Z: bright blue-white core at the nozzle fading to orange and nothing at the tip
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>(); const int s = 8;
            var rings = new[] { (0f, 1f, new Color(.55f, .65f, 1f, .75f)), (.18f, 1.05f, new Color(.75f, .6f, .85f, .55f)), (.55f, .7f, new Color(1f, .5f, .2f, .28f)), (1f, .12f, new Color(1f, .35f, .1f, 0f)) };
            foreach (var (z, r, k) in rings) for (int i = 0; i < s; i++) { float a = i * Mathf.PI * 2f / s; v.Add(new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, -z)); c.Add(k); }
            for (int j = 0; j < 3; j++) for (int i = 0; i < s; i++) { int a = j * s + i, b = j * s + (i + 1) % s; t.AddRange(new[] { a, a + s, b, b, a + s, b + s }); }
            var m = new Mesh { name = "Plume" }; m.SetVertices(v); m.SetColors(c); m.SetUVs(0, v.Select(_ => Vector2.zero).ToList()); m.SetTriangles(t, 0); m.RecalculateBounds();
            return SaveMesh(m, "Plume_Mesh");
        }

        public static Transform[] AddPlumes(Transform parent, FA18InspiredImport.AircraftSpec s)
        {
            var mesh = PlumeMesh(); var mat = PlumeMaterial();
            return new[] { 1f, -1f }.Select(side =>
            {
                var pivot = new GameObject("Plume_" + (side > 0 ? "L" : "R")).transform; pivot.SetParent(parent, false);
                pivot.localPosition = new Vector3(-s.enginePoint.x * side, s.enginePoint.z, -s.enginePoint.y);
                var g = Holder("Flame", mesh, mat); g.transform.SetParent(pivot, false); g.transform.localScale = new Vector3(s.plumeRadius, s.plumeRadius * (s.bayDoors ? .75f : 1f), s.plumeLength);
                var r = g.GetComponent<MeshRenderer>(); r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
                pivot.gameObject.SetActive(false);
                return pivot;
            }).ToArray();
        }

        public static (TrailRenderer[], TrailRenderer[]) AddTrails(Transform parent, FA18InspiredImport.AircraftSpec s)
        {
            TrailRenderer Make(string name, Vector3 p, float time, float w0, float w1, float alpha, float step)
            {
                var g = new GameObject(name); g.transform.SetParent(parent, false); g.transform.localPosition = p;
                var t = g.AddComponent<TrailRenderer>(); t.sharedMaterial = TrailMaterial(); t.time = time; t.minVertexDistance = step; t.emitting = false;
                t.widthCurve = new AnimationCurve(new Keyframe(0, w0), new Keyframe(1, w1)); t.startColor = new Color(1, 1, 1, alpha); t.endColor = new Color(1, 1, 1, 0);
                t.shadowCastingMode = ShadowCastingMode.Off; t.receiveShadows = false;
                return t;
            }
            Vector3 tip = s.wingTip, eng = new(s.enginePoint.x, s.enginePoint.z, -s.enginePoint.y - 14f);
            Vector3 Mirror(Vector3 q) => new(-q.x, q.y, q.z);
            return (new[] { Make("Vapour_R", tip, .55f, .10f, .28f, .55f, 3f), Make("Vapour_L", Mirror(tip), .55f, .10f, .28f, .55f, 3f) },
                    new[] { Make("Contrail_R", eng, 14f, .8f, 7f, .5f, 25f), Make("Contrail_L", Mirror(eng), 14f, .8f, 7f, .5f, 25f) });
        }

        /// <summary>A copy of an aircraft's paint material with another colour map.</summary>
        public static Material PaintVariant(FA18InspiredImport.AircraftSpec s, string texture)
        {
            string path = s.MaterialDir + "/" + texture + ".mat", tex = s.Art + "/Textures/" + texture + ".png";
            var ti = (TextureImporter)AssetImporter.GetAtPath(tex) ?? throw new InvalidOperationException("Missing texture " + tex);
            var a = ti.GetPlatformTextureSettings("Android");
            if (!a.overridden || a.maxTextureSize != 2048) { a.overridden = true; a.maxTextureSize = 2048; a.format = TextureImporterFormat.ASTC_6x6; ti.SetPlatformTextureSettings(a); ti.maxTextureSize = 2048; ti.SaveAndReimport(); }
            var m = AssetDatabase.LoadAssetAtPath<Material>(path); var src = AssetDatabase.LoadAssetAtPath<Material>(s.MaterialDir + "/" + s.name + "_Paint.mat");
            if (m == null) { m = new Material(src) { name = texture }; AssetDatabase.CreateAsset(m, path); } else m.CopyPropertiesFromMaterial(src);
            var map = AssetDatabase.LoadAssetAtPath<Texture2D>(tex); m.SetTexture("_BaseMap", map); m.mainTexture = map; EditorUtility.SetDirty(m);
            return m;
        }
    }
}
