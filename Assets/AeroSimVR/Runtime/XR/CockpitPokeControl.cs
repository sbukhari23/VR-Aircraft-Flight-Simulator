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

        /// <summary>How far beyond its own radius a control still catches the fingertip (m). The nearest one wins, so
        /// neighbours stay apart; before 2026-12-25d the finger had to be within 2-3 cm of a point nobody could see.</summary>
        public const float ExtraReach = 0.03f;
        /// <summary>A new switch must be this much nearer (m) to take the finger from the one it rests on.</summary>
        const float Keep = 0.008f;

        /// <summary>The spot a fingertip near this control lands on.</summary>
        public virtual Vector3 ContactPoint(Vector3 from) => PressCentre;
        protected virtual float Reach => pressRadius + ExtraReach;

        public static CockpitPokeControl FindNearest(Vector3 p, CockpitPokeControl current = null)
        {
            CockpitPokeControl best = null; float bestD = float.MaxValue;
            foreach (var c in controls)
            {
                if (c == null || !c.isActiveAndEnabled || c.PressedBy != null || !c.CanPress) continue;
                if (OutsideView.Active && c is not CockpitSessionButton) continue;      // nobody presses switches they cannot see
                float d = Vector3.Distance(p, c.ContactPoint(p));
                if (d > c.Reach) continue;
                if (c == current) d -= Keep;
                if (d < bestD) { best = c; bestD = d; }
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
