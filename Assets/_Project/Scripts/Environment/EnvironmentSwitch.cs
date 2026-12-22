using AeroSimVR.Flight;
using FlightSim.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FlightSim.Environments
{
    /// <summary>
    /// Lives in the Cockpit scene with the jet, which stays loaded while SceneFlow swaps the world around it.
    /// Climbing through <see cref="switchAltitude"/> over the airport loads the Terrain world. Position, heading and
    /// speed carry over: both worlds share the same coordinates and runway. After a crash the jet starts again at the airport.
    /// </summary>
    public sealed class EnvironmentSwitch : MonoBehaviour
    {
        public FlightModel flight;
        public AircraftDamage damage;
        [Tooltip("Height above the airport (m) at which the Terrain world takes over.")]
        [Min(100)] public float switchAltitude = 500f;

        bool holding, resetPending;

        void OnEnable()
        {
            SceneManager.activeSceneChanged += OnActiveSceneChanged;
            if (damage != null) damage.CrashReset += OnCrashReset;
            Hold(SceneManager.GetActiveScene() == gameObject.scene);
        }

        void OnDisable()
        {
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            if (damage != null) damage.CrashReset -= OnCrashReset;
            Hold(false);
        }

        // The Cockpit is the active scene only while no world is loaded.
        void OnActiveSceneChanged(Scene from, Scene to) => Hold(to == gameObject.scene);

        /// <summary>Stops time while there is no ground under the jet, so it neither falls nor drifts during the load.</summary>
        void Hold(bool hold)
        {
            if (hold == holding) return;
            holding = hold;
            Time.timeScale = hold ? 0f : 1f;
        }

        void OnCrashReset() => resetPending = true;

        void Update()
        {
            SceneFlow flow = SceneFlow.Instance;
            if (flow == null || SceneFlow.Busy) return;
            if (resetPending)
            {
                resetPending = false;
                flow.RestartEnvironment(SceneFlow.Airport);
            }
            else if (flow.CurrentEnvironment == SceneFlow.Airport && ShouldSwitch())
                flow.EnterEnvironment(SceneFlow.Terrain);
        }

        bool ShouldSwitch() => flight != null && !flight.State.onGround && flight.State.altitude > switchAltitude
                               && (damage == null || !damage.Crashed);
    }
}
