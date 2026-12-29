using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;

namespace AeroSimVR.XR
{
    /// <summary>
    /// Makes the aircraft prefab drag-and-drop: when play starts and no pilot is seated (SeatAdjuster has no XR Origin),
    /// it seats the scene's XR Origin in the cockpit, or builds a minimal seated rig (head camera and two tracked
    /// controllers with <see cref="CockpitHand"/>) when the scene has none. A scene that already wires a pilot rig,
    /// such as the flight-test scene, is left untouched.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public sealed class CockpitPilotRig : MonoBehaviour
    {
        [Tooltip("Seat a pilot when play starts if none is assigned. Turn off for parked or scripted aircraft.")]
        public bool seatPilotOnStart = true;
        [Tooltip("Use an XR Origin already in the scene (parented into the cockpit) before building one.")]
        public bool useSceneXrOrigin = true;
        [Tooltip("Camera far clip for the rig this builds (metres).")]
        public float farClip = 25500f;
        [Tooltip("Height of the tracking origin below the eye in Device tracking mode (metres).")]
        public float cameraYOffset = 1.2f;
        [Tooltip("When it builds a rig, switch off other MainCamera cameras so they do not render over the pilot's view.")]
        public bool disableOtherMainCameras = true;

        [Tooltip("Vertex-colour material of the pilot's gloves.")] public Material gloveMaterial;

        public XROrigin SeatedOrigin { get; private set; }
        public bool BuiltRig { get; private set; }
        public SeatCalibration CreatedCalibration { get; private set; }

        void Awake()
        {
            if (seatPilotOnStart) { SeatPilot(); return; }
            var seat = GetComponent<SeatAdjuster>();
            if (seat == null || seat.origin == null) Attend(false);      // the pilot is still on foot
        }

        /// <summary>Nobody in the seat: the thumbsticks and buttons of a pilot on foot must not work the parked jet.</summary>
        void Attend(bool seated)
        {
            foreach (var b in new Behaviour[] { GetComponent<ControllerFlightInput>(), GetComponent<ContextControls>(), GetComponent<ControlHints>(), GetComponentInChildren<Avionics.HelmetDisplay>(true) })
                if (b != null) b.enabled = seated;
            Audio.CabinAcoustics.External = !seated;
            if (seated) Mission.FlightRadio.Attach(gameObject); else if (TryGetComponent(out Mission.FlightRadio radio)) radio.enabled = false;
        }
        void Start() => WearGloves();      // also for a rig the scene seated itself

        /// <summary>Gives every hand in this cockpit its glove; safe to call again.</summary>
        public void WearGloves()
        {
            foreach (var h in GetComponentsInChildren<CockpitHand>(true)) PilotGlove.Attach(h, transform, EyeAnchor(GetComponent<SeatAdjuster>()), gloveMaterial);
        }

        /// <summary>Seats the scene's XR Origin or a built rig in the cockpit. False if a pilot was already wired in.</summary>
        public bool SeatPilot()
        {
            var seat = GetComponent<SeatAdjuster>();
            if (seat != null && seat.origin != null) return false;        // the scene already seats a pilot
            var eye = EyeAnchor(seat);
            if (eye == null) { Debug.LogWarning("[AeroSim] CockpitPilotRig: no PilotEye/SeatEyeAnchor, pilot not seated.", this); return false; }

            XROrigin origin = null;
            if (useSceneXrOrigin)
                foreach (var o in FindObjectsByType<XROrigin>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                    if (o.GetComponentInParent<CockpitPilotRig>() == null) { origin = o; break; }   // not already in another jet
            if (origin == null) { origin = BuildRig(); BuiltRig = true; }
            else
            {
                if (origin.TryGetComponent(out StandGuard guard)) DestroyImmediate(guard);      // boarded again within seconds
                before = new RigMemory(origin); PrepareSceneRig(origin);
            }

            Seat(origin, eye);
            if (seat != null) seat.origin = origin;
            var calibration = FindAnyObjectByType<SeatCalibration>();
            if (calibration == null) calibration = CreatedCalibration = new GameObject("Simulation Session").AddComponent<SeatCalibration>();
            if (calibration.origin == null) calibration.origin = origin;
            if (calibration.eyeAnchor == null) calibration.eyeAnchor = eye;
            foreach (var hud in GetComponentsInChildren<Avionics.HudRenderer>(true))
                if (hud.eye == null && origin.Camera != null) hud.eye = origin.Camera.transform;
            // The starter rig starts drawing at 1 cm: with a 120 km view that breaks the shadow culler now and then (native crash).
            if (origin.Camera != null) origin.Camera.nearClipPlane = Mathf.Max(origin.Camera.nearClipPlane, 0.1f);
            SeatedOrigin = origin;
            WearGloves();
            before?.KeepChanges();
            Attend(true);
            Debug.Log($"[AeroSim] Pilot seated in {name} ({(BuiltRig ? "built rig" : "scene XR Origin " + origin.name)}).");
            return true;
        }

        RigMemory before;

        /// <summary>The pilot climbs out: the jet is left with idle throttle and the parking brake set, and the rig gets back everything
        /// that <see cref="SeatPilot"/> changed on it (a rig that was built for the seat goes away). The pilot stands
        /// at the given point next to the jet before the body becomes solid again: inside the cockpit it pushed the nose off the jet.
        /// After <see cref="RigSettling.Settled"/>, <see cref="StandAt"/> corrects for the head pose; SeatPilot seats the pilot again. False if nobody sat here.</summary>
        public bool LeaveSeat(Vector3 ground, Quaternion facing)
        {
            var origin = SeatedOrigin;
            if (origin == null) return false;
            if (TryGetComponent(out OutsideView view)) view.Show(OutsideView.Mode.Cockpit);
            foreach (var h in origin.GetComponentsInChildren<CockpitHand>(true))
            {
                h.ReleaseHeld(); h.EndPoke();
                if (h.Glove != null) { var g = h.Glove.gameObject; h.Glove = null; Remove(g); }
            }
            Attend(false);
            if (TryGetComponent(out Flight.AircraftCommandBuffer c)) { c.Throttle = 0f; c.pitch = c.roll = c.yaw = c.brake = 0f; }
            if (TryGetComponent(out Flight.AircraftSystems systems)) systems.SetSwitch(Flight.SwitchFunction.ParkingBrake, 1);
            if (TryGetComponent(out SeatAdjuster seat)) seat.origin = null;
            foreach (var s in FindObjectsByType<SeatCalibration>(FindObjectsInactive.Include, FindObjectsSortMode.None)) if (s.origin == origin) s.origin = null;
            if (BuiltRig) { origin.gameObject.SetActive(false); Remove(origin.gameObject); }
            else before?.Restore(ground, facing);
            before = null; SeatedOrigin = null; BuiltRig = false;
            Debug.Log($"[AeroSim] Pilot climbed out of {name}.");
            return true;
        }

        static void Remove(Object o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        /// <summary>Puts a standing player with the head above this point of the ground, looking along the given direction.</summary>
        /// <param name="rigHeight">How far the given point lies above the floor.</param>
        public static void StandAt(XROrigin origin, Vector3 ground, Quaternion facing, float rigHeight = 0f)
        {
            var body = origin.GetComponent<CharacterController>(); bool solid = body != null && body.enabled;
            if (solid) body.enabled = false;            // it would pull the rig back to where it was
            origin.transform.rotation = facing;
            if (origin.Camera != null) origin.MatchOriginUpCameraForward(Vector3.up, facing * Vector3.forward);
            Vector3 head = origin.Camera != null ? origin.Camera.transform.position : origin.transform.position, p = origin.transform.position;
            origin.transform.position = new Vector3(p.x + ground.x - head.x, ground.y, p.z + ground.z - head.z);
            if (Application.isPlaying && origin.Camera != null) { RigSettling.StandUp(origin, ground.y - rigHeight); StandGuard.Hold(origin, rigHeight); }
            if (solid) body.enabled = true;
        }

        /// <summary>The height reference a walking player's rig works with. The seat switches the headset to "seated" (zero = the eyes at the
        /// start); a rig that asks for nothing in particular never switched it back, so the pilot stood a metre too low after climbing out
        /// (2026-12-28). It means the floor even if the headset is on "seated" just now: that is left over from the last flight.</summary>
        public static XROrigin.TrackingOriginMode StandingMode(XROrigin o) =>
            o.RequestedTrackingOriginMode != XROrigin.TrackingOriginMode.NotSpecified ? o.RequestedTrackingOriginMode : XROrigin.TrackingOriginMode.Floor;

        /// <summary>What a rig looked like before it was seated. Only what the seating itself changed is put back, because other
        /// systems (controllers coming and going) keep working on the rig in the meantime.</summary>
        sealed class RigMemory
        {
            readonly XROrigin origin; readonly Transform parent; readonly XROrigin.TrackingOriginMode mode; readonly float yOffset; readonly Vector3 floor;
            readonly HashSet<CockpitHand> hands; readonly Dictionary<Object, bool> on;

            public RigMemory(XROrigin o)
            {
                origin = o; parent = o.transform.parent; mode = StandingMode(o); yOffset = o.CameraYOffset;
                if (o.CameraFloorOffsetObject != null) floor = o.CameraFloorOffsetObject.transform.localPosition;
                hands = new HashSet<CockpitHand>(o.GetComponentsInChildren<CockpitHand>(true)); on = States();
            }

            Dictionary<Object, bool> States()
            {
                var d = new Dictionary<Object, bool>();
                foreach (var t in origin.GetComponentsInChildren<Transform>(true)) d[t.gameObject] = t.gameObject.activeSelf;
                foreach (var c in origin.GetComponentsInChildren<Component>(true))
                    if (c is Behaviour b) d[b] = b.enabled; else if (c is Renderer r) d[r] = r.enabled; else if (c is Collider k) d[k] = k.enabled;
                return d;
            }

            public void KeepChanges() { foreach (var s in States()) if (on.TryGetValue(s.Key, out bool was) && was == s.Value) on.Remove(s.Key); }

            public void Restore(Vector3 ground, Quaternion facing)
            {
                foreach (var h in origin.GetComponentsInChildren<CockpitHand>(true)) if (!hands.Contains(h)) { h.enabled = false; Remove(h); }
                origin.transform.SetParent(parent, true);
                origin.CameraYOffset = yOffset; origin.RequestedTrackingOriginMode = mode;
                if (origin.CameraFloorOffsetObject != null) origin.CameraFloorOffsetObject.transform.localPosition = floor;
                StandAt(origin, ground, facing); Physics.SyncTransforms();
                foreach (var s in on) if (s.Key is GameObject g && g != null) g.SetActive(s.Value);
                foreach (var s in on)
                    if (s.Key == null) continue;
                    else if (s.Key is Behaviour b) b.enabled = s.Value; else if (s.Key is Renderer r) r.enabled = s.Value; else if (s.Key is Collider k) k.enabled = s.Value;
            }
        }

        Transform EyeAnchor(SeatAdjuster seat)
        {
            if (seat != null && seat.eyeAnchor != null) return seat.eyeAnchor;
            var rig = GetComponent<Flight.ControlSurfaceRig>();
            return rig != null ? rig.pilotEye : null;
        }

        void Seat(XROrigin origin, Transform eye)
        {
            origin.transform.SetParent(transform, true);
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Device;
            origin.CameraYOffset = cameraYOffset;
            if (origin.CameraFloorOffsetObject != null)
                origin.CameraFloorOffsetObject.transform.localPosition = new Vector3(0f, cameraYOffset, 0f);
            origin.transform.SetPositionAndRotation(eye.position - transform.up * cameraYOffset, transform.rotation);
        }

        /// <summary>Seats someone else's rig: no walking, no body collider, cockpit hands on its controllers.</summary>
        public static void PrepareSceneRig(XROrigin origin)
        {
            var character = origin.GetComponent<CharacterController>();
            if (character != null) character.enabled = false;
            foreach (var b in origin.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Locomotion.LocomotionProvider>(true))
                b.enabled = false;
            QuietInteractors(origin);
            if (origin.GetComponentInChildren<CockpitHand>(true) != null) return;
            foreach (var hand in new[] { Hand.Left, Hand.Right })
            {
                var controller = FindController(origin, hand);
                if (controller != null) { var h = controller.gameObject.AddComponent<CockpitHand>(); h.hand = hand; h.Rebind(); }
                else Debug.LogWarning($"[AeroSim] CockpitPilotRig: no {hand} controller found on {origin.name}.", origin);
            }
        }

        /// <summary>The one object of a rig that follows this controller. Rigs also hold helper objects with nearly the same name
        /// ("Left Controller Teleport Stabilized Origin"), so the tracked one wins and otherwise the one nearest to the root.</summary>
        public static Transform FindController(XROrigin origin, Hand hand)
        {
            string side = hand == Hand.Left ? "left" : "right"; Transform best = null; int bestScore = int.MaxValue;
            foreach (var t in origin.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLowerInvariant();
                if (!n.Contains(side) || !n.Contains("controller")) continue;
                if (n.Contains("visual") || n.Contains("model") || n.Contains("interactor") || n.Contains("stabilized") || n.Contains("attach")) continue;
                int depth = 0; for (var p = t; p != null && p != origin.transform; p = p.parent) depth++;
                int score = depth + (t.GetComponent<TrackedPoseDriver>() != null ? 0 : 1000);
                if (score < bestScore) { best = t; bestScore = score; }
            }
            return best;
        }

        /// <summary>Switches off the pointing, grabbing and teleport beams of someone else's rig: in the cockpit and on the walk to
        /// the jet the sticks and triggers have other work, and a beam would show up with every push of a thumbstick.</summary>
        public static void QuietInteractors(XROrigin origin)
        {
            // This one (from the XRI samples, so known by name only) would switch the teleport beam on again.
            foreach (var b in origin.GetComponentsInChildren<MonoBehaviour>(true))
                if (b != null && b.GetType().Name == "ControllerInputActionManager") b.enabled = false;
            foreach (var i in origin.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Interactors.XRBaseInteractor>(true))
                if (i.GetComponent<TrackedPoseDriver>() != null) i.enabled = false; else i.gameObject.SetActive(false);
        }

        XROrigin BuildRig()
        {
            // Other scene cameras would render on top of / instead of the pilot's view.
            if (disableOtherMainCameras)
                foreach (var c in FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                    if (c.CompareTag("MainCamera")) c.gameObject.SetActive(false);

            var root = new GameObject("Seated XR Origin (AeroSim)");
            root.SetActive(false);
            var offset = new GameObject("Camera Offset").transform;
            offset.SetParent(root.transform, false);
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            camGo.transform.SetParent(offset, false);
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.1f;       // depth precision far away halves with the near distance (24-bit on the headset)
            cam.farClipPlane = farClip;
            camGo.AddComponent<AudioListener>();
            var head = camGo.AddComponent<TrackedPoseDriver>();
            head.positionInput = new InputActionProperty(Action("Head Position", "<XRHMD>/centerEyePosition", "Vector3"));
            head.rotationInput = new InputActionProperty(Action("Head Rotation", "<XRHMD>/centerEyeRotation", "Quaternion"));
            head.trackingStateInput = new InputActionProperty(Action("Head Tracking", "<XRHMD>/trackingState", "Integer"));

            foreach (var (hand, side) in new[] { (Hand.Left, "{LeftHand}"), (Hand.Right, "{RightHand}") })
            {
                var c = new GameObject(hand + " Controller");
                c.transform.SetParent(offset, false);
                var tpd = c.AddComponent<TrackedPoseDriver>();
                tpd.positionInput = new InputActionProperty(Action(hand + " Position", "<XRController>" + side + "/devicePosition", "Vector3"));
                tpd.rotationInput = new InputActionProperty(Action(hand + " Rotation", "<XRController>" + side + "/deviceRotation", "Quaternion"));
                tpd.trackingStateInput = new InputActionProperty(Action(hand + " Tracking", "<XRController>" + side + "/trackingState", "Integer"));
                c.AddComponent<CockpitHand>().hand = hand;
            }

            var origin = root.AddComponent<XROrigin>();
            origin.Origin = root;
            origin.CameraFloorOffsetObject = offset.gameObject;
            origin.Camera = cam;
            root.SetActive(true);
            return origin;
        }

        static InputAction Action(string name, string binding, string type)
        {
            var a = new InputAction(name, InputActionType.Value, binding, expectedControlType: type);
            a.Enable();
            return a;
        }
    }
}
