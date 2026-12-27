using AeroSimVR.Audio;
using AeroSimVR.Flight;
using AeroSimVR.World;
using UnityEngine;

namespace AeroSimVR.XR
{
    /// <summary>
    /// Outside camera (2026-12-25): the pilot sees the own jet from behind, from the side, from ahead or passing by, and keeps
    /// flying it. A second camera takes over; the head and the hands stay seated in the cockpit, so the stick and the throttle work
    /// as before. The head's movement in the seat is repeated by the outside camera. The horizon always stays level, and
    /// the view never turns by itself faster than the jet does, which keeps it easy on the stomach.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class OutsideView : MonoBehaviour
    {
        public enum Mode { Cockpit, Chase, Side, Ahead, FlyBy }

        /// <summary>A camera outside the cockpit is in use.</summary>
        public static bool Active { get; private set; }
        public Mode Current { get; private set; }
        public Camera Camera { get; private set; }

        public FlightModel flight;
        [Tooltip("Distance from the jet, metres.")] public float distance = 24f, height = 4.2f;
        public Vector2 zoomLimits = new(12f, 90f);

        Transform rig, head, seat; Camera main; AudioListener mainEars, ears;
        float orbit, lift, zoom = 1f, heading; Vector3 passDirection; float passStart; bool cut;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Active = false;

        void OnEnable() => Application.onBeforeRender += Follow;
        void OnDisable() { Application.onBeforeRender -= Follow; Show(Mode.Cockpit); }

        public void Next() => Show((Mode)(((int)Current + 1) % 5));

        public void Show(Mode mode)
        {
            if (mode == Mode.Cockpit)
            {
                Current = mode; Active = false; CabinAcoustics.External = false;
                if (main != null) main.enabled = true;
                if (mainEars != null) mainEars.enabled = true;
                if (rig != null) { if (Application.isPlaying) Destroy(rig.gameObject); else DestroyImmediate(rig.gameObject); }
                rig = null; Camera = null; main = null;
                return;
            }
            if (rig == null && !Build()) return;
            Current = mode; Active = true; CabinAcoustics.External = true; cut = true; orbit = lift = 0f; zoom = 1f;
            Step(0f);
        }

        bool Build()
        {
            if (flight == null) flight = GetComponent<FlightModel>();
            var adjuster = GetComponent<SeatAdjuster>(); var origin = adjuster != null ? adjuster.origin : null;
            main = origin != null ? origin.Camera : null;
            var hud = GetComponentInChildren<Avionics.HudRenderer>(true);      // the pilot's head as the HUD knows it
            if (main == null && hud != null && hud.eye != null) main = hud.eye.GetComponent<Camera>();
            if (main == null) main = Camera.main;
            if (main == null || flight == null) return false;
            head = main.transform; seat = adjuster != null && adjuster.eyeAnchor != null ? adjuster.eyeAnchor : null;
            rig = new GameObject("Outside View").transform;        // a scene root, so the world shift moves it too
            var g = new GameObject("Outside Camera") { tag = "MainCamera" }; g.transform.SetParent(rig, false);
            Camera = g.AddComponent<Camera>(); Camera.CopyFrom(main); Camera.nearClipPlane = 0.3f;
            mainEars = main.GetComponent<AudioListener>(); ears = g.AddComponent<AudioListener>();
            if (mainEars != null) mainEars.enabled = false;
            main.enabled = false;                                  // only the picture: the head keeps being tracked
            return true;
        }

        /// <summary>Thumbstick of a free hand: x turns around the jet, y goes closer or away; raise with lift.</summary>
        public void Orbit(Vector2 stick, float raise, float dt)
        {
            if (Mathf.Abs(stick.x) > 0.2f) orbit += stick.x * 70f * dt;
            if (Mathf.Abs(stick.y) > 0.2f) zoom = Mathf.Clamp(zoom * Mathf.Exp(-stick.y * 1.1f * dt), zoomLimits.x / distance, zoomLimits.y / distance);
            lift = Mathf.Clamp(lift + raise * dt, -1f, 1f);
        }

        void LateUpdate() { if (Current != Mode.Cockpit) Step(Time.deltaTime); }

        /// <summary>Places the camera for this frame. Public for tests.</summary>
        public void Step(float dt)
        {
            if (rig == null || flight == null) return;
            Transform jet = flight.transform; Vector3 v = flight.Body != null ? flight.Body.linearVelocity : Vector3.zero; bool moving = v.magnitude > 12f;
            Vector3 along = moving ? v : jet.forward; along.y = 0f;
            // a jet going straight up or down has no heading: keep the last one
            if (along.magnitude > (moving ? 0.25f * v.magnitude : 0.25f)) { float want = Mathf.Atan2(along.x, along.z) * Mathf.Rad2Deg; heading = cut ? want : Mathf.LerpAngle(heading, want, 1f - Mathf.Exp(-dt * 2.2f)); }
            float r = distance * zoom;
            if (Current == Mode.FlyBy)
            {
                if (cut || Vector3.Distance(rig.position, jet.position) > passStart * 1.25f) Pass(jet.position, v, moving, zoom);
                cut = false; Follow(); return;
            }
            float side = heading + orbit + Current switch { Mode.Side => 100f, Mode.Ahead => 205f, _ => 0f };
            Quaternion look = Quaternion.Euler(0f, side, 0f);
            float above = (Current == Mode.Chase ? height : height * 0.35f) * Mathf.Sqrt(zoom) + lift * r;
            Vector3 at = jet.position - look * Vector3.forward * (Current == Mode.Chase ? r : r * 0.85f) + Vector3.up * above;
            rig.SetPositionAndRotation(AboveGround(at), look);
            cut = false; Follow();
        }

        /// <summary>A place beside the path ahead; the jet comes from one side and leaves on the other, the pilot turns the head.</summary>
        void Pass(Vector3 jet, Vector3 v, bool moving, float near)
        {
            Vector3 dir = moving ? v.normalized : flight.transform.forward; Vector3 flat = new Vector3(dir.x, 0f, dir.z).normalized; if (flat.sqrMagnitude < 0.5f) flat = Vector3.forward;
            float lead = moving ? Mathf.Max(60f, v.magnitude * 1.5f) : 12f; Vector3 beside = Vector3.Cross(Vector3.up, flat) * (moving ? 30f * near : 22f * near);
            Vector3 at = AboveGround(jet + dir * lead + beside + Vector3.down * (moving ? 5f : -1f)); passStart = Mathf.Max(Vector3.Distance(at, jet), 60f);
            // halfway between the jet now and the nearest point of its path
            Vector3 face = Vector3.Slerp((jet - at).normalized, -beside.normalized, 0.45f); face.y = 0f;
            rig.SetPositionAndRotation(at, Quaternion.LookRotation(face.sqrMagnitude > 0.01f ? face : flat));
        }

        static Vector3 AboveGround(Vector3 p)
        {
            if (GroundMap.TryHeight(p.x, p.z, out float ground)) p.y = Mathf.Max(p.y, ground + 2f);
            if (Physics.Raycast(p + Vector3.up * 40f, Vector3.down, out var hit, 41.5f, ~0, QueryTriggerInteraction.Ignore) && hit.rigidbody == null && hit.distance > 5f) p.y = Mathf.Max(p.y, hit.point.y + 1.5f);
            return p;
        }

        /// <summary>Repeats the head's pose in the seat. Runs again just before drawing, when the headset gives its latest pose.</summary>
        [BeforeRenderOrder(30000)]
        void Follow()
        {
            if (Camera == null || head == null) return;
            Transform jet = flight.transform; Vector3 anchor = seat != null ? seat.position : head.position;
            Camera.transform.localPosition = jet.InverseTransformDirection(head.position - anchor); Camera.transform.localRotation = Quaternion.Inverse(jet.rotation) * head.rotation;
        }

        /// <summary>Ray of a cockpit hand as it looks from the outside camera.</summary>
        public Ray Outside(Vector3 position, Vector3 direction)
        {
            Transform c = Camera.transform; return new Ray(c.TransformPoint(Quaternion.Inverse(head.rotation) * (position - head.position)), c.rotation * (Quaternion.Inverse(head.rotation) * direction));
        }
    }
}
