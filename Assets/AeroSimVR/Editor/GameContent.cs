using System;
using System.Collections.Generic;
using System.Linq;
using AeroSimVR.Combat;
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

    /// <summary>Generated assets shared by both aircraft and the sortie scene: effect materials, the missile, exhaust
    /// plumes and the computer-flown jets.</summary>
    public static class GameContent
    {
        public const string Dir = ProjectSetup.Root + "/Art/Effects", PrefabDir = ProjectSetup.Root + "/Prefabs/Combat";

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
        public static Material BoltMaterial() => Mat("FX_Bolt", "AeroSim/FX", m => { Blend(m, BlendMode.SrcAlpha, BlendMode.One, 0f, 0f, null); m.SetColor("_Tint", new Color(2.2f, 2.4f, 3f, 1f)); });
        public static Material PanelMaterial() => Mat("UI_Panel", "AeroSim/FX", m => { Blend(m, BlendMode.SrcAlpha, BlendMode.OneMinusSrcAlpha, 0f, 1f, null); m.renderQueue = 2950; });
        /// <summary>Boards that lie over the cockpit (pause).</summary>
        public static Material BoardMaterial() => Mat("UI_Board", "AeroSim/FX", m => { Blend(m, BlendMode.SrcAlpha, BlendMode.OneMinusSrcAlpha, 0f, 1f, null); m.SetFloat("_ZT", 8f); m.renderQueue = 4001; });
        public static Material VisorMaterial() => Mat("UI_Visor", "AeroSim/Visor", null);
        public static Material DisplayMaterial() => Mat("MFD_Tactical", "AeroSim/FX", m => { Blend(m, BlendMode.One, BlendMode.Zero, 0f, 1f, null); m.SetFloat("_ZW", 0f); m.SetFloat("_Bias", -2f); m.renderQueue = 2450; /* no depth writes: shapes layer in drawing order */ });
        public static Material LightMaterial() => Mat("FX_LightPoints", "AeroSim/LightPoints", null);
        /// <summary>Lamps on the jets: seen close up and by day too, unlike the hundreds beside a runway.</summary>
        public static Material JetLightMaterial() => Mat("FX_JetLights", "AeroSim/LightPoints", m => { m.SetFloat("_DayLevel", 0.8f); m.SetFloat("_MinAngle", 0.0030f); });
        public static Material FormationMaterial() => Mat("FX_Formation", "AeroSim/FX", m => { Blend(m, BlendMode.One, BlendMode.Zero, 0f, 0f, null); m.SetColor("_Tint", new Color(0.42f, 0.95f, 0.55f, 1f)); m.renderQueue = 2460; });
static Material Paved(string name, Color c, float layer) => Mat(name, "AeroSim/Runway", m => { m.SetColor("_BaseColor", c); m.SetTexture("_Noise", Tex("FX_CloudNoise", true, false)); m.SetFloat("_Layer", layer); m.SetFloat("_Joint", layer == -16f ? 0.30f : 0.10f); });
        /// <summary>Asphalt of runway and taxiways (the blue-grey of the first island field), concrete of the aprons, worn asphalt of shoulders and roads.</summary>
        public static Material PavingMaterial() => Paved("World_Paving", new Color(0.20f, 0.215f, 0.235f, 1f), -20f);
        public static Material ConcreteMaterial() => Paved("World_Concrete", new Color(0.44f, 0.445f, 0.44f, 1f), -16f);
        public static Material ShoulderMaterial() => Paved("World_Shoulder", new Color(0.150f, 0.155f, 0.155f, 1f), -12f);

        public struct Lamp
        {
            public Vector3 at, facing; public Color colour; public float size, period, lit, phase, pathAngle; public int flashes;
        }

        public static string LightMeshPath(string file) => Dir + "/" + file + ".asset";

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

        /// <summary>
        /// Stores directions and colours in the size they need: normals in 16 bits, vertex colours in 8 (Unity writes 32 for each). Same picture, about half
        /// the file and memory. Meshes with anything else in them (skins, lamp data) and colours brighter than 1 stay as they are (alpha is capped: the shaders only ask whether it is above one half).
        /// </summary>
        public static void Pack(Mesh m)
        {
            var from = m.GetVertexAttributes();
            if (from.Any(a => a.stream != 0 || (a.attribute != VertexAttribute.Position && a.attribute != VertexAttribute.Normal && a.attribute != VertexAttribute.Color))) return;
            Vector3[] v = m.vertices, n = m.normals; Color[] c = m.colors;
            if (n.Length != v.Length || c.Any(k => Mathf.Max(k.r, k.g, k.b) > 1f || Mathf.Min(k.r, k.g, k.b) < 0f)) return;
            bool coloured = c.Length == v.Length;
            var to = new List<VertexAttributeDescriptor> { new(VertexAttribute.Position, VertexAttributeFormat.Float32, 3), new(VertexAttribute.Normal, VertexAttributeFormat.SNorm16, 4) };
            if (coloured) to.Add(new(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4));
            var data = new byte[v.Length * (coloured ? 24 : 20)]; int at = 0;
            void F(float x) { BitConverter.TryWriteBytes(new Span<byte>(data, at, 4), x); at += 4; }
            void S(float x) { BitConverter.TryWriteBytes(new Span<byte>(data, at, 2), (short)Mathf.RoundToInt(Mathf.Clamp(x, -1f, 1f) * 32767f)); at += 2; }
            for (int i = 0; i < v.Length; i++)
            {
                F(v[i].x); F(v[i].y); F(v[i].z); S(n[i].x); S(n[i].y); S(n[i].z); S(0f);
                if (coloured) { Color32 k = c[i]; data[at++] = k.r; data[at++] = k.g; data[at++] = k.b; data[at++] = k.a; }
            }
            var bounds = m.bounds; const MeshUpdateFlags quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
            m.SetVertexBufferParams(v.Length, to.ToArray()); m.SetVertexBufferData(data, 0, 0, data.Length, 0, quiet); m.bounds = bounds;
        }

        /// <summary>Replaces (or adds) a mesh in a container asset, keeping its file id so references survive.</summary>
        public static Mesh SaveMesh(Mesh m, string file)
        {
            ProjectSetup.Folder(Dir); Pack(m); m.name = file;      // Unity warns when the object and file names differ
            string path = Dir + "/" + file + ".asset"; var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (old == null) { AssetDatabase.CreateAsset(m, path); return m; }
            EditorUtility.CopySerialized(m, old); old.name = m.name; EditorUtility.SetDirty(old); return old;
        }

        static GameObject Holder(string name, Mesh mesh, params Material[] mats)
        {
            var g = new GameObject(name); g.AddComponent<MeshFilter>().sharedMesh = mesh; g.AddComponent<MeshRenderer>().sharedMaterials = mats; return g;
        }

        static GameObject SavePrefab(GameObject g, string name)
        {
            ProjectSetup.Folder(PrefabDir);
            var p = PrefabUtility.SaveAsPrefabAsset(g, PrefabDir + "/" + name + ".prefab"); Object.DestroyImmediate(g); return p;
        }

        public static GameObject MissilePrefab()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/Missile.prefab"); if (existing != null) return existing;
            var b = new PropMesh { at = Matrix4x4.Rotate(Quaternion.Euler(90, 0, 0)) }; var white = new Color(.82f, .83f, .84f); var dark = new Color(.25f, .26f, .28f);
            b.Cylinder(new Vector3(0, -1.5f, 0), .09f, .09f, 2.6f, 8, white); b.Cylinder(new Vector3(0, 1.1f, 0), .09f, 0f, .45f, 8, dark);
            foreach (float yaw in new[] { 0f, 90f }) { b.Box(new Vector3(0, -1.45f, 0), new Vector3(.62f, .32f, .015f), dark, yaw); b.Box(new Vector3(0, .25f, 0), new Vector3(.42f, .22f, .015f), dark, yaw); }
            return SavePrefab(Holder("Missile", SaveMesh(b.Build("Missile"), "Missile_Mesh"), PropMaterial()), "Missile");
        }

        /// <summary>Low-poly bodies of the real weapons (length, diameter and fins after published dimensions), nose along +Z, centre at the origin.</summary>
        public static GameObject WeaponPrefab(string name)
        {
            var grey = new Color(.70f, .72f, .74f); var pale = new Color(.82f, .83f, .84f); var dark = new Color(.20f, .21f, .23f); var olive = new Color(.27f, .30f, .20f); var glass = new Color(.10f, .13f, .17f); var band = new Color(.80f, .66f, .12f);
            var m = new PropMesh(); Vector3 z = Vector3.forward;
            void Tube(float length, float dia, float nose, Color body, Color tip, int sides = 8)
            {
                float r = dia * .5f, back = -length * .5f, neck = length * .5f - nose;
                m.Lathe(Vector3.zero, z, new[] { new Vector2(back, r * .85f), new Vector2(neck, r) }, sides, body); m.Disc(z * back, Vector3.back, r * .85f, sides, dark);
                m.Lathe(Vector3.zero, z, new[] { new Vector2(neck, r), new Vector2(neck + nose * .6f, r * .62f), new Vector2(neck + nose, .001f) }, sides, tip);
            }
            // two plates crossed at 45 degrees give the four fins
            void Fins(float at, float span, float chord, float thick, Color c)
            {
                foreach (float a in new[] { 45f, 135f }) { m.at = Matrix4x4.Rotate(Quaternion.Euler(0, 0, a)); m.Box(new Vector3(0, -thick * .5f, at), new Vector3(span, thick, chord), c); }
                m.at = Matrix4x4.identity;
            }
            switch (name)
            {
                case "AIM-9X": Tube(3.02f, .127f, .22f, grey, glass); Fins(-1.36f, .445f, .24f, .012f, dark); Fins(.98f, .353f, .15f, .010f, dark); break;
                case "AIM-120": Tube(3.66f, .178f, .55f, pale, grey); Fins(-1.62f, .635f, .26f, .014f, grey); Fins(.05f, .533f, .32f, .014f, grey); break;
                case "AGM-65": Tube(2.49f, .305f, .26f, olive, glass, 10); Fins(-.42f, .72f, 1.10f, .018f, olive); Fins(-1.12f, .66f, .18f, .016f, dark); break;
                case "GBU-32": Tube(3.04f, .357f, .85f, olive, olive, 10); Fins(-1.30f, .64f, .30f, .016f, grey); Fins(.20f, .50f, 1.0f, .02f, grey); break;
                case "GBU-39": Tube(1.80f, .19f, .40f, grey, dark); Fins(-.80f, .34f, .14f, .010f, dark); m.Box(new Vector3(0, .09f, -.10f), new Vector3(.17f, .05f, 1.25f), grey); break;
                case "MK-82": Tube(2.21f, .273f, .80f, olive, olive, 10); Fins(-.92f, .386f, .34f, .014f, olive); m.Lathe(Vector3.zero, z, new[] { new Vector2(.52f, .134f), new Vector2(.58f, .126f) }, 10, band); break;
                default: Tube(2.35f, .273f, .80f, olive, olive, 10); Fins(-.98f, .50f, .30f, .014f, grey); Fins(.12f, .42f, .85f, .018f, grey); break;      // GBU-38
            }
            string file = "Weapon_" + name.Replace("-", "");
            return SavePrefab(Holder(file, SaveMesh(m.Build(file), file + "_Mesh"), PropMaterial()), file);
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
                var g = Holder("Flame", mesh, mat); g.transform.SetParent(pivot, false); g.transform.localScale = new Vector3(s.plumeRadius, s.plumeRadius * (s.weaponBay ? .75f : 1f), s.plumeLength);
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

        /// <summary>One-piece airframe mesh for computer-flown jets: everything but gear, cockpit and markers, in two
        /// submeshes (paint, glass).</summary>
        static Mesh CombinedAirframe(FA18InspiredImport.AircraftSpec s)
        {
            var model = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(s.Fbx));
            try
            {
                var v = new List<Vector3>(); var n = new List<Vector3>(); var g = new List<Vector4>(); var uv = new List<Vector2>(); var tri = new[] { new List<int>(), new List<int>() };
                foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.name.StartsWith("Gear") || mf.name.Contains("Cockpit") || mf.name == "PilotEye") continue;
                    var m = mf.sharedMesh; var x = model.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix; int b = v.Count;
                    v.AddRange(m.vertices.Select(q => x.MultiplyPoint3x4(q))); n.AddRange(m.normals.Select(q => x.MultiplyVector(q).normalized));
                    g.AddRange(m.tangents.Length == m.vertexCount ? m.tangents.Select(q => { var w = x.MultiplyVector(q).normalized; return new Vector4(w.x, w.y, w.z, q.w); }) : Enumerable.Repeat(new Vector4(1, 0, 0, 1), m.vertexCount));
                    uv.AddRange(m.uv.Length == m.vertexCount ? m.uv : new Vector2[m.vertexCount]);
                    var mats = mf.GetComponent<MeshRenderer>().sharedMaterials;
                    for (int i = 0; i < m.subMeshCount; i++) { bool glass = i < mats.Length && mats[i] != null && mats[i].name.Contains("Glass"); tri[glass ? 1 : 0].AddRange(m.GetTriangles(i).Select(q => q + b)); }
                }
                var o = new Mesh { name = s.name + "_Combined" }; if (v.Count > 65000) o.indexFormat = IndexFormat.UInt32;
                o.SetVertices(v); o.SetNormals(n); o.SetTangents(g); o.SetUVs(0, uv); o.subMeshCount = 2; o.SetTriangles(tri[0], 0); o.SetTriangles(tri[1], 1); o.RecalculateBounds();
                return SaveMesh(o, s.name + "_Combined");
            }
            finally { Object.DestroyImmediate(model); }
        }

        static Mesh FarJet()
        {
            var b = new PropMesh(); var k = new Color(.36f, .38f, .41f);
            b.at = Matrix4x4.TRS(new Vector3(0, 0, -8.5f), Quaternion.Euler(90, 0, 0), Vector3.one); b.Cylinder(Vector3.zero, .95f, .8f, 11f, 5, k); b.Cylinder(new Vector3(0, 11f, 0), .8f, 0f, 6.5f, 5, k);
            b.at = Matrix4x4.identity; b.Box(new Vector3(0, 0, -1.8f), new Vector3(12.5f, .16f, 3.4f), k); b.Box(new Vector3(0, 0, -7f), new Vector3(7f, .14f, 2f), k);
            foreach (float s in new[] { -1f, 1f }) { b.at = Matrix4x4.TRS(new Vector3(1.6f * s, .5f, -5f), Quaternion.Euler(0, 0, -20f * s), Vector3.one); b.Box(Vector3.zero, new Vector3(.12f, 2.6f, 2.2f), k); }
            return SaveMesh(b.Build("Far Jet"), "FarJet_Mesh");
        }

        /// <summary>Computer-flown jet: combined airframe, far stand-in, target identity, pilot, exhaust and vapour.</summary>
        public static GameObject AiJetPrefab(FA18InspiredImport.AircraftSpec s, string name, Material paint)
        {
            var root = new GameObject(name);
            var glass = AssetDatabase.LoadAssetAtPath<Material>(s.MaterialDir + "/" + s.name + "_Glass.mat");
            var near = Holder("Airframe", CombinedAirframe(s), paint, glass); near.transform.SetParent(root.transform, false);
            var far = Holder("Far", FarJet(), PropMaterial()); far.transform.SetParent(root.transform, false);
            foreach (var r in root.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
            var lod = root.AddComponent<LODGroup>(); lod.SetLODs(new[] { new LOD(.012f, new[] { near.GetComponent<Renderer>() }), new LOD(.0006f, new[] { far.GetComponent<Renderer>() }) }); lod.RecalculateBounds();
            var t = root.AddComponent<CombatTarget>(); t.maxHealth = 100f; t.hitRadius = 8f; t.explosionSize = 26f;
            var ai = root.AddComponent<AiJet>(); if (s.weaponBay) { ai.maxG = 8.5f; ai.maxSpeed = 400f; ai.acceleration = 11f; ai.turnDrag = 0.15f; } ai.missileVisual = WeaponPrefab("AIM-9X"); ai.radarVisual = WeaponPrefab("AIM-120"); ai.missileTrail = TrailMaterial();
            var fx = root.AddComponent<JetEffects>(); fx.plumes = AddPlumes(root.transform, s); (fx.tipTrails, fx.contrails) = AddTrails(root.transform, s);
            if (name.Contains("Wingman"))      // friendly jets fly with their lights on at night; bandits stay dark
            {
                Vector3 M(Vector3 q) => new(-q.x, q.y, q.z);
                var g = Holder("Lights", LightMesh("Lamp_Wingman",
                    new Lamp { at = M(s.navTip), colour = new Color(1f, .12f, .08f), size = .16f, facing = new Vector3(-1, 0, .55f).normalized }, new Lamp { at = s.navTip, colour = new Color(.15f, 1f, .35f), size = .16f, facing = new Vector3(1, 0, .55f).normalized },
                    new Lamp { at = s.tailLight, colour = new Color(1f, .95f, .85f), size = .12f, facing = Vector3.back }, new Lamp { at = M(s.tailLight), colour = new Color(1f, .95f, .85f), size = .12f, facing = Vector3.back },
                    new Lamp { at = s.beaconTop, colour = new Color(1f, .1f, .05f), size = .3f, facing = Vector3.up, period = 1.2f, lit = .1f }, new Lamp { at = s.beaconBelly, colour = new Color(1f, .1f, .05f), size = .3f, facing = Vector3.down, period = 1.2f, lit = .1f, phase = .5f }), LightMaterial());
                g.transform.SetParent(root.transform, false); var r = g.GetComponent<MeshRenderer>(); r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.enabled = false;
                root.AddComponent<AircraftLights>().exterior = new Renderer[] { r };
            }
            return SavePrefab(root, name);
        }

        /// <summary>A copy of an aircraft's paint material with another colour map.</summary>
        public static Material PaintVariant(FA18InspiredImport.AircraftSpec s, string texture)
        {
            string path = s.MaterialDir + "/" + texture + ".mat", tex = s.Art + "/Textures/" + texture + ".png";
            var ti = (TextureImporter)AssetImporter.GetAtPath(tex) ?? throw new InvalidOperationException("Missing texture " + tex);
            var a = ti.GetPlatformTextureSettings("Android");
            if (!a.overridden) { a.overridden = true; a.maxTextureSize = 1024; a.format = TextureImporterFormat.ASTC_6x6; ti.SetPlatformTextureSettings(a); ti.maxTextureSize = 2048; ti.SaveAndReimport(); }
            var m = AssetDatabase.LoadAssetAtPath<Material>(path); var src = AssetDatabase.LoadAssetAtPath<Material>(s.MaterialDir + "/" + s.name + "_Paint.mat");
            if (m == null) { m = new Material(src) { name = texture }; AssetDatabase.CreateAsset(m, path); } else m.CopyPropertiesFromMaterial(src);
            var map = AssetDatabase.LoadAssetAtPath<Texture2D>(tex); m.SetTexture("_BaseMap", map); m.mainTexture = map; EditorUtility.SetDirty(m);
            return m;
        }
    }
}
