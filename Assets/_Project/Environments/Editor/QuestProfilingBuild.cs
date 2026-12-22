using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace FlightSim.EnvironmentTools
{
    /// <summary>Quest app of the whole project that measures itself on start (see PerformanceTour).</summary>
    static class QuestProfilingBuild
    {
        const string Output = "Builds/Quest3/FlightSim-Profiling.apk";

        [MenuItem("Flight Sim/Environment/Build Quest Profiling App")]
        static void Build()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Output));
            EditorUserBuildSettings.buildAppBundle = false;
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                locationPathName = Output,
                options = BuildOptions.Development,
                extraScriptingDefines = new[] { "PERF_TOUR" }
            });
            string summary = $"{report.summary.result}, {report.summary.totalSize / 1048576f:0} MB, {report.summary.totalTime:mm\\:ss}, {report.summary.totalErrors} errors";
            if (report.summary.result != BuildResult.Succeeded) throw new BuildFailedException("[Quest] " + summary);
            Debug.Log("[Quest] " + Output + ": " + summary);
        }
    }
}
