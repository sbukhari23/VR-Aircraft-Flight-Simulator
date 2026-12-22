#if PERF_TOUR || UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using AeroSimVR.Flight;
using AeroSimVR.XR;
using FlightSim.Core;
using Unity.Profiling;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;

namespace FlightSim.Environments
{
    /// <summary>
    /// Visits fixed viewpoints in Airport, flies the switch to Terrain, and writes frame rate, frame times, draw calls and
    /// memory to performance.md in the app's data folder (and the log). Runs by itself in the Quest profiling build
    /// (Flight Sim > Environment > Build Quest Profiling App). Wear the headset and look straight ahead: a tour takes about 90 seconds.
    /// </summary>
    public sealed class PerformanceTour : MonoBehaviour
    {
        public const string FileName = "performance.md";
        const float Settle = 2f, Measure = 8f;

        readonly StringBuilder table = new StringBuilder();
        readonly List<float> frames = new List<float>();
        readonly List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();
        readonly FrameTiming[] timing = new FrameTiming[1];
        ProfilerRecorder draws, setPass, triangles, appMemory, gfxMemory;
        double cpu, gpu;
        int cpuCount, gpuCount;
        float longest;
        bool measuring;

        FlightModel jet;
        XROrigin rig;
        Vector3 hold;       // velocity kept by the autopilot, zero = off
        Quaternion attitude;

#if PERF_TOUR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
#endif
        public static void Begin()
        {
            var go = new GameObject("[PerformanceTour]");
            DontDestroyOnLoad(go);
            go.AddComponent<PerformanceTour>();
        }

        IEnumerator Start()
        {
            Application.runInBackground = true;
            draws = Record(ProfilerCategory.Render, "Draw Calls Count");
            setPass = Record(ProfilerCategory.Render, "SetPass Calls Count");
            triangles = Record(ProfilerCategory.Render, "Triangles Count");
            appMemory = Record(ProfilerCategory.Memory, "App Resident Memory");
            gfxMemory = Record(ProfilerCategory.Memory, "Gfx Used Memory");
            SubsystemManager.GetSubsystems(displays);
            float refresh = 0f;
            foreach (XRDisplaySubsystem d in displays) d.TryGetDisplayRefreshRate(out refresh);
            table.AppendLine($"# Performance, {System.DateTime.Now:yyyy-MM-dd HH:mm}\n");
            table.AppendLine($"{SystemInfo.deviceModel}, {SystemInfo.graphicsDeviceName}, {refresh:0} Hz display, " +
                             $"{(Debug.isDebugBuild ? "development" : "release")} build, {SessionState.Instance.Data.timeOfDay}\n");
            table.AppendLine("| View | FPS | Slowest 1 % (ms) | CPU (ms) | GPU (ms) | Draw calls | Set-pass | Triangles | App memory (MB) | Graphics memory (MB) |");
            table.AppendLine("|---|---|---|---|---|---|---|---|---|---|");

            yield return new WaitForSecondsRealtime(3f);
            yield return Swap("Menu to Airport", () => { if (SceneFlow.Instance.CurrentEnvironment != SceneFlow.Airport) SceneFlow.Instance.EnterEnvironment(SceneFlow.Airport); });
            jet = FindAnyObjectByType<FlightModel>();
            rig = FindAnyObjectByType<XROrigin>();
            var character = rig.GetComponent<CharacterController>();
            if (character != null) character.enabled = false;
            Transform locomotion = rig.transform.Find("Locomotion");
            if (locomotion != null) locomotion.gameObject.SetActive(false);

            yield return Look("Airport: standing by the jet", new Vector3(-8f, 1.6f, 16f), new Vector3(0f, 1.6f, 0f));
            yield return Look("Airport: behind the jet", new Vector3(10f, 1.6f, -8f), new Vector3(0f, 1.6f, 0f));
            yield return Look("Airport: beside the cockpit", new Vector3(-9f, 1.6f, 5f), new Vector3(0f, 1.6f, 3f));

            jet.GetComponent<AircraftDamage>().enabled = false;   // the scripted launch is far too sudden for the airframe
            jet.GetComponent<CockpitPilotRig>().SeatPilot();
            var seat = FindAnyObjectByType<SeatCalibration>();
            if (seat != null) seat.Recenter();
            yield return Sample("Airport: pilot's seat, parked");

            Fly(new Vector3(RunwayX, 60f, 600f), 0f);
            yield return Sample("Airport: low over the runway");
            Fly(new Vector3(RunwayX, 420f, 2500f), 12f);
            yield return Swap("Airport to Terrain, in flight", null, SceneFlow.Terrain);
            Fly(jet.transform.position, 0f);
            yield return Sample("Terrain: 500 m");
            Fly(new Vector3(RunwayX, 3000f, 3000f), 0f);
            yield return Sample("Terrain: 3000 m");
            hold = Vector3.zero;

            yield return Swap("Restart after a crash", () => SceneFlow.Instance.RestartEnvironment(SceneFlow.Airport));
            table.AppendLine("\nBudget: at least 72 FPS, GPU at most 13.8 ms, 150 to 200 draw calls, 750,000 triangles.");
            Save();
            Debug.Log("[Performance] DONE");
        }

        const float RunwayX = 300f;

        static ProfilerRecorder Record(ProfilerCategory category, string name) => ProfilerRecorder.StartNew(category, name, 1);

        IEnumerator Look(string label, Vector3 from, Vector3 to)
        {
            rig.MatchOriginUpCameraForward(Vector3.up, Vector3.ProjectOnPlane(to - from, Vector3.up).normalized);
            rig.MoveCameraToWorldLocation(from);
            yield return Sample(label);
        }

        void Fly(Vector3 position, float climb)
        {
            attitude = Quaternion.Euler(-climb, 0f, 0f);
            hold = attitude * Vector3.forward * 180f;
            jet.Body.position = position;
            jet.transform.position = position;
        }

        void FixedUpdate()
        {
            if (hold == Vector3.zero || jet == null) return;
            jet.Body.rotation = attitude;
            jet.Body.linearVelocity = hold;
            jet.Body.angularVelocity = Vector3.zero;
        }

        /// <summary>Longest frame while a scene swap runs. The flight switch starts by itself; the others are requested.</summary>
        IEnumerator Swap(string label, System.Action request, string wanted = SceneFlow.Airport)
        {
            longest = 0f;
            request?.Invoke();
            float start = Time.realtimeSinceStartup;
            yield return null;
            while ((SceneFlow.Busy || SceneFlow.Instance.CurrentEnvironment != wanted) && Time.realtimeSinceStartup - start < 60f) yield return null;
            table.AppendLine($"| Scene change: {label} | {Time.realtimeSinceStartup - start:0.0} s in total | {longest * 1000f:0} longest | | | | | | | |");
            Save();
        }

        IEnumerator Sample(string label)
        {
            yield return new WaitForSecondsRealtime(Settle);
            frames.Clear();
            cpu = gpu = 0;
            cpuCount = gpuCount = 0;
            measuring = true;
            yield return new WaitForSecondsRealtime(Measure);
            measuring = false;
            float total = 0f;
            foreach (float f in frames) total += f;
            frames.Sort();
            float slow = frames[Mathf.Min(frames.Count - 1, (int)(frames.Count * 0.99f))];
            string Count(ProfilerRecorder r, double scale, string format) => r.Valid && r.LastValue > 0 ? (r.LastValue * scale).ToString(format) : "n/a";
            table.AppendLine($"| {label} | {frames.Count / total:0.0} | {slow * 1000f:0.0} | {(cpuCount > 0 ? (cpu / cpuCount).ToString("0.0") : "n/a")} | " +
                $"{(gpuCount > 0 ? (gpu / gpuCount).ToString("0.0") : "n/a")} | {Count(draws, 1, "0")} | {Count(setPass, 1, "0")} | {Count(triangles, 1, "#,0")} | " +
                $"{Count(appMemory, 1.0 / 1048576, "0")} | {Count(gfxMemory, 1.0 / 1048576, "0")} |");
            Save();
        }

        void Update()
        {
            longest = Mathf.Max(longest, Time.unscaledDeltaTime);
            FrameTimingManager.CaptureFrameTimings();
            if (!measuring) return;
            frames.Add(Time.unscaledDeltaTime);
            if (FrameTimingManager.GetLatestTimings(1, timing) > 0)
            {
                // Main thread without the wait for the display, so spare time shows.
                double work = timing[0].cpuMainThreadFrameTime - timing[0].cpuMainThreadPresentWaitTime;
                if (work > 0) { cpu += work; cpuCount++; }
            }
            // The headset's own measurement when there is one, else Unity's.
            float seconds = 0f;
            foreach (XRDisplaySubsystem d in displays) d.TryGetAppGPUTimeLastFrame(out seconds);
            double milliseconds = seconds > 0f ? seconds * 1000.0 : timing[0].gpuFrameTime;
            if (milliseconds > 0) { gpu += milliseconds; gpuCount++; }
        }

        void Save()
        {
            string path = Path.Combine(Application.persistentDataPath, FileName);
            File.WriteAllText(path, table.ToString());
            Debug.Log("[Performance] " + path + "\n" + table);
        }

        void OnDestroy()
        {
            draws.Dispose(); setPass.Dispose(); triangles.Dispose(); appMemory.Dispose(); gfxMemory.Dispose();
        }
    }
}
#endif
