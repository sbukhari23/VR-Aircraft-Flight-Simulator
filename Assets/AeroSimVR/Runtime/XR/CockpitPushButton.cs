using AeroSimVR.Flight;
using UnityEngine;

namespace AeroSimVR.XR
{
    /// <summary>Push button: each press toggles a system function (used for NWS).</summary>
    public sealed class CockpitPushButton : CockpitPokeControl
    {
        public SwitchFunction function = SwitchFunction.NoseWheelSteering;
        public Transform cap;
        [Min(0)] public float travel = 0.005f;
        Vector3 rest; bool hasRest;

        protected override void OnPress(CockpitHand hand)
        {
            if (systems != null) systems.Cycle(function);
            Move(true);
        }
        protected override void OnRelease(CockpitHand hand) => Move(false);

        void Move(bool down)
        {
            if (cap == null) return;
            if (!hasRest) { rest = cap.localPosition; hasRest = true; }
            Vector3 dir = cap.parent != null ? cap.parent.InverseTransformDirection(-Frame.up).normalized : Vector3.down;
            cap.localPosition = rest + (down ? dir * travel : Vector3.zero);
        }
    }
}
