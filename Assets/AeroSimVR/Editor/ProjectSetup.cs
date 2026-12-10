using System;
using System.IO;
using System.Linq;
using AeroSimVR.Config;
using AeroSimVR.Core;
using AeroSimVR.XR;
using TMPro;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;
using UnityEngine.XR.OpenXR.Features.MetaQuestSupport;
using Unity.XR.CoreUtils;
using Object = UnityEngine.Object;

namespace AeroSimVR.Editor
{
    public static class ProjectSetup
    {
        public const string Root = "Assets/AeroSimVR";
        public const string ProofScene = Root + "/Scenes/QuestDeviceProof.unity";
        /// <summary>The installed XR Interaction Toolkit samples folder (any version: 3.6.1 here, 3.7.0 in the group
        /// repository), the newest one that has the Starter Assets.</summary>
        public static string Samples
        {
            get
            {
                const string parent = "Assets/Samples/XR Interaction Toolkit";
                if (!AssetDatabase.IsValidFolder(parent)) return parent + "/3.6.1";
                return AssetDatabase.GetSubFolders(parent)
                    .Where(f => AssetDatabase.IsValidFolder(f + "/Starter Assets"))
                    .OrderByDescending(f => System.Version.TryParse(System.IO.Path.GetFileName(f), out var v) ? v : new System.Version(0, 0))
                    .FirstOrDefault() ?? parent + "/3.6.1";
            }
        }

        /// <summary>The XR Device Simulator sample prefab (any installed XRI version), or null when not imported.</summary>
        public static GameObject DeviceSimulatorPrefab()
        {
            const string parent = "Assets/Samples/XR Interaction Toolkit";
            if (!AssetDatabase.IsValidFolder(parent)) return null;
            foreach (var f in AssetDatabase.GetSubFolders(parent).OrderByDescending(x => x))
            {
                var p = AssetDatabase.LoadAssetAtPath<GameObject>(f + "/XR Device Simulator/XR Device Simulator.prefab");
                if (p != null) return p;
            }
            return null;
        }

        [MenuItem("AeroSim VR/Setup/Apply Quest 3 Settings")]
        public static void ApplyQuestSettings()
        {
            foreach (var folder in new[] {
                "Scenes", "Prefabs/Aircraft", "Materials", "Configurations/Aircraft",
                "Runtime/Flight", "Runtime/Avionics", "Runtime/Damage", "Runtime/Terrain",
                "Runtime/Scenarios", "Runtime/Audio", "Runtime/UI", "Tests/Editor" })
                Folder(Root + "/" + folder);

            PlayerSettings.companyName = "AeroSimVR";
            PlayerSettings.productName = "AeroSim VR";
            PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.aerosimvr.simulator");
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android, ManagedStrippingLevel.Low);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.Android.bundleVersionCode = 1;
            PlayerSettings.Android.useCustomKeystore = false;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
            PlayerSettings.runInBackground = true;
            EditorSettings.serializationMode = SerializationMode.ForceText;
            VersionControlSettings.mode = "Visible Meta Files";
            var player = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
            var inputHandler = player.FindProperty("activeInputHandler");
            if (inputHandler != null) inputHandler.intValue = 1;
            player.ApplyModifiedPropertiesWithoutUndo();

            var mobile = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
            if (mobile == null) throw new InvalidOperationException("The existing Mobile URP asset is required.");
            mobile.msaaSampleCount = 4;
            mobile.supportsHDR = false;
            mobile.supportsCameraDepthTexture = false;
            mobile.supportsCameraOpaqueTexture = false;
            mobile.shadowDistance = 35;
            mobile.renderScale = 1;
            EditorUtility.SetDirty(mobile);
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/Mobile_Renderer.asset");
            if (renderer != null)
            {
                foreach (var feature in renderer.rendererFeatures)
                    if (feature != null && feature.GetType().Name == "ScreenSpaceAmbientOcclusion")
                    {
                        feature.SetActive(false);
                        EditorUtility.SetDirty(feature);
                    }
                EditorUtility.SetDirty(renderer);
            }
            GraphicsSettings.defaultRenderPipeline = mobile;
            int mobileIndex = Array.IndexOf(QualitySettings.names, "Mobile");
            if (mobileIndex < 0) throw new InvalidOperationException("The existing Mobile quality level is required.");
            QualitySettings.SetQualityLevel(mobileIndex, true);
            QualitySettings.renderPipeline = mobile;
            QualitySettings.vSyncCount = 0;

            Folder("Assets/XR/Settings");
            if (!EditorBuildSettings.TryGetConfigObject<XRGeneralSettingsPerBuildTarget>(XRGeneralSettings.settingsKey, out var xr))
            {
                xr = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(xr, "Assets/XR/Settings/XRGeneralSettingsPerBuildTarget.asset");
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.settingsKey, xr, true);
            }
            if (!xr.HasManagerSettingsForBuildTarget(BuildTargetGroup.Android))
                xr.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);
            var android = xr.SettingsForBuildTarget(BuildTargetGroup.Android);
            android.InitManagerOnStart = true;
            if (!XRPackageMetadataStore.AssignLoader(android.Manager,
                    "UnityEngine.XR.OpenXR.OpenXRLoader", BuildTargetGroup.Android))
                throw new InvalidOperationException("Unable to assign Android OpenXR loader.");
            EditorUtility.SetDirty(android);
            EditorUtility.SetDirty(android.Manager);
            // Desktop play uses the simulator; Android automatically starts its real XR loader.
            if (!xr.HasManagerSettingsForBuildTarget(BuildTargetGroup.Standalone))
                xr.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Standalone);
            xr.SettingsForBuildTarget(BuildTargetGroup.Standalone).InitManagerOnStart = false;
            EditorUtility.SetDirty(xr.SettingsForBuildTarget(BuildTargetGroup.Standalone));

            FeatureHelpers.RefreshFeatures(BuildTargetGroup.Android);
            var openXR = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            if (openXR == null) throw new InvalidOperationException("Android OpenXR settings were not created.");
            openXR.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
            openXR.latencyOptimization = OpenXRSettings.LatencyOptimization.PrioritizeInputPolling;
            EnableFeature<MetaQuestFeature>(openXR);
            EnableFeature<OculusTouchControllerProfile>(openXR);
            EnableFeature<MetaQuestTouchPlusControllerProfile>(openXR);
            var quest = openXR.GetFeature<MetaQuestFeature>();
            var questSettings = new SerializedObject(quest);
            var devices = questSettings.FindProperty("targetDevices");
            for (int i = 0; devices != null && i < devices.arraySize; i++)
            {
                var device = devices.GetArrayElementAtIndex(i);
                device.FindPropertyRelative("enabled").boolValue =
                    device.FindPropertyRelative("manifestName").stringValue == "eureka";
            }
            questSettings.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(openXR);
            AssetDatabase.SaveAssets();
            Debug.Log("[AeroSim] Quest 3 settings applied: Android, ARM64, IL2CPP, Vulkan, OpenXR, Mobile URP.");
        }

        static void EnableFeature<T>(OpenXRSettings settings) where T : UnityEngine.XR.OpenXR.Features.OpenXRFeature
        {
            var feature = settings.GetFeature<T>();
            if (feature == null) throw new InvalidOperationException("Missing OpenXR feature " + typeof(T).Name);
            feature.enabled = true;
            EditorUtility.SetDirty(feature);
        }

        [MenuItem("AeroSim VR/Setup/Create or Open Device Proof Scene")]
        public static void CreateDeviceProof()
        {
            if (File.Exists(ProofScene))
            {
                if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    EditorSceneManager.OpenScene(ProofScene);
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Folder(Root + "/Scenes");
            var rigSource = AssetDatabase.LoadAssetAtPath<GameObject>(Samples + "/Starter Assets/Prefabs/XR Origin (XR Rig).prefab");
            if (rigSource == null) throw new InvalidOperationException("Import the XR Interaction Toolkit Starter Assets sample first (Package Manager > XR Interaction Toolkit > Samples).");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var ground = Material("Ground", new Color(0.18f, 0.25f, 0.23f));
            var tarmac = Material("Runway", new Color(0.065f, 0.085f, 0.11f));
            var white = Material("RunwayMarking", new Color(0.82f, 0.86f, 0.81f));
            var shell = Material("Cockpit", new Color(0.035f, 0.055f, 0.075f));
            var off = Material("PowerOff", new Color(0.9f, 0.28f, 0.1f));
            var on = Material("PowerOn", new Color(0.12f, 0.85f, 0.55f));
            var light = new GameObject("Sun").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.6f;
            light.shadows = LightShadows.Hard;
            light.transform.rotation = Quaternion.Euler(40, -35, 0);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.65f, 0.75f);
            RenderSettings.ambientEquatorColor = new Color(0.3f, 0.35f, 0.4f);
            RenderSettings.ambientGroundColor = new Color(0.2f, 0.23f, 0.22f);
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(0.43f, 0.62f, 0.74f);
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 500;
            RenderSettings.fogEndDistance = 2000;
            Cube("Airfield", null, new Vector3(0, -0.25f, 300), new Vector3(2000, 0.5f, 2000), ground);
            Cube("Runway", null, new Vector3(0, 0.01f, 400), new Vector3(30, 0.02f, 1200), tarmac);
            for (int i = 0; i < 30; i++)
                Cube("Centreline " + i, null, new Vector3(0, 0.025f, 12 + i * 30), new Vector3(0.4f, 0.01f, 12), white);

            var cockpit = new GameObject("Cockpit Ergonomics Fixture").transform;
            Cube("Left Console", cockpit, new Vector3(-0.48f, 0.68f, 0.2f), new Vector3(0.22f, 0.28f, 0.9f), shell);
            Cube("Right Console", cockpit, new Vector3(0.48f, 0.68f, 0.2f), new Vector3(0.22f, 0.28f, 0.9f), shell);
            Cube("Instrument Shelf", cockpit, new Vector3(0, 0.77f, 0.75f), new Vector3(1.15f, 0.08f, 0.22f), shell);
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigSource);
            rig.name = "Seated XR Origin";
            var origin = rig.GetComponent<XROrigin>();
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Device;
            origin.CameraYOffset = 1.2f;
            var locomotion = rig.transform.Find("Locomotion");
            if (locomotion != null) locomotion.gameObject.SetActive(false);
            var character = rig.GetComponent<CharacterController>();
            if (character != null) character.enabled = false;
            var camera = origin.Camera;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 2200;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = RenderSettings.fogColor;
            camera.allowHDR = false;
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(origin);
            PrefabUtility.RecordPrefabInstancePropertyModifications(camera);
            PrefabUtility.RecordPrefabInstancePropertyModifications(camera.GetUniversalAdditionalCameraData());
            if (character != null) PrefabUtility.RecordPrefabInstancePropertyModifications(character);
            var manager = new GameObject("Simulation Session");
            var eye = new GameObject("Pilot Eye Anchor").transform;
            eye.position = new Vector3(0, 1.2f, 0);
            var calibration = manager.AddComponent<SeatCalibration>();
            calibration.origin = origin;
            calibration.eyeAnchor = eye;
            new GameObject("XR Interaction Manager").AddComponent<XRInteractionManager>();
            var button = Cube("POWER - Aim and Grip", cockpit, new Vector3(-0.26f, 0.87f, 0.6f), new Vector3(0.1f, 0.08f, 0.1f), off);
            var proof = button.AddComponent<CockpitProofButton>();
            proof.indicator = button.GetComponent<Renderer>();
            proof.offMaterial = off;
            proof.onMaterial = on;

            var canvasObject = new GameObject("Cockpit Status Display", typeof(RectTransform), typeof(Canvas), typeof(UnityEngine.UI.CanvasScaler));
            canvasObject.transform.SetParent(cockpit, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            var rect = canvasObject.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(1000, 340);
            rect.position = new Vector3(0, 1.2f, 1.5f);
            rect.localScale = Vector3.one * 0.0016f;
            var backgroundObject = new GameObject("Display Background", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            backgroundObject.transform.SetParent(rect, false);
            Stretch(backgroundObject.GetComponent<RectTransform>());
            var background = backgroundObject.GetComponent<UnityEngine.UI.Image>();
            background.color = new Color(0.02f, 0.04f, 0.055f, 1);
            background.raycastTarget = false;
            var textObject = new GameObject("Status Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(rect, false);
            Stretch(textObject.GetComponent<RectTransform>());
            var text = textObject.GetComponent<TextMeshProUGUI>();
            text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = 34;
            text.margin = new Vector4(35, 25, 35, 25);
            text.color = new Color(0.65f, 1, 0.85f);
            text.raycastTarget = false;
            text.text = "AEROSIM VR  /  DEVICE PROOF\n\nPress Play to start tracking diagnostics.\nAim at POWER and squeeze grip. B: recenter.\nDesktop: P power / R recenter.\nFlight model pending.";
            var status = manager.AddComponent<DeviceProofStatus>();
            status.statusText = text;
            status.calibration = calibration;
            status.powerButton = proof;
            var simulatorSource = DeviceSimulatorPrefab();
            if (simulatorSource == null) throw new InvalidOperationException("Import XRI XR Device Simulator first.");
            var simulator = (GameObject)PrefabUtility.InstantiatePrefab(simulatorSource);
            simulator.name = "Desktop XR Simulator (Editor Only)";
            simulator.tag = "EditorOnly";
            PrefabUtility.RecordPrefabInstancePropertyModifications(simulator);
            EditorSceneManager.SaveScene(scene, ProofScene);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ProofScene, true) };
            Selection.activeGameObject = manager;
            AssetDatabase.SaveAssets();
        }

        [MenuItem("AeroSim VR/Setup/Create Aircraft Configuration Assets")]
        public static void CreateAircraftAssets()
        {
            Folder(Root + "/Configurations/Aircraft");
            var first = Config("FA18Inspired", "fa18-inspired", "F/A-18E-inspired", true);
            first.developmentNotes = "Conventional twin-engine jet. Numerical defaults are provisional tuning inputs, not validated aircraft data. Existing FBX requires scale, topology, material, pivot and licensing review.";
            var second = Config("Aircraft02_Undecided", "aircraft-02-tbd", "Aircraft 2 - design undecided", false);
            second.developmentNotes = "Reserved configuration slot only. Identity, performance, art and cockpit remain undecided. This is not a second flyable aircraft.";
            Folder(Root + "/Prefabs/Aircraft");
            var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/fa18.fbx");
            const string prefabPath = Root + "/Prefabs/Aircraft/FA18_VisualReview.prefab";
            if (model != null && !File.Exists(prefabPath))
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
                instance.name = "FA18 Visual Review - Unvalidated Source";
                first.visualPrefab = PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
                Object.DestroyImmediate(instance);
            }
            EditorUtility.SetDirty(first);
            EditorUtility.SetDirty(second);
            AssetDatabase.SaveAssets();
        }

        static AircraftConfig Config(string filename, string id, string displayName, bool confirmed)
        {
            string path = Root + "/Configurations/Aircraft/" + filename + ".asset";
            var config = AssetDatabase.LoadAssetAtPath<AircraftConfig>(path);
            if (config != null) return config;
            config = ScriptableObject.CreateInstance<AircraftConfig>();
            config.aircraftId = id;
            config.displayName = displayName;
            config.designConfirmed = confirmed;
            AssetDatabase.CreateAsset(config, path);
            return config;
        }

        static Material Material(string name, Color color)
        {
            Folder(Root + "/Materials");
            string path = Root + "/Materials/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) throw new InvalidOperationException("URP Lit shader is unavailable.");
            material = new Material(shader) { color = color, name = name };
            material.SetFloat("_Smoothness", 0.15f);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static GameObject Cube(string name, Transform parent, Vector3 position, Vector3 scale, Material material)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            cube.transform.SetParent(parent, false);
            cube.transform.localPosition = position;
            cube.transform.localScale = scale;
            cube.GetComponent<Renderer>().sharedMaterial = material;
            return cube;
        }

        static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        public static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            Folder(Path.GetDirectoryName(path).Replace('\\', '/'));
            AssetDatabase.CreateFolder(Path.GetDirectoryName(path).Replace('\\', '/'), Path.GetFileName(path));
        }
    }
}
