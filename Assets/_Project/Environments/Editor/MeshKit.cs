using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace FlightSim.EnvironmentTools
{
    /// <summary>
    /// Builds simple low-poly meshes from boxes, cylinders and quads. Each surface is either a flat palette colour
    /// (all colours share one material, so a prop is one draw call), a lamp colour, or a tiling texture with UVs in metres.
    /// </summary>
    sealed class MeshKit
    {
        /// <summary>Surface types. Values below 100 are palette cells; the rest pick another material.</summary>
        public const int White = 0, LightGrey = 1, Grey = 2, DarkGrey = 3, Black = 4, Blue = 5, Red = 6, Yellow = 7,
            Orange = 8, Olive = 9, Glass = 10, Interior = 11, Leaf = 12, LeafDark = 13, Bark = 14, Floor = 15;
        public const int LampWhite = 100, LampBlue = 101, LampGreen = 102, LampRed = 103;
        public const int Metres = 200;

        public const int PaletteColumns = 4;
        const int SlotPalette = 0, SlotLamp = 1, SlotMetres = 2;

        readonly List<Vector3> vertices = new List<Vector3>(), normals = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int>[] triangles = { new List<int>(), new List<int>(), new List<int>() };

        /// <summary>Flat quad with corners in order around the edge, visible from the side "outward" points to.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, int surface)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-12f) n = Vector3.Cross(c - a, d - a);   // first edge collapsed (cone tip)
            n.Normalize();
            if (Vector3.Dot(n, outward) < 0f) { (b, d) = (d, b); n = -n; }
            int slot = surface >= Metres ? SlotMetres : surface >= 100 ? SlotLamp : SlotPalette;
            int start = vertices.Count;
            foreach (Vector3 p in new[] { a, b, c, d })
            {
                vertices.Add(p);
                normals.Add(n);
                uvs.Add(slot == SlotMetres ? Planar(p, n) : Cell(surface % 100));
            }
            triangles[slot].AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
        }

        public void Box(Vector3 centre, Vector3 size, int surface, float yaw = 0f)
        {
            Quaternion q = Quaternion.Euler(0f, yaw, 0f);
            Box(centre, size, surface, q);
        }

        public void Box(Vector3 centre, Vector3 size, int surface, Quaternion q)
        {
            Vector3 x = q * Vector3.right * size.x * 0.5f, y = q * Vector3.up * size.y * 0.5f, z = q * Vector3.forward * size.z * 0.5f;
            Side(centre, x, y, z, surface); Side(centre, -x, y, z, surface);
            Side(centre, y, x, z, surface); Side(centre, -y, x, z, surface);
            Side(centre, z, x, y, surface); Side(centre, -z, x, y, surface);
        }

        void Side(Vector3 centre, Vector3 o, Vector3 u, Vector3 v, int surface) =>
            Quad(centre + o - u - v, centre + o - u + v, centre + o + u + v, centre + o + u - v, o, surface);

        /// <summary>Thin box between two points (rails, poles, struts).</summary>
        public void Bar(Vector3 from, Vector3 to, float thickness, int surface)
        {
            Vector3 d = to - from;
            Vector3 up = Mathf.Abs(d.normalized.y) > 0.99f ? Vector3.forward : Vector3.up;
            Box((from + to) * 0.5f, new Vector3(thickness, thickness, d.magnitude), surface, Quaternion.LookRotation(d, up));
        }

        /// <summary>Cylinder or cone frustum from one point to another, with flat caps.</summary>
        public void Cylinder(Vector3 from, Vector3 to, float radiusFrom, float radiusTo, int sides, int surface, bool caps = true)
        {
            Vector3 axis = (to - from).normalized;
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            Vector3 v = Vector3.Cross(axis, u);
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 d0 = u * Mathf.Cos(a0) + v * Mathf.Sin(a0), d1 = u * Mathf.Cos(a1) + v * Mathf.Sin(a1);
                Quad(to + d0 * radiusTo, to + d1 * radiusTo, from + d1 * radiusFrom, from + d0 * radiusFrom, d0 + d1, surface);
                if (!caps) continue;
                if (radiusTo > 0.01f) Quad(to, to, to + d0 * radiusTo, to + d1 * radiusTo, axis, surface);
                if (radiusFrom > 0.01f) Quad(from, from, from + d0 * radiusFrom, from + d1 * radiusFrom, -axis, surface);
            }
        }

        static Vector2 Planar(Vector3 p, Vector3 n)
        {
            if (Mathf.Abs(n.y) > 0.9f) return new Vector2(p.x, p.z);
            return Mathf.Abs(n.x) > Mathf.Abs(n.z) ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y);
        }

        static Vector2 Cell(int index) => new Vector2(
            (index % PaletteColumns + 0.5f) / PaletteColumns, (index / PaletteColumns + 0.5f) / PaletteColumns);

        /// <summary>Writes the mesh asset, keeping its GUID if it exists. "slots" lists the material slot of each submesh.</summary>
        public Mesh Save(string path, out List<int> slots)
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool isNew = mesh == null;
            if (isNew) mesh = new Mesh();
            mesh.Clear();
            mesh.name = System.IO.Path.GetFileNameWithoutExtension(path);
            if (vertices.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            slots = new List<int>();
            for (int i = 0; i < triangles.Length; i++) if (triangles[i].Count > 0) slots.Add(i);
            mesh.subMeshCount = slots.Count;
            for (int i = 0; i < slots.Count; i++) mesh.SetTriangles(triangles[slots[i]], i);
            if (triangles[SlotMetres].Count > 0) mesh.RecalculateTangents();   // for normal maps
            mesh.RecalculateBounds();
            if (isNew) AssetDatabase.CreateAsset(mesh, path);
            else EditorUtility.SetDirty(mesh);
            return mesh;
        }
    }
}
