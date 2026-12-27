using System.Linq;
using AeroSimVR.Config;
using AeroSimVR.Core;
using AeroSimVR.XR;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.XR.CoreUtils;

namespace AeroSimVR.Tests
{
    public sealed class DevelopmentSetupTests
    {
        const string ScenePath = "Assets/AeroSimVR/Scenes/QuestDeviceProof.unity";

        [Test]
        public void AndroidBuildSettingsUseNativeQuestArchitecture()
        {
            Assert.That(PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android), Is.EqualTo(ScriptingImplementation.IL2CPP));
            Assert.That(PlayerSettings.Android.targetArchitectures, Is.EqualTo(AndroidArchitecture.ARM64));
            // AeroSim builds pass their own scene list; the group repository keeps its own Build Settings (MainMenu first).
            Assert.That(EditorBuildSettings.scenes.Any(s => s.enabled), Is.True, "Build Settings has an enabled scene");
            Assert.That(System.IO.File.Exists(ScenePath), Is.True, "device proof scene present");
            // The saved setting is what ships (tests switch to Script in memory while they run).
            Assert.That(System.IO.File.ReadAllText("ProjectSettings/DynamicsManager.asset"), Does.Contain("m_SimulationMode: 0"),
                        "physics simulation mode saved as FixedUpdate");
        }

        [Test]
        public void SavedProofSceneHasOneSeatedRigAndCompleteReferences()
        {
            var existing = SceneManager.GetSceneByPath(ScenePath);
            bool openedHere = !existing.isLoaded;
            var scene = openedHere ? EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive) : existing;
            try
            {
                var roots = scene.GetRootGameObjects();
                var origins = roots.SelectMany(r => r.GetComponentsInChildren<XROrigin>(true)).ToArray();
                Assert.That(origins, Has.Length.EqualTo(1));
                Assert.That(origins[0].Camera, Is.Not.Null);
                Assert.That(origins[0].RequestedTrackingOriginMode, Is.EqualTo(XROrigin.TrackingOriginMode.Device));
                Assert.That(origins[0].CameraYOffset, Is.EqualTo(1.2f).Within(0.001f));
                Assert.That(origins[0].transform.Find("Locomotion").gameObject.activeSelf, Is.False);
                var status = roots.SelectMany(r => r.GetComponentsInChildren<DeviceProofStatus>(true)).Single();
                Assert.That(status.statusText, Is.Not.Null);
                Assert.That(status.statusText.font, Is.Not.Null);
                Assert.That(status.calibration.origin, Is.EqualTo(origins[0]));
                Assert.That(status.calibration.eyeAnchor, Is.Not.Null);
                Assert.That(status.powerButton, Is.Not.Null);
                Assert.That(status.powerButton.indicator, Is.Not.Null);
                foreach (var transform in roots.SelectMany(r => r.GetComponentsInChildren<Transform>(true)))
                    Assert.That(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(transform.gameObject),
                        Is.Zero, transform.name + " has a missing script");
            }
            finally { if (openedHere) EditorSceneManager.CloseScene(scene, true); }
        }

        [Test]
        public void DesktopSimulatorIsExcludedFromPlayerBuilds()
        {
            string content = System.IO.File.ReadAllText(ScenePath);
            Assert.That(content, Does.Contain("EditorOnly"));
            // any installed XRI sample version (3.6.1 in the AeroSim workspace, 3.7.0 in the group repository)
            var found = AssetDatabase.FindAssets("\"XR Device Simulator\" t:Prefab", new[] { "Assets/Samples/XR Interaction Toolkit" })
                .Select(AssetDatabase.GUIDToAssetPath).Any(p => p.EndsWith("/XR Device Simulator/XR Device Simulator.prefab"));
            Assert.That(found, Is.True, "XR Device Simulator sample imported");
        }

        [Test]
        public void BothAircraftConfigurationsAreCompleteAndDistinct()
        {
            var configs = AssetDatabase.FindAssets("t:AircraftConfig")
                .Select(g => AssetDatabase.LoadAssetAtPath<AircraftConfig>(AssetDatabase.GUIDToAssetPath(g))).ToArray();
            Assert.That(configs, Has.Length.EqualTo(2));
            Assert.That(configs.Select(c => c.aircraftId).Distinct().Count(), Is.EqualTo(2));
            foreach (var c in configs)      // aircraft 2 was decided on 2026-12-22 (F-22-inspired)
            {
                Assert.That(c.designConfirmed); Assert.That(c.engineCount, Is.EqualTo(2)); Assert.That(c.visualPrefab, Is.Not.Null);
                Assert.That(c.visualPrefab.name, Is.EqualTo(System.IO.Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(c))));
            }
        }
    }
}
