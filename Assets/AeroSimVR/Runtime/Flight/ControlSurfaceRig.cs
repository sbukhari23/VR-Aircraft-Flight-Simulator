using System;
using UnityEngine;

namespace AeroSimVR.Flight
{
    /// <summary>
    /// Drives the visual control surfaces of an aircraft model from normalised pilot inputs.
    /// Each surface rotates about its own hinge axis (stored in the surface's local space) from its rest pose.
    /// Positive angle convention, set up by the import tool: horizontal surfaces trailing edge up,
    /// rudders trailing edge to the right, canopy open.
    /// </summary>
    public sealed class ControlSurfaceRig : MonoBehaviour
    {
        [Serializable]
        public sealed class Surface
        {
            public string label;
            public Transform target;
            [Tooltip("Hinge axis in the target's local space.")]
            public Vector3 localAxis = Vector3.right;
            [Tooltip("Degrees per unit of each input.")]
            public float pitchGain, rollGain, yawGain, flapGain, canopyGain;
            public float minDegrees = -30, maxDegrees = 30;
            [Tooltip("Deflection added to the picture when the aircraft uses its control surfaces as speed brakes (rudders out, " +
                     "ailerons up, flaps down). The drag itself is the config's speed-brake drag area.")]
            public float speedBrakeDegrees;
            [NonSerialized] public Quaternion rest;
            [NonSerialized] public bool hasRest;
        }

        [Tooltip("+1 = stick back (nose up).")] [Range(-1, 1)] public float pitch;
        [Tooltip("+1 = stick right (roll right).")] [Range(-1, 1)] public float roll;
        [Tooltip("+1 = right pedal (nose right).")] [Range(-1, 1)] public float yaw;
        [Tooltip("0 = up, 1 = full down.")] [Range(0, 1)] public float flaps;
        [Tooltip("0 = closed, 1 = fully open.")] [Range(0, 1)] public float canopyOpen;
        [Tooltip("0 = in, 1 = full speed-brake deflection.")] [Range(0, 1)] public float speedBrake;
        /// <summary>Hydraulic pressure 0..1 (battle damage): actuators slow down with it and stop at zero.</summary>
        public float Hydraulics { get; set; } = 1f;
        [Tooltip("Degrees per second each surface may move; 0 = instant.")]
        [Min(0)] public float surfaceRateDegreesPerSecond = 120;
        public Transform pilotEye;
        public Surface[] surfaces = Array.Empty<Surface>();

        float[] current = Array.Empty<float>();

        void Awake() => CaptureRestPose();

        public void CaptureRestPose()
        {
            current = new float[surfaces.Length];
            foreach (var s in surfaces)
            {
                if (s?.target == null) continue;
                s.rest = s.target.localRotation;
                s.hasRest = true;
            }
        }

        public float TargetAngle(Surface s) => Mathf.Clamp(
            pitch * s.pitchGain + roll * s.rollGain + yaw * s.yawGain + flaps * s.flapGain + canopyOpen * s.canopyGain,
            s.minDegrees, s.maxDegrees);

        [Tooltip("When a FlightModel drives the rig it steps it in FixedUpdate; the rig then skips its own LateUpdate.")]
        public bool externallyDriven;

        void LateUpdate() { if (!externallyDriven) Apply(Time.deltaTime); }

        public int IndexOf(string label)
        {
            for (int i = 0; i < surfaces.Length; i++)
                if (surfaces[i] != null && surfaces[i].label == label) return i;
            return -1;
        }

        /// <summary>Actual (rate-limited) deflection of surface i in degrees, using the rig's sign convention.</summary>
        public float CurrentAngleDegrees(int i) => i >= 0 && i < current.Length ? current[i] : 0f;

        /// <summary>Moves every surface toward its target angle. Pass dt &lt;= 0 to snap.</summary>
        public void Apply(float dt)
        {
            if (current.Length != surfaces.Length) CaptureRestPose();
            for (int i = 0; i < surfaces.Length; i++)
            {
                var s = surfaces[i];
                if (s?.target == null) continue;
                if (!s.target.IsChildOf(transform)) continue;   // torn off with a broken wing/fin (AircraftDamage)
                if (!s.hasRest) { s.rest = s.target.localRotation; s.hasRest = true; }
                float goal = TargetAngle(s);
                current[i] = dt <= 0 || surfaceRateDegreesPerSecond <= 0
                    ? goal
                    : Mathf.MoveTowards(current[i], goal, surfaceRateDegreesPerSecond * Hydraulics * dt);
                s.target.localRotation = s.rest * Quaternion.AngleAxis(current[i] + speedBrake * s.speedBrakeDegrees, s.localAxis);
            }
        }
    }
}
