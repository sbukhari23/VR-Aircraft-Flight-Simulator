using AeroSimVR.Flight;
using UnityEngine;

namespace AeroSimVR.XR
{
    /// <summary>
    /// Grab-operated throttle on a straight rail. u = clamp(u0 + dot(h - h0, a) / L, 0, 1) in aircraft-local space,
    /// so the value only changes when the hand moves along the rail. The lever keeps its position on release.
    /// One haptic pulse when crossing the afterburner detent (with hysteresis).
    /// </summary>
    public sealed class VirtualThrottle : CockpitGrabControl
    {
        public AircraftCommandBuffer commands;
        [Tooltip("Moving lever visual; it slides along its parent's local +Z.")]
        public Transform leverVisual;
        [Tooltip("Rail travel in metres from idle (0) to full (1).")]
        [Min(0.02f)] public float travelMetres = 0.14f;
        [Range(0.5f, 1f)] public float detent = 0.92f;
        [Range(0f, 0.1f)] public float detentHysteresis = 0.02f;

        public float Value { get; private set; }

        Vector3 h0;
        float u0;
        Vector3 leverRest;
        bool hasRest, aboveDetent;

        protected override void OnEnable()
        {
            base.OnEnable();
            if (leverVisual != null && !hasRest) { leverRest = leverVisual.localPosition; hasRest = true; }
            if (commands != null) Value = commands.Throttle;
            ApplyVisual();
        }

        protected override bool OnAcquire(CockpitHand hand)
        {
            if (commands != null && !commands.TryAcquireThrottle(CommandSource.VirtualThrottle)) return false;
            Rebase(hand);
            return true;
        }

        public override void Rebase(CockpitHand hand)
        {
            h0 = LocalPosition(hand);
            u0 = commands != null ? commands.Throttle : Value;
        }

        /// <summary>Pure rail mapping (aircraft-local positions; rail along local +Z).</summary>
        public static float MapRail(float u0, Vector3 h0, Vector3 h, float travel) =>
            Mathf.Clamp01(u0 + Vector3.Dot(h - h0, Vector3.forward) / travel);

        public override void HoldUpdate(CockpitHand hand, float dt)
        {
            SetValue(MapRail(u0, h0, LocalPosition(hand), travelMetres));
            bool above = aboveDetent ? Value > detent - detentHysteresis : Value > detent + detentHysteresis;
            if (above != aboveDetent) { aboveDetent = above; hand.Pulse(0.5f, 0.04f); }
        }

        protected override void OnRelease(CockpitHand hand)
        {
            if (commands != null) commands.ReleaseThrottle(CommandSource.VirtualThrottle);
        }

        void LateUpdate()
        {
            if (!IsHeld && commands != null && !Mathf.Approximately(commands.Throttle, Value)) { Value = commands.Throttle; ApplyVisual(); }
        }

        public void SetValue(float u)
        {
            Value = Mathf.Clamp01(u);
            if (commands != null) commands.Throttle = Value;
            ApplyVisual();
        }

        void ApplyVisual()
        {
            if (leverVisual != null && !hasRest) { leverRest = leverVisual.localPosition; hasRest = true; }
            if (leverVisual == null) return;
            // Rail runs along the aircraft's forward axis, expressed in the lever's parent space.
            Vector3 dir = leverVisual.parent != null ? leverVisual.parent.InverseTransformDirection(Frame.forward) : Vector3.forward;
            leverVisual.localPosition = leverRest + dir.normalized * (Value * travelMetres);
        }
    }
}
