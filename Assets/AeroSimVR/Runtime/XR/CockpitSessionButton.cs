using UnityEngine;

namespace AeroSimVR.XR
{
    /// <summary>The two buttons behind the seat switches (2026-12-25): pause the simulation, and change to an outside camera.</summary>
    public sealed class CockpitSessionButton : CockpitPokeControl
    {
        public enum Action { Pause, View }
        public Action action;
        public Transform cap;
        [Min(0)] public float travel = 0.005f;
        public event System.Action<Action> Pressed;
        Vector3 rest; bool hasRest;

        protected override void OnPress(CockpitHand hand) { Move(true); Pressed?.Invoke(action); }
        protected override void OnRelease(CockpitHand hand) => Move(false);

        void Move(bool down)
        {
            if (cap == null) return;
            if (!hasRest) { rest = cap.localPosition; hasRest = true; }
            cap.localPosition = rest + (down ? cap.parent.InverseTransformDirection(-Frame.up).normalized * travel : Vector3.zero);
        }
    }
}
