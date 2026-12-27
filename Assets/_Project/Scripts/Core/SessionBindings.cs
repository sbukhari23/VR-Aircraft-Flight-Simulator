using AeroSimVR.Flight;
using AeroSimVR.XR;
using FlightSim.Walkthrough;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;

namespace FlightSim.Core
{
    /// <summary>
    /// Connects SessionState to the running systems (report §2.3: one persistent object holding calibration, comfort
    /// settings, scenario, view and aircraft state). Settings flow out (comfort → XR rig, volume → audio, haptics →
    /// walkthrough, seat offset → SeatAdjuster); live state flows back in (seat offset, engines running, airborne).
    /// Created automatically like SessionState; nothing to add to a scene.
    /// </summary>
    public sealed class SessionBindings : MonoBehaviour
    {
        public static SessionBindings Instance { get; private set; }

        const float Interval = 0.5f;
        float next;
        string applied = "";            // snapshot of the settings last pushed out
        SeatAdjuster seat;
        bool seatRestored;
        AircraftSystems systems;
        FlightModel flight;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (Instance != null) return;
            new GameObject("[SessionBindings]").AddComponent<SessionBindings>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += OnSceneLoaded;
            SessionState.Loaded += OnSessionLoaded;
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SessionState.Loaded -= OnSessionLoaded;
            Instance = null;
        }

        void OnSceneLoaded(Scene s, LoadSceneMode m) { applied = ""; seat = null; seatRestored = false; systems = null; flight = null; next = 0f; }
        void OnSessionLoaded(SessionData d) { applied = ""; seatRestored = false; }

        void Update()
        {
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + Interval;
            var session = SessionState.Instance;
            if (session == null) return;
            var d = session.Data;

            string snapshot = d.snapTurn + "|" + d.snapTurnDegrees + "|" + d.smoothMove + "|" + d.masterVolume + "|" + d.haptics;
            if (snapshot != applied && ApplySettings(d)) applied = snapshot;
            SyncSeat(d);
            ReadAircraftState(d);
        }

        /// <summary>Pushes settings out. Returns false while the rig is not loaded yet (tries again later).</summary>
        bool ApplySettings(SessionData d)
        {
            AudioListener.volume = Mathf.Clamp01(d.masterVolume);

            var guide = WalkthroughGuide.Instance;
            if (guide != null) guide.hapticAmplitude = d.haptics ? 0.35f : 0f;

            var managers = FindObjectsByType<ControllerInputActionManager>(FindObjectsInactive.Include, FindObjectsSortMode.None); // controllers are inactive until tracked
            foreach (var m in managers)
            {
                m.smoothTurnEnabled = !d.snapTurn;
                m.smoothMotionEnabled = d.smoothMove;
            }
            foreach (var snap in FindObjectsByType<SnapTurnProvider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                snap.turnAmount = Mathf.Clamp(d.snapTurnDegrees, 15f, 90f);
            return managers.Length > 0;
        }

        /// <summary>Seat offset: restore the saved one once the jet's SeatAdjuster exists, then keep the session updated.</summary>
        void SyncSeat(SessionData d)
        {
            if (seat == null) { seat = FindFirstObjectByType<SeatAdjuster>(); if (seat == null) return; }
            if (!seatRestored)
            {
                seatRestored = true;
                if (d.seatOffset != Vector2.zero) seat.Apply(d.seatOffset);   // session wins over the jet's own PlayerPrefs
                return;
            }
            d.seatOffset = seat.Offset;
        }

        void ReadAircraftState(SessionData d)
        {
            if (systems == null) { systems = FindFirstObjectByType<AircraftSystems>(); if (systems != null) flight = systems.GetComponent<FlightModel>(); }
            if (systems == null) return;
            d.enginesRunning = systems.EngineStateOf(0) == EngineState.Running || systems.EngineStateOf(1) == EngineState.Running;
            d.airborne = flight != null && !flight.State.onGround;
        }
    }
}
