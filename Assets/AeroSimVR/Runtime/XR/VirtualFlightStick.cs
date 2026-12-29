using AeroSimVR.Flight;
using UnityEngine;

namespace AeroSimVR.XR
{
    /// <summary>
    /// Grab-operated centre stick. At grab the controller's aircraft-local rotation q0 is stored; what the hand has turned
    /// since is measured in the aircraft's axes, never the controller's own, which lean differently in every grip: the lean
    /// of the stick axis gives pitch and roll, the turn about it gives yaw. Tilting the hand forward pushes the stick
    /// forward (nose down). On release the command springs back to neutral (trim is separate).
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
        [Range(5, 60)] public float maxTwistDegrees = 22f;
        [Range(0, 0.5f)] public float twistDeadZone = 0.28f;
        [Tooltip("Sideways dead zone. Larger than the one for pitch: nobody pulls exactly straight back, and a twentieth of roll is thirty degrees of bank ten seconds later.")]
        [Range(0, 0.5f)] public float rollDeadZone = 0.10f;
        [Tooltip("How much the dead zones of roll and twist grow with a full pull or push: the arm turns the wrist while it pulls.")]
        [Range(0, 0.5f)] public float pullDeadZone = 0.15f;
        [Tooltip("Hand travel (m) from the grab point for full deflection when moving the hand like a real stick top. 0 = tilt only.")]
        [Min(0)] public float fullDeflectionTravel = 0.07f;
        [Tooltip("Distance (m) from the wrist to the palm. Twisting the wrist swings the palm sideways by up to this much times sin(twist); that part of the travel is not a roll command.")]
        [Range(0, 0.15f)] public float wristArm = 0.08f;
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
            q0 = Quaternion.Inverse(Quaternion.AngleAxis(Yaw * maxTwistDegrees, Vector3.up)) * LocalRotation(hand);
            p0 = LocalPosition(hand) - new Vector3(Roll, 0f, -Pitch) * fullDeflectionTravel;
        }

        /// <summary>Hand displacement (aircraft frame) as stick deflection: back = nose up, right = roll right.</summary>
        public static Vector2 MapTravel(Vector3 delta, float travel) =>
            travel <= 0f ? Vector2.zero : new Vector2(Mathf.Clamp(-delta.z / travel, -1f, 1f), Mathf.Clamp(delta.x / travel, -1f, 1f));

        /// <summary>How the hand has turned since the grab, in aircraft axes (both rotations are aircraft-local).</summary>
        public static Quaternion Turned(Quaternion atGrab, Quaternion now) => now * Quaternion.Inverse(atGrab);

        /// <summary>Lean of the stick axis as (pitch, roll) commands; a pure twist gives none. Positive pitch = nose up.</summary>
        public static Vector2 MapRotation(Quaternion turned, float maxAngle, float deadZone, float expo)
        {
            Vector3 u = turned * Vector3.up;
            float pitchDeg = Mathf.Atan2(-u.z, u.y) * Mathf.Rad2Deg;  // top of the hand towards the pilot = nose up
            float rollDeg = Mathf.Atan2(u.x, u.y) * Mathf.Rad2Deg;    // top of the hand to the right = roll right
            return new Vector2(
                FlightInputShaping.Axis(pitchDeg / maxAngle, deadZone, expo),
                FlightInputShaping.Axis(rollDeg / maxAngle, deadZone, expo));
        }

        /// <summary>Turn of the hand about the stick axis in degrees, + = clockwise from above (swing-twist split).</summary>
        public static float TwistDegrees(Quaternion turned) => Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(turned.y, turned.w) * Mathf.Rad2Deg);

        /// <summary>Twist of the hand about the stick axis, as a yaw command (+1 = nose right).</summary>
        public static float MapTwist(Quaternion turned, float maxTwist, float deadZone) =>
            FlightInputShaping.Axis(TwistDegrees(turned) / maxTwist, deadZone, 0f);

        /// <summary>Sideways travel without the part a turning wrist explains (the palm swings round the wrist).</summary>
        public static float WithoutWristSwing(float sideways, float twistDegrees, float arm)
        {
            float swing = arm * Mathf.Sin(twistDegrees * Mathf.Deg2Rad);
            return sideways - Mathf.Clamp(sideways, Mathf.Min(0f, swing), Mathf.Max(0f, swing));
        }

        public override void HoldUpdate(CockpitHand hand, float dt)
        {
            var turned = Turned(q0, LocalRotation(hand));
            float tilt = MapRotation(turned, maxHandAngleDegrees, deadZone, expo).x;
            // Moving the hand (like holding a real stick top) and tilting the wrist both deflect the stick.
            var moved = LocalPosition(hand) - p0;
            moved.x = WithoutWristSwing(moved.x, TwistDegrees(turned), wristArm);
            var t = MapTravel(moved, fullDeflectionTravel);
            float pitch = Mathf.Clamp(tilt + FlightInputShaping.Axis(t.x, deadZone, expo), -1f, 1f), pull = Mathf.Abs(pitch) * pullDeadZone, side = rollDeadZone + pull;
            SetDeflection(Mathf.Clamp(MapRotation(turned, maxHandAngleDegrees, side, expo).y + FlightInputShaping.Axis(t.y, side, expo), -1f, 1f), pitch);
            Yaw = MapTwist(turned, maxTwistDegrees, twistDeadZone + pull);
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
