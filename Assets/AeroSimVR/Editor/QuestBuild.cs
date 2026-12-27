using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.Management;
using UnityEditor.XR.OpenXR;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
using UnityEngine.XR.OpenXR.Features.MetaQuestSupport;

namespace AeroSimVR.Editor
{
    public static class QuestBuild
    {
        [MenuItem("AeroSim VR/Build/Validate Quest Setup")]
        public static void ValidateSetup()
        {
            var errors = CollectErrors();
            var issues = new List<OpenXRFeature.ValidationRule>();
            // OpenXR 1.18 Meta Quest rules read the selected group instead of their target argument.
            var selectedGroup = EditorUserBuildSettings.selectedBuildTargetGroup;
            try
            {
                EditorUserBuildSettings.selectedBuildTargetGroup = BuildTargetGroup.Android;
                OpenXRProjectValidation.GetCurrentValidationIssues(issues, BuildTargetGroup.Android);
            }
            finally { EditorUserBuildSettings.selectedBuildTargetGroup = selectedGroup; }
            errors.AddRange(issues.Where(i => i.error).Select(i => i.message));
            Directory.CreateDirectory("Documentation/Validation");
            File.WriteAllText("Documentation/Validation/QuestSetup.txt",
                "Validated UTC: " + DateTime.UtcNow.ToString("O") + "\n" +
                "Editor: " + Application.unityVersion + "\n" +
                "Errors: " + errors.Count + "\n" + string.Join("\n", errors) + "\n" +
                "OpenXR recommendations:\n" + string.Join("\n", issues.Where(i => !i.error).Select(i => i.message)));
            if (errors.Count > 0) throw new BuildFailedException(string.Join("\n", errors));
            Debug.Log("[AeroSim] Quest setup validation passed. On-headset tracking and performance still require device testing.");
        }

        public static List<string> CollectErrors()
        {
            var errors = new List<string>();
            if (!File.Exists(ProjectSetup.ProofScene)) errors.Add("Missing QuestDeviceProof scene.");
            if (PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android) != ScriptingImplementation.IL2CPP)
                errors.Add("Android must use IL2CPP.");
            if (PlayerSettings.Android.targetArchitectures != AndroidArchitecture.ARM64)
                errors.Add("Android must target ARM64 only.");
            if (!PlayerSettings.GetGraphicsAPIs(BuildTarget.Android).SequenceEqual(new[] { GraphicsDeviceType.Vulkan }))
                errors.Add("Android must use Vulkan.");
            var xr = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
            if (xr == null || !xr.InitManagerOnStart || xr.Manager == null || !xr.Manager.activeLoaders.Any(l => l is OpenXRLoader))
                errors.Add("Android OpenXR loader must initialize on startup.");
            var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            if (settings == null || settings.GetFeature<MetaQuestFeature>()?.enabled != true)
                errors.Add("Enable Meta Quest Support for Android.");
            // 2026-12-10: an interrupted editor flight test once left the project in Script mode (saved to
            // DynamicsManager.asset), which would ship a build where physics never steps.
            if (Physics.simulationMode != SimulationMode.FixedUpdate)
                errors.Add("Physics simulation mode must be FixedUpdate (Project Settings > Physics), not " + Physics.simulationMode + ".");
            // The AeroSim builds pass their own scene lists; the group repository keeps its own Build Settings scenes.
            if (!EditorBuildSettings.scenes.Any(s => s.enabled))
                errors.Add("Build Settings has no enabled scene.");
            return errors;
        }

        [MenuItem("AeroSim VR/Build/Switch to Android")]
        public static void SwitchToAndroid()
        {
            if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
                throw new BuildFailedException("Android Build Support is required.");
        }

        /// <summary>The flight test scenes of both jets, the proof scene and the airport scenes.</summary>
        public static readonly string[] FlightTestScenes = new[]
        {
            FA18InspiredImport.FlightTestScene, FA18InspiredImport.RaptorFlightTestScene, ProjectSetup.ProofScene,
            "Assets/_Project/Scenes/Cockpit.unity", "Assets/_Project/Scenes/Airport.unity", "Assets/_Project/Scenes/Terrain.unity",      // the team's airport and terrain
        }.Where(File.Exists).ToArray();
        public const string FlightTestApk = "Builds/Quest3/AeroSimVR-FlightTest-Development.apk";

        /// <summary>Development APK that launches straight into the FA18-inspired flight test scene.</summary>
        [MenuItem("AeroSim VR/Build/Build Flight Test APK (Quest)")]
        public static void BuildFlightTestDevelopment()
        {
            ValidateSetup();
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                throw new BuildFailedException("Use AeroSim VR > Build > Switch to Android first.");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(FlightTestApk)));
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = FlightTestScenes, target = BuildTarget.Android, locationPathName = FlightTestApk,
                options = BuildOptions.Development | BuildOptions.AllowDebugging
            });
            File.WriteAllText("Documentation/Validation/LastBuild.txt",
                $"Scenes: {string.Join(", ", FlightTestScenes)}\nResult: {report.summary.result}\nOutput: {report.summary.outputPath}\n" +
                $"Size bytes: {report.summary.totalSize}\nErrors: {report.summary.totalErrors}\n" +
                $"Warnings: {report.summary.totalWarnings}\nDuration: {report.summary.totalTime}\n");
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException("Flight test build failed. See Editor Console and LastBuild.txt.");
        }

        [MenuItem("AeroSim VR/Build/Build Quest Development APK")]
        public static void BuildDevelopment()
        {
            ValidateSetup();
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                throw new BuildFailedException("Use AeroSim VR > Build > Switch to Android first, then build after import completes.");
            string output = Environment.GetEnvironmentVariable("AEROSIM_APK_PATH");
            if (string.IsNullOrWhiteSpace(output)) output = "Builds/Quest3/AeroSimVR-Development.apk";
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { ProjectSetup.ProofScene },
                target = BuildTarget.Android,
                locationPathName = output,
                options = BuildOptions.Development | BuildOptions.AllowDebugging
            });
            Directory.CreateDirectory("Documentation/Validation");
            File.WriteAllText("Documentation/Validation/LastBuild.txt",
                $"Result: {report.summary.result}\nOutput: {report.summary.outputPath}\n" +
                $"Size bytes: {report.summary.totalSize}\nErrors: {report.summary.totalErrors}\n" +
                $"Warnings: {report.summary.totalWarnings}\nDuration: {report.summary.totalTime}\n");
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException("Quest development build failed. See Editor Console and LastBuild.txt.");
            Debug.Log("[AeroSim] Development APK built: " + report.summary.outputPath);
        }
    }
}
