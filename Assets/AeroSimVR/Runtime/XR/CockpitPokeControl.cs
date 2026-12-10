using System.Collections.Generic;
using AeroSimVR.Flight;
using UnityEngine;

namespace AeroSimVR.XR
{
    /// <summary>
    /// Base for trigger-operated cockpit controls (toggles, buttons, rockers). The hand that is closest and within
    /// reach when the trigger rises owns the press until the trigger falls (one press edge per actuation).
    /// </summary>
    public abstract class CockpitPokeControl : MonoBehaviour
    {
        [Tooltip("Press centre; defaults to this transform.")]
        public Transform pressPoint;
        [Min(0.01f)] public float pressRadius = 0.045f;
        public Transform aircraftFrame;
        public AircraftSystems systems;

        public CockpitHand PressedBy { get; private set; }
        static readonly List<CockpitPokeControl> controls = new();

        protected virtual void OnEnable() => controls.Add(this);
        protected virtual void OnDisable() { controls.Remove(this); if (PressedBy != null) Release(PressedBy); }

        /// <summary>False while the control is blocked (e.g. under a closed guard); FindNearest skips it.</summary>
        public virtual bool CanPress => true;

        public Vector3 PressCentre => (pressPoint != null ? pressPoint : transform).position;
        protected Transform Frame => aircraftFrame != null ? aircraftFrame : transform.root;

        public static CockpitPokeControl FindNearest(Vector3 p)
        {
            CockpitPokeControl best = null; float bestD = float.MaxValue;
            foreach (var c in controls)
            {
                if (c == null || !c.isActiveAndEnabled || c.PressedBy != null || !c.CanPress) continue;
                float d = Vector3.Distance(p, c.PressCentre);
                if (d <= c.pressRadius && d < bestD) { best = c; bestD = d; }
            }
            return best;
        }

        public void Press(CockpitHand hand) { PressedBy = hand; OnPress(hand); hand?.Pulse(0.3f, 0.03f); }
        public void Release(CockpitHand hand) { if (PressedBy != hand) return; PressedBy = null; OnRelease(hand); }
        public virtual void HoldUpdate(CockpitHand hand, float dt) { }

        protected abstract void OnPress(CockpitHand hand);
        protected virtual void OnRelease(CockpitHand hand) { }

        void OnDrawGizmosSelected() { Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.5f); Gizmos.DrawWireSphere(PressCentre, pressRadius); }
    }
}
