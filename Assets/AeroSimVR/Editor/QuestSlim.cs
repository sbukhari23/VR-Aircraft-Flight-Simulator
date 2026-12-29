using System.IO;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace AeroSimVR.Editor
{
    /// <summary>
    /// Leaves the screen effects of the render pipeline (bloom, film grain, lens effects) out of the app: the headset renderer has no post
    /// processing, so nothing can use them. A renderer that has post processing data keeps them.
    /// </summary>
    sealed class PostTextureStripper : IRenderPipelineGraphicsSettingsStripper<PostProcessData.TextureResources>
    {
        public bool active => QuestSlim.NoPostProcessing;
        public bool CanRemoveSettings(PostProcessData.TextureResources settings) => true;
    }

    sealed class PostShaderStripper : IRenderPipelineGraphicsSettingsStripper<PostProcessData.ShaderResources>
    {
        public bool active => QuestSlim.NoPostProcessing;
        public bool CanRemoveSettings(PostProcessData.ShaderResources settings) => true;
    }

    /// <summary>Packs the Java part of the app compressed (Gradle stores it as it is by default, 6 MB instead of 2).</summary>
    public sealed class QuestSlim : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 100;

        /// <summary>True for a Quest build whose only renderer has no post processing.</summary>
        public static bool NoPostProcessing
        {
            get
            {
                if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android || GraphicsSettings.defaultRenderPipeline is not UniversalRenderPipelineAsset urp) return false;
                foreach (var data in urp.rendererDataList)
                    if (data is not UniversalRendererData u || u.postProcessData != null || u.rendererFeatures.Count > 0) return false;
                return true;
            }
        }

        public void OnPostGenerateGradleAndroidProject(string library)
        {
            string file = Path.Combine(library, "..", "launcher", "build.gradle");
            if (!File.Exists(file)) return;
            string text = File.ReadAllText(file); const string at = "    packaging {";
            if (text.Contains("dex {")) return;
            if (!text.Contains(at)) { Debug.LogWarning("[AeroSim] The Java part stays uncompressed: no packaging block in the Gradle file."); return; }
            File.WriteAllText(file, text.Replace(at, at + "\n        dex {\n            useLegacyPackaging true\n        }"));
        }
    }
}
