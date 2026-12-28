using System.Collections.Generic;
using System.Linq;
using AeroSimVR.Flight;
using FlightSim.Environments;
using Unity.Collections;
using UnityEditor;
using UnityEngine;

namespace FlightSim.EnvironmentTools
{
    /// <summary>
    /// Joins the painted outside parts of each jet into one mesh with one bone per part (see JetSkin). Reads the jet prefabs and
    /// changes nothing in them. Run it again when a jet's model changes.
    /// </summary>
    static class JetSkinBuilder
    {
        const string Prefabs = "Assets/AeroSimVR/Prefabs/Aircraft/", Folder = "Assets/_Project/Environments/Jets/Resources/JetSkins";

        [MenuItem("Flight Sim/Environment/Build Jet Skins")]
        public static void Build()
        {
            AirportLayoutBuilder.EnsureFolder(Folder);
            foreach (string jet in new[] { "FA18Inspired", "F22Inspired" }) Build(jet);
            AssetDatabase.SaveAssets();
        }

        static void Build(string jet)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs + jet + ".prefab");
            Transform root = prefab.transform, fuselage = root.Find("Model/Jet_Fuselage");
            Material paint = fuselage.GetComponent<MeshRenderer>().sharedMaterial;
            // Not the landing gear (hidden by its own script when it is up) and not the canopy (glass).
            MeshRenderer[] parts = root.Find("Model").GetComponentsInChildren<MeshRenderer>(true).Where(r =>
                r.enabled && r.gameObject.activeSelf && r.sharedMaterials.Length == 1 && r.sharedMaterial == paint
                && !AircraftLights.IsLamp(r) && !r.name.StartsWith("Gear_")).ToArray();

            var vertices = new List<Vector3>(); var normals = new List<Vector3>(); var tangents = new List<Vector4>();
            var uvs = new List<Vector2>(); var weights = new List<BoneWeight>(); var triangles = new List<int>();
            Bounds bounds = parts[0].bounds;
            for (int i = 0; i < parts.Length; i++)
            {
                Mesh source = parts[i].GetComponent<MeshFilter>().sharedMesh;
                bounds.Encapsulate(parts[i].bounds);
                // Works for meshes without read access too.
                using (Mesh.MeshDataArray read = MeshUtility.AcquireReadOnlyMeshData(source))
                {
                    Mesh.MeshData data = read[0];
                    int start = vertices.Count, count = data.vertexCount;
                    using (var v = new NativeArray<Vector3>(count, Allocator.Temp))
                    using (var t = new NativeArray<Vector4>(count, Allocator.Temp))
                    using (var u = new NativeArray<Vector2>(count, Allocator.Temp))
                    {
                        data.GetVertices(v); vertices.AddRange(v);
                        data.GetNormals(v); normals.AddRange(v);
                        data.GetTangents(t); tangents.AddRange(t);
                        data.GetUVs(0, u); uvs.AddRange(u);
                    }
                    weights.AddRange(Enumerable.Repeat(new BoneWeight { boneIndex0 = i, weight0 = 1f }, count));
                    for (int s = 0; s < data.subMeshCount; s++)
                        using (var indices = new NativeArray<int>(data.GetSubMesh(s).indexCount, Allocator.Temp))
                        {
                            data.GetIndices(indices, s);
                            triangles.AddRange(indices.Select(index => index + start));
                        }
                }
            }

            string path = Folder + "/" + jet + ".asset";
            var skin = AssetDatabase.LoadAssetAtPath<JetSkin>(path);
            if (skin == null)
            {
                skin = ScriptableObject.CreateInstance<JetSkin>();
                AssetDatabase.CreateAsset(skin, path);
            }
            if (skin.mesh == null)
            {
                skin.mesh = new Mesh();
                AssetDatabase.AddObjectToAsset(skin.mesh, skin);
            }
            Mesh mesh = skin.mesh;
            mesh.Clear();
            mesh.name = jet + "_Skin";
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTangents(tangents);
            mesh.SetUVs(0, uvs);
            mesh.boneWeights = weights.ToArray();
            // Vertices stay in the space of their own part, so the rest pose does not matter.
            mesh.bindposes = Enumerable.Repeat(Matrix4x4.identity, parts.Length).ToArray();
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            MeshUtility.Optimize(mesh);

            skin.paths = parts.Select(p => AnimationUtility.CalculateTransformPath(p.transform, root)).ToArray();
            skin.sources = parts.Select(p => p.GetComponent<MeshFilter>().sharedMesh).ToArray();
            skin.sourceVertices = skin.sources.Select(m => m.vertexCount).ToArray();
            bounds.Expand(1.5f);
            skin.bounds = bounds;   // the prefab stands at the origin
            EditorUtility.SetDirty(mesh);
            EditorUtility.SetDirty(skin);
            Debug.Log("[JetSkin] " + jet + ": " + parts.Length + " parts, " + vertices.Count + " vertices.");
        }
    }
}
