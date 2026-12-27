using System.Collections;
using AeroSimVR.XR;
using FlightSim.Core;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

namespace FlightSim.Walkthrough
{
    /// <summary>
    /// Boarding point (report §2.3: "At the boarding point, one teleport enters the pilot seat").
    /// When the player teleports onto this anchor, the screen fades to black, the jet's CockpitPilotRig seats the
    /// player (it turns walking/teleport off and moves the rig to the pilot's eye), and the screen fades back in.
    /// Uses the jet's own seating code; nothing in AeroSimVR is changed.
    /// </summary>
    [RequireComponent(typeof(TeleportationAnchor))]
    public sealed class BoardingPad : MonoBehaviour
    {
        [Tooltip("Seconds for each half of the fade.")]
        public float fadeSeconds = 0.35f;

        /// <summary>Raised after the player is seated in the cockpit.</summary>
        public static event System.Action Boarded;

        public static bool IsSeated { get; private set; }

        TeleportationAnchor anchor;
        bool boarding;

        void Awake()
        {
            anchor = GetComponent<TeleportationAnchor>();
            IsSeated = false;
        }

        void OnEnable() => anchor.teleporting.AddListener(OnTeleporting);
        void OnDisable() => anchor.teleporting.RemoveListener(OnTeleporting);

        void OnTeleporting(TeleportingEventArgs args) => Board();

        /// <summary>Seats the player now (also callable by the walkthrough or for testing).</summary>
        public void Board()
        {
            if (!boarding && !IsSeated) StartCoroutine(BoardRoutine());
        }

        IEnumerator BoardRoutine()
        {
            boarding = true;
            var fader = SceneFlow.Instance != null ? SceneFlow.Instance.GetComponent<ScreenFader>() : null;
            if (fader != null) yield return fader.Fade(1f, fadeSeconds);
            yield return null; // let the teleport finish before moving the rig again

            var rig = FindFirstObjectByType<CockpitPilotRig>();
            bool seated = rig != null && rig.SeatPilot();
            if (!seated) Debug.LogWarning("[Walkthrough] Boarding failed: no jet found or a pilot is already seated.");

            if (seated)
            {
                IsSeated = true;
                var session = SessionState.Instance;
                if (session != null) session.Data.view = ViewPoint.Cockpit;
                Boarded?.Invoke();
            }

            yield return null;
            if (fader != null) yield return fader.Fade(0f, fadeSeconds);
            boarding = false;
        }
    }
}
