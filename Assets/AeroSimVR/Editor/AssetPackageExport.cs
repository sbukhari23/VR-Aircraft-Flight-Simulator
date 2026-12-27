using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace AeroSimVR.EditorTools
{
    /// <summary>
    /// Exports the jet as a drag-and-drop .unitypackage: the prefab with everything it uses (meshes, textures,
    /// materials, the HUD shader, TextMesh Pro Essential Resources with their standard GUIDs), the whole
    /// runtime assembly, the portable editor tools and the README. Project tools (Blender import, Quest build,
    /// scenes, tests) stay out.
    /// </summary>
    public static class AssetPackageExport
    {
        public const string Root = "Assets/AeroSimVR";
        public const string DefaultOutput = "Builds/Packages/AeroSimVR_FA18InspiredJet.unitypackage";
        public const string RaptorOutput = "Builds/Packages/AeroSimVR_F22InspiredJet.unitypackage";

        [MenuItem("AeroSim VR/Build/Export Drag-and-Drop Jet Package")]
        public static void ExportMenu()
        {
            var path = Export(DefaultOutput); Export(RaptorOutput, "F22Inspired");
            EditorUtility.RevealInFinder(path);
        }

        /// <summary>Asset paths that go into the package.</summary>
        public static string[] PackagePaths(string jet = "FA18Inspired")
        {
            var roots = new List<string>
            {
                Root + $"/Prefabs/Aircraft/{jet}.prefab",
                Root + $"/Configurations/Aircraft/{jet}.asset",
                Root + "/README.md",
            };
            var set = new HashSet<string>();
            foreach (var p in AssetDatabase.GetDependencies(roots.ToArray(), true)) set.Add(p);
            // TMP Essential Resources whole (shader includes, TMP Settings): a project without them would otherwise
            // show pink HUD text. Their GUIDs are the standard ones, so projects that have them keep their copies.
            foreach (var folder in new[] { Root + "/Runtime", Root + "/Shaders", Root + "/Editor/Portable", "Assets/TextMesh Pro" })
                foreach (var guid in AssetDatabase.FindAssets("", new[] { folder }))
                    set.Add(AssetDatabase.GUIDToAssetPath(guid));
            return set.Where(p => p.StartsWith("Assets/") && !AssetDatabase.IsValidFolder(p) && !p.EndsWith(".cs") || IsPackagedScript(p))
                      .OrderBy(p => p).ToArray();
        }

        // Scripts come only from the runtime and portable editor folders (prefab dependencies list them too).
        static bool IsPackagedScript(string p) =>
            p.EndsWith(".cs") && (p.StartsWith(Root + "/Runtime/") || p.StartsWith(Root + "/Editor/Portable/"));

        public static string Export(string output, string jet = "FA18Inspired")
        {
            var paths = PackagePaths(jet);
            var leaked = paths.Where(p => p.EndsWith(".cs") && !IsPackagedScript(p)).ToArray();
            if (leaked.Length > 0) throw new System.InvalidOperationException("Project scripts in package: " + string.Join(", ", leaked));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
            AssetDatabase.ExportPackage(paths, output, ExportPackageOptions.Default);
            long size = new FileInfo(output).Length;
            Debug.Log($"[AeroSim] Exported {paths.Length} assets to {output} ({size / 1048576f:0.0} MB)");
            return Path.GetFullPath(output);
        }

        /// <summary>Batch entry point for CI or the command line.</summary>
        public static void ExportBatch() { Export(DefaultOutput); Export(RaptorOutput, "F22Inspired"); }
    }
}
