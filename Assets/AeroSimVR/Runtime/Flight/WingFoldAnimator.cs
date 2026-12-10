using System;
using UnityEngine;

namespace AeroSimVR.Flight
{
    /// <summary>
    /// Folds the outer wing panels up about their hinge lines, following the WING FOLD switch
    /// (<see cref="AircraftSystems.WingsFolded"/>; the switch only accepts FOLD on the ground below
    /// <see cref="AircraftSystems.wingFoldMaxGroundSpeed"/>). Each panel's origin is on its upper-surface hinge; the
    /// aileron, tip rail and outboard aero section are children of the panel, so they fold with it (lift on a folded
    /// panel points sideways, as it would). <see cref="Folded"/> is the eased 0..1 fold fraction.
    /// </summary>
    public sealed class WingFoldAnimator : MonoBehaviour
    {
        [Serializable]
        public struct Panel
        {
            public Transform panel;
            [Tooltip("Hinge axis in the panel's local space, signed so a positive angle lifts the tip.")] public Vector3 localAxis;
            public float foldDegrees;
        }

        public AircraftSystems systems;
        public Panel[] panels = Array.Empty<Panel>();
        [Min(0.5f)] public float foldSeconds = 6f;

        float fraction;
        Quaternion[] rest;

        public float Folded => fraction * fraction * (3f - 2f * fraction);

        void EnsureRest()
        {
            if (rest != null && rest.Length == panels.Length) return;
            rest = new Quaternion[panels.Length];
            for (int i = 0; i < panels.Length; i++)
                rest[i] = panels[i].panel != null ? panels[i].panel.localRotation : Quaternion.identity;
        }

        void LateUpdate() => Step(Time.deltaTime);

        /// <summary>Advances the fold toward the switch state; dt &lt;= 0 snaps.</summary>
        public void Step(float dt)
        {
            if (systems == null) return;
            EnsureRest();
            float target = systems.WingsFolded ? 1f : 0f;
            fraction = dt <= 0f ? target : Mathf.MoveTowards(fraction, target, dt / foldSeconds);
            float e = Folded;
            for (int i = 0; i < panels.Length; i++)
            {
                var p = panels[i];
                if (p.panel != null && p.panel.IsChildOf(transform))   // skip a panel torn off as debris (AircraftDamage)
                    p.panel.localRotation = rest[i] * Quaternion.AngleAxis(p.foldDegrees * e, p.localAxis);
            }
        }
    }
}
