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

        /// <summary>Every scene the app can open: main menu, flight selection, missions, cockpit, airport and terrain. The flight test and device
        /// proof scenes stay in the project for the tests, no menu leads to them.</summary>
        public static readonly string[] AppScenes = new[]
        {
            "Assets/_Project/Scenes/MainMenu.unity", "Assets/_Project/Scenes/SelectionMenu.unity",       // the app opens in the main menu
            SortieWorldBuilder.ScenePath,
            "Assets/_Project/Scenes/Cockpit.unity", "Assets/_Project/Scenes/Airport.unity", "Assets/_Project/Scenes/Terrain.unity",      // the team's airport and terrain
        }.Where(File.Exists).ToArray();
        public const string FlightTestApk = "Builds/Quest3/AeroSimVR-FlightTest-Development.apk";

        /// <summary>Development APK (debugger and profiler attach, about three times the code size).</summary>
        [MenuItem("AeroSim VR/Build/Build Development APK (Quest)")]
        public static void BuildFlightTestDevelopment() => Build(FlightTestApk, BuildOptions.Development | BuildOptions.AllowDebugging);

        public const string SecondApk = "Builds/Quest3/AeroSimVR-Menus.apk", SecondId = "com.aerosimvr.simulator.menus", SecondName = "AeroSim VR Menus";

        /// <summary>The app to fly with: a small release build. It is the same game as an app of its own, so it installs next to the one already on the headset (own name, settings and saves).</summary>
        [MenuItem("AeroSim VR/Build/Build Release APK (Quest)")]
        public static void BuildSecondApp()
        {
            string id = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android), name = PlayerSettings.productName;
            try
            {
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, SecondId); PlayerSettings.productName = SecondName;
                Build(SecondApk, BuildOptions.CompressWithLz4HC);
            }
            finally { PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, id); PlayerSettings.productName = name; AssetDatabase.SaveAssets(); }
        }

        static void Build(string apk, BuildOptions options)
        {
            ValidateSetup();
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                throw new BuildFailedException("Use AeroSim VR > Build > Switch to Android first.");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(apk)));
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
            // Gradle updates its last package in place and leaves holes in it (84 MB of 300 on 2026-12-28): always pack a new one.
            foreach (var old in Directory.Exists(GradleOutput) ? Directory.GetFiles(GradleOutput, "*.apk", SearchOption.AllDirectories) : new string[0]) File.Delete(old);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = AppScenes, target = BuildTarget.Android, locationPathName = apk, options = options
            });
            File.WriteAllText("Documentation/Validation/LastBuild.txt",
                $"Scenes: {string.Join(", ", AppScenes)}\nResult: {report.summary.result}\nOutput: {report.summary.outputPath}\n" +
                $"Size bytes: {report.summary.totalSize}\nErrors: {report.summary.totalErrors}\n" +
                $"Warnings: {report.summary.totalWarnings}\nDuration: {report.summary.totalTime}\n\n" + Largest(report));
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException("App build failed. See Editor Console and LastBuild.txt.");
        }

        const string GradleOutput = "Library/Bee/Android/Prj/IL2CPP/Gradle/launcher/build/outputs/apk";

        /// <summary>The biggest assets in the build (before compression), to see what is worth making smaller.</summary>
        static string Largest(BuildReport report) => "Largest assets (MB, uncompressed)\n" + string.Join("\n", report.packedAssets.SelectMany(p => p.contents)
            .GroupBy(c => c.sourceAssetPath).Select(g => (path: g.Key, size: g.Sum(c => (double)c.packedSize))).OrderByDescending(a => a.size).Take(60)
            .Select(a => (a.size / 1048576d).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "  " + (a.path.Length > 0 ? a.path : "(built in)")));
    }
}
