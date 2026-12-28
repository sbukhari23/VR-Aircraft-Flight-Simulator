using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FlightSim.Core
{
    public enum ViewPoint { AirportFront, AirportLeft, AirportRight, AirportRear, Cockpit }
    public enum TimeOfDay { Day, Dusk }
    public enum FailureType { None, EngineFailure, HydraulicFailure, ElectricalFailure, ControlSurfaceJam }

    /// <summary>All persistent session data. Plain serialisable fields so JsonUtility can save it.</summary>
    [Serializable]
    public sealed class SessionData
    {
        public int version = 1;
        public string savedAtUtc = "";
        public string lastScene = "";

        [Header("Calibration")]
        public Vector2 seatOffset;          // x = forward, y = up (matches AeroSimVR SeatAdjuster.Offset)
        public float eyeHeightOffset;       // metres added after recenter

        [Header("Comfort")]
        public bool vignette = true;
        public bool snapTurn = true;
        public float snapTurnDegrees = 45f;
        public bool smoothMove;             // left-stick walking; off by default (report: point-and-teleport for comfort)
        [Range(0, 1)] public float masterVolume = 0.7f;
        public bool haptics = true;

        [Header("Scenario")]
        public string scenarioId = "guided";   // "guided" (walkthrough) or "free" (no guide), set in the Selection Menu
        public string weather = "clear";
        public FailureType failure = FailureType.None;   // happens in the air (AeroSimVR FailureScenario), set in the Selection Menu
        public AeroSimVR.Flight.FailureSeverity failureSeverity = AeroSimVR.Flight.FailureSeverity.Medium;
        public TimeOfDay timeOfDay = TimeOfDay.Day;

        [Header("View")]
        public ViewPoint view = ViewPoint.AirportFront;

        [Header("Aircraft")]
        public string aircraftId = "FA18Inspired";
        public bool enginesRunning;
        public bool airborne;
    }

    /// <summary>
    /// Persistent session object (report §2.3). Created automatically before the first scene loads, survives
    /// scene changes, and saves its data as JSON at every scene transition. Keeps the previous good save as a
    /// backup so a failed scene load can restore it.
    /// </summary>
    public sealed class SessionState : MonoBehaviour
    {
        const string FileName = "session.json";
        const string BackupName = "session.last-good.json";

        public static SessionState Instance { get; private set; }
        public SessionData Data = new SessionData();

        /// <summary>Raised after Load or RestoreLastGood replaces Data.</summary>
        public static event Action<SessionData> Loaded;

        static string SavePath => Path.Combine(Application.persistentDataPath, FileName);
        static string BackupPath => Path.Combine(Application.persistentDataPath, BackupName);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Bootstrap()
        {
            if (Instance != null) return;
            var go = new GameObject("[SessionState]");
            go.AddComponent<SessionState>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            Load();
            SceneManager.activeSceneChanged += OnActiveSceneChanged;
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            Instance = null;
        }

        void OnApplicationPause(bool paused) { if (paused) Save("pause"); }
        void OnApplicationQuit() => Save("quit");

        void OnActiveSceneChanged(Scene from, Scene to)
        {
            Data.lastScene = to.name;
            Save("scene " + from.name + " -> " + to.name);
        }

        /// <summary>Writes Data to disk. The previous save becomes the backup first.</summary>
        public void Save(string reason = "")
        {
            try
            {
                Data.savedAtUtc = DateTime.UtcNow.ToString("o");
                if (File.Exists(SavePath)) File.Copy(SavePath, BackupPath, true);
                string tmp = SavePath + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(Data, true));
                if (File.Exists(SavePath)) File.Delete(SavePath);
                File.Move(tmp, SavePath);
                Debug.Log("[Session] Saved (" + reason + ")");
            }
            catch (Exception e) { Debug.LogWarning("[Session] Save failed: " + e.Message); }
        }

        /// <summary>Loads the main save, falling back to the backup, then to defaults.</summary>
        public void Load()
        {
            if (TryRead(SavePath, out var d) || TryRead(BackupPath, out d)) Data = d;
            else Data = new SessionData();
            Loaded?.Invoke(Data);
        }

        /// <summary>
        /// Restores the last good save (call when a scene fails to load). A failed load never saves, so the latest
        /// file is the last good state; the backup is used only if the latest file cannot be read.
        /// </summary>
        public bool RestoreLastGood()
        {
            if (!TryRead(SavePath, out var d) && !TryRead(BackupPath, out d)) return false;
            Data = d;
            Loaded?.Invoke(Data);
            Debug.Log("[Session] Restored last good state (scene " + d.lastScene + ")");
            return true;
        }

        /// <summary>Deletes saved files and resets to defaults.</summary>
        public void ResetToDefaults()
        {
            try { if (File.Exists(SavePath)) File.Delete(SavePath); if (File.Exists(BackupPath)) File.Delete(BackupPath); }
            catch (Exception e) { Debug.LogWarning("[Session] Reset failed: " + e.Message); }
            Data = new SessionData();
            Loaded?.Invoke(Data);
        }

        static bool TryRead(string path, out SessionData data)
        {
            data = null;
            try
            {
                if (!File.Exists(path)) return false;
                data = JsonUtility.FromJson<SessionData>(File.ReadAllText(path));
                return data != null;
            }
            catch (Exception e) { Debug.LogWarning("[Session] Could not read " + Path.GetFileName(path) + ": " + e.Message); return false; }
        }
    }
}
