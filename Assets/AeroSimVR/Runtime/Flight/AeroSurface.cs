using UnityEngine;

namespace AeroSimVR.Flight
{
    /// <summary>
    /// One lifting surface (wing panel, tail half, fin). The transform's forward is the chord direction (leading edge
    /// forward), up is the positive-lift normal, right is the span. The transform position is the aerodynamic centre.
    /// Forces come from local relative airflow, so roll/pitch/yaw damping and stall emerge from the geometry.
    /// </summary>
    public sealed class AeroSurface : MonoBehaviour
    {
        [Min(0.01f)] public float areaSquareMetres = 10f;
        [Tooltip("Lift-curve slope, per radian.")]
        public float liftSlope = 4.5f;
        [Tooltip("Stall angle of attack, degrees.")]
        public float stallAngleDegrees = 18f;
        [Tooltip("Zero-lift drag coefficient.")]
        public float zeroLiftDrag = 0.012f;
        [Tooltip("Induced drag factor k in CD = CD0 + k CL^2.")]
        public float inducedDragFactor = 0.09f;
        [Tooltip("Lift coefficient at zero angle (camber).")]
        public float zeroAngleLift = 0f;

        [Header("Control")]
        [Tooltip("ControlSurfaceRig label driving this section (empty = none).")]
        public string controlLabel;
        [Tooltip("Effective angle-of-attack change per radian of control deflection (1 = all-moving).")]
        [Range(0, 1)] public float controlEffectiveness = 0.45f;
        [Tooltip("Extra zero-lift drag per radian of control deflection.")]
        public float controlDrag = 0.08f;

        [Header("Damage")]
        [Tooltip("Structural health of this panel (set by its BreakablePart): scales lift, adds drag, lowers the stall angle and weakens the control surface on it.")]
        [Range(0, 1)] public float integrity = 1f;
        [Tooltip("Share of the control effect left (set by the BreakablePart of the aileron/flap/rudder on this panel): 0 = control surface gone.")]
        [Range(0, 1)] public float controlIntegrity = 1f;
        [Tooltip("Share of the panel area torn away (a lost control surface, or the body lift carried by a lost wing).")]
        [Range(0, 1)] public float missingArea = 0f;
        [Tooltip("Share of the stall angle lost with a slat or tip torn off this panel.")]
        [Range(0, 0.6f)] public float stallLoss = 0f;
        [Tooltip("Extra zero-lift drag of a fully damaged panel (holed, buckled skin).")]
        public float damageDrag = 0.05f;

        /// <summary>Stall angle after damage: a damaged panel stalls up to 30 % earlier.</summary>
        public float EffectiveStallDegrees => stallAngleDegrees * Mathf.Lerp(0.7f, 1f, integrity) * (1f - stallLoss);

        public float LastAlphaDegrees { get; private set; }
        public bool Stalled { get; private set; }

        /// <summary>Lift coefficient for an effective angle of attack (radians), with a stall break to flat-plate lift.</summary>
        public static float LiftCoefficient(float alpha, float slope, float stallRad, float cl0)
        {
            float linear = cl0 + slope * alpha;
            float a = Mathf.Abs(alpha);
            if (a <= stallRad) return linear;
            float flat = Mathf.Sin(2f * alpha);                    // flat-plate CL ≈ sin 2α
            float peak = cl0 + slope * stallRad * Mathf.Sign(alpha);
            float t = Mathf.Clamp01((a - stallRad) / Mathf.Deg2Rad * (1f / 8f)); // 8° transition
            return Mathf.Lerp(peak, flat, t);
        }

        public static float DragCoefficient(float alpha, float cl, float cd0, float k) =>
            cd0 + k * cl * cl + 1.3f * Mathf.Sin(alpha) * Mathf.Sin(alpha);

        /// <summary>Computes the aerodynamic force (world space) at this surface for the given rigidbody state.</summary>
        public Vector3 ComputeForce(Rigidbody body, float density, float controlRadians, out bool stalled)
        {
            stalled = false;
            Vector3 velocity = body.GetPointVelocity(transform.position);
            Vector3 local = transform.InverseTransformDirection(velocity);
            local.x = 0f;                                          // spanwise flow ignored
            float speedSq = local.sqrMagnitude;
            if (speedSq < 0.25f || integrity <= 0f) { LastAlphaDegrees = 0f; return Vector3.zero; }

            float alpha = Mathf.Atan2(-local.y, local.z);          // air from below = positive
            // Damage (2026-12-10b): a damaged panel's aileron/flap/rudder is weaker, a lost one gives nothing.
            controlRadians *= controlIntegrity * Mathf.Lerp(0.5f, 1f, integrity);
            float effective = alpha - controlEffectiveness * controlRadians;
            float stallRad = EffectiveStallDegrees * Mathf.Deg2Rad;
            float cl = LiftCoefficient(effective, liftSlope * integrity, stallRad, zeroAngleLift);
            float cd = DragCoefficient(effective, cl, zeroLiftDrag + damageDrag * (1f - integrity) + controlDrag * Mathf.Abs(controlRadians), inducedDragFactor);
            stalled = Mathf.Abs(effective) > stallRad;
            LastAlphaDegrees = alpha * Mathf.Rad2Deg;
            Stalled = stalled;

            Vector3 moveDir = transform.TransformDirection(local).normalized;   // surface motion through the air
            Vector3 liftDir = Vector3.Cross(moveDir, transform.right).normalized;
            float q = 0.5f * density * speedSq;
            return q * areaSquareMetres * (1f - missingArea) * (cl * liftDir - cd * moveDir);
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.4f);
            float span = Mathf.Sqrt(areaSquareMetres * 2f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawCube(Vector3.zero, new Vector3(span, 0.02f, areaSquareMetres / span));
        }
    }
}
