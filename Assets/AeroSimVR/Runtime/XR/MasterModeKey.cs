using AeroSimVR.Combat;
using TMPro;
using UnityEngine;

namespace AeroSimVR.XR
{
    /// <summary>The A/A and A/G keys beside the master arm switch: each lights up in its own mode.</summary>
    public sealed class MasterModeKey : CockpitPokeControl
    {
        public MasterMode mode;
        public WeaponSystem weapons;
        public Transform cap;
        public TMP_Text label;
        [Min(0)] public float travel = 0.004f;
        static readonly Color Lit = new(0.35f, 1f, 0.5f), Dim = new(0.42f, 0.45f, 0.42f);
        Vector3 rest; bool hasRest, shown, first = true;

        protected override void OnPress(CockpitHand hand) { if (weapons != null) weapons.SetMode(mode); Move(true); }
        protected override void OnRelease(CockpitHand hand) => Move(false);

        void Move(bool down)
        {
            if (cap == null) return;
            if (!hasRest) { rest = cap.localPosition; hasRest = true; }
            cap.localPosition = rest + (down ? cap.localRotation * Vector3.down * travel : Vector3.zero);
        }

        void LateUpdate() => Refresh();

        public void Refresh()
        {
            bool on = weapons != null && weapons.Mode == mode && (systems == null || systems.BatteryOn);
            if (label == null || (!first && on == shown)) return;
            first = false; shown = on; label.color = on ? Lit : Dim;
        }
    }
}
