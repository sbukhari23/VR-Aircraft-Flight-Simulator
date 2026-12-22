using System.Text;
using FlightSim.Core;
using UnityEditor;
using UnityEngine;

namespace FlightSim.EnvironmentTools
{
    /// <summary>
    /// Counts draw calls, set-pass calls and triangles from fixed viewpoints in Airport and Terrain (Play mode).
    /// Editor numbers are for one eye-buffer pass; compare them before and after a change. Frame times need the headset.
    /// </summary>
    static class RenderingReport
    {
        const string Key = "RenderingReport", File = "Temp/RenderingReport.txt";

        struct View { public string scene, name; public Vector3 from, to; }

        static readonly View[] Views =
        {
            V("Airport", "standing by the jet", -8, 1.6f, 16, 0, 1.6f, 0),
            V("Airport", "behind the jet", 10, 1.6f, -8, 0, 1.6f, 0),
            V("Airport", "beside the cockpit", -9, 1.6f, 5, 0, 1.6f, 3),
            V("Airport", "seat, forward", 0, 3.5f, 5, 0, 3.5f, 60),
            V("Airport", "seat, left", 0, 3.5f, 5, -60, 3.5f, 0),
            V("Airport", "runway start", 300, 3, 60, 300, 3, 1000),
            V("Airport", "climbing out, looking back", 300, 150, 900, 0, 0, 0),
            V("Terrain", "600 m, north", 300, 600, 3000, 300, 500, 6000),
            V("Terrain", "600 m, south-west", 300, 600, 3000, -3000, 500, 0),
            V("Terrain", "3000 m, down", 300, 3000, 3000, 300, 2000, 6000),
        };

        static View V(string scene, string name, float x, float y, float z, float tx, float ty, float tz) =>
            new View { scene = scene, name = name, from = new Vector3(x, y, z), to = new Vector3(tx, ty, tz) };

        [MenuItem("Flight Sim/Environment/Measure Rendering")]
        static void Start()
        {
            UnityEditor.SessionState.SetBool(Key, true);
            if (EditorApplication.isPlaying) Run(); else EditorApplication.isPlaying = true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Resume() { if (UnityEditor.SessionState.GetBool(Key, false)) Run(); }

        static void Run()
        {
            UnityEditor.SessionState.SetBool(Key, false);
            Application.runInBackground = true;
            float lodBias = QualitySettings.lodBias;
            QualitySettings.lodBias = 0.7f;   // the Android quality level
            var log = new StringBuilder("scene | view | draw calls | set-pass | triangles | shadow casters\n");
            Camera camera = null;
            int view = 0, wait = 0;

            void Tick()
            {
                if (!Application.isPlaying) { Finish(); return; }
                SceneFlow flow = SceneFlow.Instance;
                if (SceneFlow.Busy || flow == null) { wait = 15; return; }
                View v = Views[view];
                if (flow.CurrentEnvironment != v.scene) { flow.EnterEnvironment(v.scene); return; }
                if (camera == null)
                {
                    foreach (Camera other in Camera.allCameras) other.enabled = false;
                    camera = new GameObject("Rendering Report Camera").AddComponent<Camera>();
                    Object.DontDestroyOnLoad(camera.gameObject);
                    camera.nearClipPlane = 0.05f;
                    camera.farClipPlane = 40500f;
                    camera.fieldOfView = 96f;   // about one Quest 3 eye
                    wait = 15;
                }
                camera.transform.position = v.from;
                camera.transform.LookAt(v.to);
                if (wait-- > 0) return;
                log.AppendLine($"{v.scene} | {v.name} | {UnityStats.drawCalls} | {UnityStats.setPassCalls} | {UnityStats.triangles} | {UnityStats.shadowCasters}");
                wait = 15;
                if (++view == Views.Length) { log.AppendLine("DONE"); Finish(); }
            }

            void Finish()
            {
                EditorApplication.update -= Tick;
                QualitySettings.lodBias = lodBias;
                System.IO.File.WriteAllText(File, log.ToString());
                Debug.Log("[Rendering]\n" + log);
            }

            EditorApplication.update += Tick;
        }
    }
}
