using AeroSimVR.Flight;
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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != SceneFlow.Cockpit) return;
            var session = SessionState.Instance;
            var catalog = AircraftCatalog.Load();
            if (session == null || catalog == null) return;

            string wanted = session.Data.aircraftId;
            CockpitPilotRig current = null;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var rig in root.GetComponentsInChildren<CockpitPilotRig>(true)) { current = rig; break; }
            if (current == null || current.name == wanted) return;

            var entry = catalog.Find(wanted);
            if (entry == null)
            {
                Debug.LogWarning("[AircraftSelector] Unknown aircraft '" + wanted + "', keeping " + current.name + ".");
                session.Data.aircraftId = current.name;
                return;
            }

            var old = current.gameObject;
            old.SetActive(false);   // stop it running this frame; destroyed at the end of the frame
            // Create it inside an inactive holder: CockpitPilotRig seats the pilot in Awake when seatPilotOnStart is on,
            // so the setting must be copied before any of the jet's code runs.
            var holder = new GameObject("[AircraftSpawn]");
            holder.SetActive(false);
            SceneManager.MoveGameObjectToScene(holder, scene);
            var jet = Object.Instantiate(entry.prefab, old.transform.position, old.transform.rotation, holder.transform);
            jet.name = entry.id;
            var newRig = jet.GetComponent<CockpitPilotRig>();
            if (newRig != null) newRig.seatPilotOnStart = current.seatPilotOnStart;
            jet.transform.SetParent(old.transform.parent, true);   // now it wakes up, with the right settings
            Object.Destroy(holder);
            Object.Destroy(old);

            Repoint(scene, jet);
            Debug.Log("[AircraftSelector] Spawned " + entry.id + " in place of " + old.name + ".");
            AircraftSpawned?.Invoke(jet);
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
