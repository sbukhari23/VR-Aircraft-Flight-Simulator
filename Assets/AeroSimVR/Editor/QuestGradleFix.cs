using System.IO;
using UnityEditor.Android;
using UnityEngine;

namespace AeroSimVR.Editor
{
    /// <summary>
    /// Quest builds with both Unity OpenXR and the Meta XR Core SDK can fail in Gradle with
    /// "2 files found with path 'lib/arm64-v8a/libopenxr_loader.so'": Unity's openxr_loader.aar and Meta's OVRPlugin.aar
    /// each ship the Khronos loader, and Meta's own build step only removes Unity's copy when its MetaXRFeature is
    /// enabled. Both copies are the standard loader, so the launcher keeps the first one it finds (2026-12-10c).
    /// </summary>
    public sealed class QuestGradleFix : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 1000;   // after Unity's and Meta's own Gradle edits
        const string Marker = "// AeroSim: duplicate OpenXR loader";

        public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
        {
            string launcher = Path.Combine(Path.GetDirectoryName(unityLibraryPath.TrimEnd('/', '\\')), "launcher", "build.gradle");
            if (!File.Exists(launcher)) { Debug.LogWarning("[AeroSim] Gradle fix: launcher/build.gradle not found at " + launcher); return; }
            string text = File.ReadAllText(launcher);
            if (text.Contains(Marker)) return;
            text += "\n" + Marker + "\nandroid {\n    packaging {\n        jniLibs {\n" +
                    "            pickFirsts += ['lib/arm64-v8a/libopenxr_loader.so', 'lib/armeabi-v7a/libopenxr_loader.so']\n" +
                    "        }\n    }\n}\n";
            File.WriteAllText(launcher, text);
            Debug.Log("[AeroSim] Gradle fix: launcher keeps one libopenxr_loader.so");
        }
    }
}
