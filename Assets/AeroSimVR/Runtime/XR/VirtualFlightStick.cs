using AeroSimVR.Flight;
using UnityEngine;

namespace AeroSimVR.XR
{
    /// <summary>
    /// Grab-operated centre stick. Orientation mapping: at grab the controller's aircraft-local rotation q0 is stored;
    /// the relative rotation's forward tilt gives pitch and its sideways tilt gives roll. Tilting the hand forward
    /// pushes the stick forward (nose down). On release the command springs back to neutral (trim is separate).
    /// </summary>
    public sealed class VirtualFlightStick : CockpitGrabControl
    {
        public AircraftCommandBuffer commands;
        [Tooltip("Visual stick that pivots at its base (its parent should be aligned with the aircraft).")]
        public Transform stickVisual;
        [Range(5, 45)] public float maxHandAngleDegrees = 22f;
        [Range(5, 30)] public float maxVisualAngleDegrees = 18f;
        [Range(0, 0.5f)] public float deadZone = 0.06f;
        [Range(0, 1)] public float expo = 0.3f;
        [Tooltip("Twisting the held stick commands yaw (rudder), full deflection at this many degrees.")]
        [Range(5, 60)] public float maxTwistDegrees = 30f;
        [Range(0, 0.5f)] public float twistDeadZone = 0.18f;
        [Tooltip("Hand travel (m) from the grab point for full deflection when moving the hand like a real stick top. 0 = tilt only.")]
        [Min(0)] public float fullDeflectionTravel = 0.07f;
        [Tooltip("Seconds for the released stick to return to neutral.")]
        [Min(0.01f)] public float returnSeconds = 0.15f;

        public float Pitch { get; private set; }
        public float Roll { get; private set; }
        public float Yaw { get; private set; }

        Quaternion q0;
        Vector3 p0;
        Quaternion visualRest;   // stick rotation relative to the aircraft frame at rest
        bool hasRest;

        protected override void OnEnable()
        {
            base.OnEnable();
            EnsureRest();
        }

        void EnsureRest()
        {
            if (stickVisual != null && !hasRest) { visualRest = Quaternion.Inverse(Frame.rotation) * stickVisual.rotation; hasRest = true; }
        }

        protected override bool OnAcquire(CockpitHand hand)
        {
            if (commands != null && !commands.TryAcquireStick(CommandSource.VirtualStick)) return false;
            q0 = LocalRotation(hand);
            p0 = LocalPosition(hand);
            return true;
        }

        public override void Rebase(CockpitHand hand)
        {
            q0 = LocalRotation(hand) * Quaternion.Inverse(DeflectionRotation());
            p0 = LocalPosition(hand) - new Vector3(Roll, 0f, -Pitch) * fullDeflectionTravel;
        }

        /// <summary>Hand displacement (aircraft frame) as stick deflection: back = nose up, right = roll right.</summary>
        public static Vector2 MapTravel(Vector3 delta, float travel) =>
            travel <= 0f ? Vector2.zero : new Vector2(Mathf.Clamp(-delta.z / travel, -1f, 1f), Mathf.Clamp(delta.x / travel, -1f, 1f));

        /// <summary>Pure mapping from relative hand rotation to (pitch, roll) commands. Positive pitch = nose up.</summary>
        public static Vector2 MapRotation(Quaternion relative, float maxAngle, float deadZone, float expo)
        {
            Vector3 f = relative * Vector3.forward;
            Vector3 u = relative * Vector3.up;
            float pitchDeg = Mathf.Atan2(f.y, f.z) * Mathf.Rad2Deg;   // hand tilted back = stick pulled = nose up
            float rollDeg = Mathf.Atan2(u.x, u.y) * Mathf.Rad2Deg;    // hand rolled right = roll right
            return new Vector2(
                FlightInputShaping.Axis(pitchDeg / maxAngle, deadZone, expo),
                FlightInputShaping.Axis(rollDeg / maxAngle, deadZone, expo));
        }

        /// <summary>Twist of the hand about the aircraft vertical, as a yaw command (+1 = nose right).</summary>
        public static float MapTwist(Quaternion relative, float maxTwist, float deadZone)
        {
            Vector3 f = relative * Vector3.forward;
            float twistDeg = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
            return FlightInputShaping.Axis(twistDeg / maxTwist, deadZone, 0f);
        }

        public override void HoldUpdate(CockpitHand hand, float dt)
        {
            var relative = Quaternion.Inverse(q0) * LocalRotation(hand);
            var m = MapRotation(relative, maxHandAngleDegrees, deadZone, expo);
            // Moving the hand (like holding a real stick top) and tilting the wrist both deflect the stick.
            var t = MapTravel(LocalPosition(hand) - p0, fullDeflectionTravel);
            SetDeflection(Mathf.Clamp(m.y + FlightInputShaping.Axis(t.y, deadZone, expo), -1f, 1f),
                          Mathf.Clamp(m.x + FlightInputShaping.Axis(t.x, deadZone, expo), -1f, 1f));
            Yaw = MapTwist(relative, maxTwistDegrees, twistDeadZone);
            if (commands != null) commands.yaw = Yaw;
        }

        protected override void OnRelease(CockpitHand hand)
        {
            if (commands == null) return;
            commands.pitch = 0f; commands.roll = 0f; commands.yaw = 0f; Yaw = 0f;   // stick springs to neutral; trim is separate
            commands.ReleaseStick(CommandSource.VirtualStick);
        }

        void Update()
        {
            if (!IsHeld && (Pitch != 0f || Roll != 0f))
            {
                float k = 1f - Mathf.Exp(-Time.deltaTime / returnSeconds);
                SetDeflection(Mathf.Abs(Roll) < 0.01f ? 0f : Roll * (1f - k), Mathf.Abs(Pitch) < 0.01f ? 0f : Pitch * (1f - k));
            }
        }

        public void SetDeflection(float roll, float pitch)
        {
            Roll = Mathf.Clamp(roll, -1f, 1f);
            Pitch = Mathf.Clamp(pitch, -1f, 1f);
            if (IsHeld && commands != null) { commands.pitch = Pitch; commands.roll = Roll; }
            // Deflection is applied in aircraft axes, so imported pivot orientation does not matter.
            EnsureRest();
            if (stickVisual != null && hasRest)
                stickVisual.rotation = Frame.rotation * DeflectionRotation() * visualRest;
        }

        Quaternion DeflectionRotation() =>
            Quaternion.Euler(-Pitch * maxVisualAngleDegrees, 0f, -Roll * maxVisualAngleDegrees);
    }
}
