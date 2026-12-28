using System;
using System.IO;
using System.Linq;
using AeroSimVR.Mission;
using UnityEditor;
using UnityEngine;

namespace AeroSimVR.Editor
{
    /// <summary>Makes Resources/RadioKit.asset from Audio/Radio: radio_lines.json and one sound per line (SourceModels/Audio writes them).</summary>
    public static class RadioBuilder
    {
        const string Folder = ProjectSetup.Root + "/Audio/Radio", KitPath = ProjectSetup.Root + "/Resources/RadioKit.asset";
        [Serializable] sealed class RadioFile { public RadioChannel.Line[] lines; }

        [MenuItem("AeroSim VR/Setup/Build Radio")]
        public static void Build() { var kit = Kit(); Debug.Log($"[AeroSim] Radio built: {kit.lines.Length} lines, {kit.lines.Count(l => l.clip == null)} without sound."); }

        public static RadioKit Kit()
        {
            ProjectSetup.Folder(ProjectSetup.Root + "/Resources");
            var kit = AssetDatabase.LoadAssetAtPath<RadioKit>(KitPath);
            if (kit == null) { kit = ScriptableObject.CreateInstance<RadioKit>(); AssetDatabase.CreateAsset(kit, KitPath); }
            kit.lines = JsonUtility.FromJson<RadioFile>(File.ReadAllText(Folder + "/radio_lines.json")).lines.Select(l => { l.clip = Clip(l.id); return l; }).ToArray();
            kit.textMaterial = AssetDatabase.LoadAssetAtPath<Material>(FA18InspiredImport.HudTextMaterialPath);
            EditorUtility.SetDirty(kit); AssetDatabase.SaveAssets(); return kit;
        }

        /// <summary>Speech stays compressed in memory: there are many short lines and one plays at a time.</summary>
        static AudioClip Clip(string id)
        {
            string path = Folder + "/" + id + ".wav";
            if (AssetImporter.GetAtPath(path) is not AudioImporter imp) return null;
            var s = imp.defaultSampleSettings;
            if (!imp.forceToMono || s.loadType != AudioClipLoadType.CompressedInMemory)
            {
                imp.forceToMono = true; s.loadType = AudioClipLoadType.CompressedInMemory; s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = 0.5f; s.preloadAudioData = true;
                imp.defaultSampleSettings = s; imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }
    }
}
