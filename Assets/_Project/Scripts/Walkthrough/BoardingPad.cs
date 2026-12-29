using System.Collections;
using AeroSimVR.Mission;
using AeroSimVR.XR;
using FlightSim.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

namespace FlightSim.Walkthrough
{
    /// <summary>
    /// Boarding point (report §2.3: "At the boarding point, one teleport enters the pilot seat").
    /// When the player teleports onto this anchor, the screen fades to black, the jet's CockpitPilotRig seats the
    /// player (it turns walking/teleport off and moves the rig to the pilot's eye), and the screen fades back in.
    /// The pads and the stairs are taken away while the pilot is seated, so that nothing stands in the way of the jet. "CLIMB OUT"
    /// on the pause board puts the pilot back on the ground, with pads and stairs around the jet wherever it is parked.
    /// </summary>
    [RequireComponent(typeof(TeleportationAnchor))]
    public sealed class BoardingPad : MonoBehaviour
    {
        /// <summary>Layer that only teleport targets are on (and the only one the teleport beam looks for).</summary>
        public const int TeleportLayer = 31;

        [Tooltip("Seconds for each half of the fade.")]
        public float fadeSeconds = 0.35f;
        [Tooltip("Launch speed of the teleport arc (m/s). It reaches about v²/10 metres: 16 = 25 m, enough for every pad from its neighbours.")]
        public float beamVelocity = 16f;
        [Tooltip("Radius (m) in which the arc catches a pad; larger than the pad itself, so it is easy to hit from far away.")]
        public float catchRadius = 1f;

        /// <summary>Raised after the player is seated in the cockpit.</summary>
        public static event System.Action Boarded;

        public static bool IsSeated { get; private set; }

        TeleportationAnchor anchor;
        TeleportationAnchor[] pads = System.Array.Empty<TeleportationAnchor>();
        Transform ground, stairs;               // parent of the pads; the steps at the cockpit
        Vector3 groundFromJet, stairsFromGround;
        Quaternion stairsTurn = Quaternion.identity;
        bool boarding;

        void Awake()
        {
            anchor = GetComponent<TeleportationAnchor>();
            IsSeated = false;
        }

        void Start()
        {
            ground = transform.parent != null ? transform.parent : transform;
            pads = ground.GetComponentsInChildren<TeleportationAnchor>(true);
            var stand = GameObject.Find("BoardingStand");
            if (stand != null) { stairs = stand.transform; stairsFromGround = ground.InverseTransformPoint(stairs.position); stairsTurn = Quaternion.Inverse(ground.rotation) * stairs.rotation; }
            var jet = FindFirstObjectByType<CockpitPilotRig>();
            if (jet != null) groundFromJet = Quaternion.Inverse(Heading(jet.transform)) * (ground.position - jet.transform.position);
            PreparePads(pads, catchRadius);
            foreach (var beam in FindObjectsByType<XRRayInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None)) PrepareBeam(beam, beamVelocity);
        }

        /// <summary>Easy to hit, and on a layer of their own.</summary>
        public static void PreparePads(TeleportationAnchor[] pads, float radius)
        {
            foreach (var pad in pads)
                foreach (var c in pad.GetComponentsInChildren<CapsuleCollider>(true))
                {
                    c.gameObject.layer = TeleportLayer;
                    c.isTrigger = true;                         // nobody bumps into the catch area
                    c.radius = Mathf.Max(c.radius, radius / Mathf.Max(0.01f, c.transform.lossyScale.x));
                }
        }

        /// <summary>A longer arc that the jet and the stairs do not stop. Other beams than the teleport arc are left alone.</summary>
        public static void PrepareBeam(XRRayInteractor beam, float velocity)
        {
            if (beam.lineType != XRRayInteractor.LineType.ProjectileCurve) return;
            beam.velocity = velocity;
            beam.raycastMask = 1 << TeleportLayer;
            beam.raycastTriggerInteraction = QueryTriggerInteraction.Collide;
        }

        void OnEnable() { anchor.teleporting.AddListener(OnTeleporting); FlightSim.Environments.EnvironmentSwitch.AirportLeft += OnAirportLeft; }
        void OnDisable() { anchor.teleporting.RemoveListener(OnTeleporting); FlightSim.Environments.EnvironmentSwitch.AirportLeft -= OnAirportLeft; }
        void OnDestroy() { CloseService(); SessionControls.ClimbOut = null; if (stairs != null) Destroy(stairs.gameObject); }

        /// <summary>Once the jet has flown away the tour is over.</summary>
        static void OnAirportLeft()
        {
            if (WalkthroughGuide.Instance != null && WalkthroughGuide.Instance.Running) WalkthroughGuide.Instance.Stop();
        }

        void OnTeleporting(TeleportingEventArgs args) => Board();

        /// <summary>Seats the player now (also callable by the walkthrough or for testing).</summary>
        public void Board()
        {
            if (!boarding && !IsSeated) StartCoroutine(BoardRoutine());
        }

        /// <summary>Takes the pilot out of the parked jet and back to this pad.</summary>
        public void GetOut()
        {
            if (!boarding && IsSeated) StartCoroutine(GetOutRoutine());
        }

        static ScreenFader Fader => SceneFlow.Instance != null ? SceneFlow.Instance.GetComponent<ScreenFader>() : null;

        IEnumerator BoardRoutine()
        {
            boarding = true;
            var fader = Fader;
            if (fader != null) yield return fader.Fade(1f, fadeSeconds);
            yield return null; // let the teleport finish before moving the rig again

            var rig = FindFirstObjectByType<CockpitPilotRig>();
            bool seated = rig != null && rig.SeatPilot();
            if (!seated) Debug.LogWarning("[Walkthrough] Boarding failed: no jet found or a pilot is already seated.");

            if (seated)
            {
                IsSeated = true;
                KeepWith(rig.gameObject.scene);
                ShowGround(false); CloseService();
                SessionControls.ClimbOut = GetOut;
                var session = SessionState.Instance;
                if (session != null) session.Data.view = ViewPoint.Cockpit;
                yield return RigSettling.Settled(rig.SeatedOrigin);           // the headset switches to seated first
                var seat = FindFirstObjectByType<SeatCalibration>();
                if (seat != null) seat.Recenter();
                Boarded?.Invoke();
            }

            yield return null;
            if (fader != null) yield return fader.Fade(0f, fadeSeconds);
            boarding = false;
        }

        IEnumerator GetOutRoutine()
        {
            boarding = true;
            var fader = Fader;
            if (fader != null) yield return fader.Fade(1f, fadeSeconds);
            var rig = FindFirstObjectByType<CockpitPilotRig>();
            var player = rig != null ? rig.SeatedOrigin : null;
            if (player != null) { ServicePoint.TurnOut(rig.gameObject); GatherAround(rig.transform); }
            Quaternion facing = ground.rotation * Quaternion.Euler(0f, 90f, 0f);
            if (player != null && rig.LeaveSeat(transform.position, facing))
            {
                IsSeated = false;
                SessionControls.ClimbOut = null;
                ShowGround(true);
                yield return RigSettling.Settled(player);        // the headset switches to standing first
                CockpitPilotRig.StandAt(player, transform.position, facing);
                var session = SessionState.Instance;
                if (session != null) session.Data.view = ViewPoint.AirportLeft;
                if (WalkthroughGuide.Instance != null) WalkthroughGuide.Instance.BackToBoarding();
                OpenService(rig.gameObject, player);
            }
            yield return null;
            if (fader != null) yield return fader.Fade(0f, fadeSeconds);
            boarding = false;
        }

        ServiceBoard service;
        void OpenService(GameObject jet, Unity.XR.CoreUtils.XROrigin player) =>
            service = ServiceBoard.Open(jet, FlightSim.Environments.AirportHangars.Fleet(), AeroSimVR.Combat.LoadoutPreset.Mixed, player, p => { if (!boarding && !IsSeated && !SceneFlow.Busy) StartCoroutine(Serve(jet, p, player)); });
        void CloseService() { if (service != null) Destroy(service.gameObject); service = null; }

        /// <summary>A fresh jet where the old one stood; the player stays on foot next to it.</summary>
        IEnumerator Serve(GameObject old, GameObject chosen, Unity.XR.CoreUtils.XROrigin player)
        {
            var catalog = AircraftCatalog.Load(); var entry = catalog != null ? System.Array.Find(catalog.aircraft, a => a != null && a.prefab == chosen) : null;
            if (entry == null) yield break;
            boarding = true;
            var fader = Fader;
            if (fader != null) yield return fader.Fade(1f, fadeSeconds);
            CloseService();
            HangarWalk.AtLadder(old, 0f, out Vector3 floor, out Quaternion facing);
            Vector3 at = old.transform.position; at.y = floor.y + SortieManager.StandHeight(chosen);
            GameObject jet = AircraftSelector.Replace(old, entry, at, facing * Quaternion.Euler(0f, -90f, 0f), false);
            var session = SessionState.Instance;
            if (session != null) session.Data.aircraftId = entry.id;
            yield return null;
            GatherAround(jet.transform);
            OpenService(jet, player);
            if (fader != null) yield return fader.Fade(0f, fadeSeconds);
            boarding = false;
        }

        static Quaternion Heading(Transform jet)
        {
            Vector3 f = Vector3.ProjectOnPlane(jet.forward, Vector3.up);
            return f.sqrMagnitude > 0.01f ? Quaternion.LookRotation(f) : Quaternion.identity;
        }

        /// <summary>Pads and stairs stay loaded with the jet when the airport is swapped for the terrain.</summary>
        void KeepWith(Scene scene)
        {
            if (ground.parent == null && ground.gameObject.scene != scene) SceneManager.MoveGameObjectToScene(ground.gameObject, scene);
            if (stairs == null) return;
            stairs.SetParent(null, true);
            if (stairs.gameObject.scene != scene) SceneManager.MoveGameObjectToScene(stairs.gameObject, scene);
        }

        /// <summary>The same places around the jet as at the start, wherever it stands now.</summary>
        void GatherAround(Transform jet)
        {
            Quaternion turn = Heading(jet);
            Vector3 at = jet.position + turn * groundFromJet, beside = jet.position + turn * new Vector3(-4.3f, 0f, 4.1f);
            if (Physics.Raycast(beside, Vector3.down, out var hit, 8f, ~(1 << TeleportLayer), QueryTriggerInteraction.Ignore)) at.y = hit.point.y;
            ground.SetPositionAndRotation(at, turn);
            if (stairs != null) stairs.SetPositionAndRotation(ground.TransformPoint(stairsFromGround), turn * stairsTurn);
        }

        void ShowGround(bool on)
        {
            foreach (var pad in pads)
            {
                if (pad == null) continue;
                pad.enabled = on;
                foreach (Transform part in pad.transform) part.gameObject.SetActive(on);
            }
            if (stairs != null) stairs.gameObject.SetActive(on);
        }
    }
}
