using AeroSimVR.Combat;
using AeroSimVR.Flight;
using AeroSimVR.Mission;
using AeroSimVR.XR;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FlightSim.Core
{
    /// <summary>
    /// Spawns the aircraft chosen in SessionState (aircraftId) when the Cockpit scene loads. The scene ships with the
    /// F/A-18; if the session asks for another catalog entry, that jet replaces it at the same pose and Akhtar's
    /// EnvironmentSwitch is pointed at the new jet. The Cockpit scene file itself is not changed.
    /// </summary>
    public static class AircraftSelector
    {
        public static event System.Action<GameObject> AircraftSpawned;
        /// <summary>Another system brings the jet itself (AirportSortie).</summary>
        public static bool Suspended;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register()
        {
            Suspended = false;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (Suspended || scene.name != SceneFlow.Cockpit) return;
            var session = SessionState.Instance;
            var catalog = AircraftCatalog.Load();
            if (session == null || catalog == null) return;

            string wanted = session.Data.aircraftId;
            CockpitPilotRig current = null;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var rig in root.GetComponentsInChildren<CockpitPilotRig>(true)) { current = rig; break; }
            if (current == null) return;
            if (current.name == wanted) { SortieSettings.Arm(current.gameObject, wanted, LoadoutPreset.Mixed); return; }    // weapons of the selection menu

            var entry = catalog.Find(wanted);
            if (entry == null)
            {
                Debug.LogWarning("[AircraftSelector] Unknown aircraft '" + wanted + "', keeping " + current.name + ".");
                session.Data.aircraftId = current.name;
                return;
            }

            Replace(current.gameObject, entry, current.transform.position, current.transform.rotation, current.seatPilotOnStart);
        }

        /// <summary>Puts a new, cold jet of the catalogue into the Cockpit scene in place of the old one, with the weapons picked for it.</summary>
        public static GameObject Replace(GameObject old, AircraftCatalog.Entry entry, Vector3 at, Quaternion facing, bool seatPilot)
        {
            Scene scene = old.scene;
            old.SetActive(false);   // stop it running this frame; destroyed at the end of the frame
            // Create it inside an inactive holder: CockpitPilotRig seats the pilot in Awake when seatPilotOnStart is on,
            // so the setting must be copied before any of the jet's code runs.
            var holder = new GameObject("[AircraftSpawn]");
            holder.SetActive(false);
            SceneManager.MoveGameObjectToScene(holder, scene);
            var jet = Object.Instantiate(entry.prefab, at, facing, holder.transform);
            jet.name = entry.id;
            SortieSettings.Arm(jet, entry.id, LoadoutPreset.Mixed);
            var newRig = jet.GetComponent<CockpitPilotRig>();
            if (newRig != null) newRig.seatPilotOnStart = seatPilot;
            jet.transform.SetParent(old.transform.parent, true);   // now it wakes up, with the right settings
            Object.Destroy(holder);
            Object.Destroy(old);

            Repoint(scene, jet);
            Debug.Log("[AircraftSelector] Spawned " + entry.id + " in place of " + old.name + ".");
            AircraftSpawned?.Invoke(jet);
            return jet;
        }

        /// <summary>Points scene objects that referenced the old jet at the new one (today: EnvironmentSwitch).</summary>
        static void Repoint(Scene scene, GameObject jet)
        {
            var flight = jet.GetComponent<FlightModel>();
            var damage = jet.GetComponent<AircraftDamage>();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var sw in root.GetComponentsInChildren<FlightSim.Environments.EnvironmentSwitch>(true))
                {
                    bool was = sw.enabled;
                    sw.enabled = false;          // unsubscribe from the old jet's crash event
                    sw.flight = flight;
                    sw.damage = damage;
                    sw.enabled = was;            // subscribe to the new one
                }
        }
    }
}
