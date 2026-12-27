using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AeroSimVR.Avionics;
using AeroSimVR.Flight;
using AeroSimVR.XR;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AeroSimVR.EditorTools
{
    /// <summary>
    /// Tools that ship with the drag-and-drop jets and work in any project: place the jet in the open scene,
    /// and verify an install (compiles, shaders found, prefab wired, the jet starts, taxis and flies).
    /// They depend only on the AeroSimVR runtime, so they compile without OpenXR, Meta SDKs or the XRI samples.
    /// </summary>
    public static class AeroSimJetTools
    {
        public const string Hornet = "FA18Inspired", Raptor = "F22Inspired";

        /// <summary>The jet prefab, wherever the AeroSimVR folder was copied to.</summary>
        public static GameObject FindJetPrefab(string name = Hornet)
        {
            foreach (var guid in AssetDatabase.FindAssets(name + " t:Prefab"))
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (go != null && go.name == name && go.GetComponent<FlightModel>() != null) return go;
            }
            return null;
        }

        [MenuItem("AeroSim VR/Add FA18-Inspired Jet To Scene", priority = 0)]
        public static void AddJetToScene() => Add(Hornet);
        [MenuItem("AeroSim VR/Add F-22A Jet To Scene", priority = 0)]
        public static void AddRaptorToScene() => Add(Raptor);

        static void Add(string name)
        {
            var prefab = FindJetPrefab(name);
            if (prefab == null) { EditorUtility.DisplayDialog("AeroSim VR", name + " prefab not found.", "OK"); return; }
            var jet = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            Vector3 at = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
            float groundY = Physics.Raycast(at + Vector3.up * 500f, Vector3.down, out var hit, 2000f) ? hit.point.y : 0f;
            jet.transform.position = new Vector3(at.x, groundY + WheelClearance(jet), at.z);
            Undo.RegisterCreatedObjectUndo(jet, "Add " + name);
            Selection.activeGameObject = jet;
            EditorSceneManager.MarkSceneDirty(jet.scene);
            Debug.Log("[AeroSim] Jet added. It needs ground with a collider under its wheels. Press Play: the pilot is " +
                      "seated automatically (the scene's XR Origin if there is one, otherwise a built rig).");
        }

        /// <summary>Height of the aircraft origin above the ground when it stands on its wheels (suspension at rest).</summary>
        public static float WheelClearance(GameObject jet)
        {
            float min = float.MaxValue;
            foreach (var w in jet.GetComponentsInChildren<WheelCollider>(true))
                min = Mathf.Min(min, jet.transform.InverseTransformPoint(w.transform.TransformPoint(w.center)).y - w.radius - w.suspensionDistance * w.suspensionSpring.targetPosition);
            return min == float.MaxValue ? 2f : -min + 0.01f;
        }

        [MenuItem("AeroSim VR/Verify Jet Install", priority = 1)]
        public static void VerifyInstallMenu()
        {
            if (EditorSceneManager.GetActiveScene().isDirty && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var report = VerifyInstall(out bool ok);
            Debug.Log(report);
            EditorUtility.DisplayDialog("AeroSim VR", ok ? "Jet install verified.\n\n" + Tail(report) : "Problems found:\n\n" + Tail(report), "OK");
        }

        /// <summary>Batch entry point: Unity -batchmode -executeMethod AeroSimVR.EditorTools.AeroSimJetTools.VerifyInstallBatch</summary>
        public static void VerifyInstallBatch()
        {
            string report;
            bool ok;
            try { report = VerifyInstall(out ok); }
            catch (Exception e) { report = "EXCEPTION " + e; ok = false; }
            Debug.Log(report);
            EditorApplication.Exit(ok ? 0 : 1);
        }

        static string Tail(string s) => s.Length > 1500 ? s.Substring(s.Length - 1500) : s;

        /// <summary>
        /// Checks an install in a temporary scene and returns a report. The active scene is not modified.
        /// </summary>
        public static string VerifyInstall(out bool ok)
        {
            string text = ""; ok = true; int found = 0;
            foreach (var name in new[] { Hornet, Raptor })
            {
                if (FindJetPrefab(name) == null) continue;      // a package may hold only one of them
                found++; text += VerifyInstall(name, out bool good); ok &= good;
            }
            if (found == 0) { ok = false; text = "[AeroSim] FAIL no jet prefab found"; }
            return text;
        }

        public static string VerifyInstall(string name, out bool ok)
        {
            var sb = new StringBuilder("[AeroSim] Verify jet install: " + name + "\n");
            var problems = new List<string>();
            void Check(bool condition, string what) { sb.AppendLine((condition ? "  ok   " : "  FAIL ") + what); if (!condition) problems.Add(what); }

            Check(Shader.Find("AeroSim/HudOverlay") != null && Shader.Find("AeroSim/HudText") != null, "HUD shaders");
            Check(Shader.Find("TextMeshPro/Mobile/Distance Field Overlay") != null, "TextMesh Pro overlay shader (TMP Essentials)");
            Check(Shader.Find("Universal Render Pipeline/Lit") != null, "URP Lit shader");
            var prefab = FindJetPrefab(name);
            Check(prefab != null, name + " prefab");
            if (prefab == null) { ok = false; return sb.ToString(); }
            Check(prefab.GetComponent<CockpitPilotRig>() != null, "drag-and-drop pilot seating (CockpitPilotRig)");
            var hud = prefab.GetComponentInChildren<HudRenderer>(true);
            Check(hud != null && hud.flight != null, "HUD wired to the flight model");
            var missing = prefab.GetComponentsInChildren<Component>(true).Count(c => c == null);
            Check(missing == 0, $"no missing scripts ({missing})");
            int missingMats = prefab.GetComponentsInChildren<Renderer>(true).Sum(r => r.sharedMaterials.Count(m => m == null));
            Check(missingMats == 0, $"no missing materials ({missingMats})");
            var parts = prefab.GetComponentsInChildren<BreakablePart>(true).Length;
            Check(parts >= 14, $"breakable parts ({parts})");

            var previousMode = Physics.simulationMode;
            var scene = EditorSceneManager.NewPreviewScene();
            var physicsScene = scene.GetPhysicsScene();
            GameObject jet = null;
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
                SceneManager_Move(ground, scene);
                ground.transform.position = new Vector3(0, -0.5f, 2500); ground.transform.localScale = new Vector3(400, 1, 8000);
                jet = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                foreach (var input in jet.GetComponentsInChildren<ControllerFlightInput>()) input.enabled = false;
                foreach (var input in jet.GetComponentsInChildren<ContextControls>()) input.enabled = false;
                jet.transform.position = new Vector3(0, WheelClearance(jet), 0);
                var systems = jet.GetComponent<AircraftSystems>();
                var flight = jet.GetComponent<FlightModel>();
                var cmd = jet.GetComponent<AircraftCommandBuffer>();
                var damage = jet.GetComponent<AircraftDamage>();
                systems.hotStart = false;
                flight.Initialise();
                Physics.SyncTransforms();
                const float dt = 0.02f;
                void Run(float seconds, Action each = null)
                {
                    for (float t = 0; t < seconds; t += dt) { each?.Invoke(); systems.Step(dt); flight.Step(dt); physicsScene.Simulate(dt); damage.Step(dt); }
                }

                // Cold start: battery, APU, both engines, APU off, brakes off.
                Check(!systems.HudPowered, "spawns cold and dark");
                systems.SetSwitch(SwitchFunction.Battery, 1);
                Check(systems.HudPowered && systems.MfdPowered, "battery powers HUD and MFDs");
                systems.SetSwitch(SwitchFunction.APU, 1);
                Run(10f);
                systems.SetSwitch(SwitchFunction.Engine1, 1);
                systems.SetSwitch(SwitchFunction.Engine2, 1);
                Run(25f);
                systems.SetSwitch(SwitchFunction.APU, 0);
                Check(flight.engines.All(e => e.State == EngineState.Running), "engines start from the APU");
                // Take-off: full power, half flaps, rotate at 72 m/s.
                systems.SetSwitch(SwitchFunction.ParkingBrake, 0);
                systems.SetSwitch(SwitchFunction.Flaps, 1);
                cmd.Throttle = 1f; cmd.brake = 0f;
                float start = jet.transform.position.z, liftoff = -1f;
                Run(60f, () =>
                {
                    cmd.pitch = flight.State.airspeed > 72f && flight.State.pitchDegrees < 12f ? 0.6f : 0f;
                    if (liftoff < 0f && !flight.State.onGround && jet.transform.position.y > 3f) liftoff = jet.transform.position.z - start;
                });
                Check(liftoff > 0f && liftoff < 3000f, $"takes off within 3 km (lift-off at {liftoff:0} m)");
                Check(!damage.Crashed && !damage.AnyDamage, "no damage on the take-off run");
                Check(jet.transform.position.y > 100f, $"climbs ({jet.transform.position.y:0} m, {flight.State.airspeed:0} m/s)");
            }
            catch (Exception e) { Check(false, "simulation threw " + e.GetType().Name + ": " + e.Message); }
            finally
            {
                if (jet != null) Object.DestroyImmediate(jet);
                EditorSceneManager.ClosePreviewScene(scene);
                Physics.simulationMode = previousMode;
            }
            ok = problems.Count == 0;
            sb.AppendLine(ok ? "  RESULT: all checks passed" : "  RESULT: " + problems.Count + " problem(s): " + string.Join("; ", problems));
            return sb.ToString();
        }

        static void SceneManager_Move(GameObject go, UnityEngine.SceneManagement.Scene scene) =>
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene);
    }
}
