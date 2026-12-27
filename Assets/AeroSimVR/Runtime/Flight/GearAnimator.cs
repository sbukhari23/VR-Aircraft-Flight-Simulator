using System;
using UnityEngine;

namespace AeroSimVR.Flight
{
    /// <summary>
    /// Swings the landing-gear legs between down (rest pose) and up, following
    /// <see cref="AircraftSystems.GearPosition"/>. Each leg's origin is its trunnion; it rotates about a local axis
    /// by <c>retractDegrees</c> when fully up, with ease-in/out. Legs are hidden once stowed, as if behind bay doors.
    /// </summary>
    public sealed class GearAnimator : MonoBehaviour
    {
        [Serializable]
        public struct Leg
        {
            public Transform leg;
            [Tooltip("Rotation axis in the leg's local space.")] public Vector3 localAxis;
            public float retractDegrees;
        }

        public AircraftSystems systems;
        public Leg[] legs = Array.Empty<Leg>();
        [Tooltip("Legs that start their swing later (0..1 of the transit), e.g. after the doors open.")]
        [Range(0f, 0.5f)] public float doorDelay = 0.1f;

        Quaternion[] rest;
        Renderer[][] renderers;

        void EnsureRest()
        {
            if (rest != null && rest.Length == legs.Length) return;
            rest = new Quaternion[legs.Length];
            renderers = new Renderer[legs.Length][];
            for (int i = 0; i < legs.Length; i++)
            {
                rest[i] = legs[i].leg != null ? legs[i].leg.localRotation : Quaternion.identity;
                renderers[i] = legs[i].leg != null ? Array.FindAll(legs[i].leg.GetComponentsInChildren<Renderer>(true), r => !AircraftLights.IsLamp(r)) : Array.Empty<Renderer>();
            }
        }

        /// <summary>0 = down, 1 = up, after the door delay and easing.</summary>
        public float Retraction => systems == null ? 0f : Ease(Mathf.InverseLerp(doorDelay, 1f, 1f - systems.GearPosition));

        static float Ease(float t) => t * t * (3f - 2f * t);

        void LateUpdate() => Apply();

        public void Apply()
        {
            if (systems == null) return;
            EnsureRest();
            float r = Retraction;
            bool visible = systems.GearPosition > 0f;
            for (int i = 0; i < legs.Length; i++)
            {
                var l = legs[i];
                if (l.leg == null || systems.LegFailed(i)) continue;   // a collapsed leg is debris
                l.leg.localRotation = rest[i] * Quaternion.AngleAxis(l.retractDegrees * r, l.localAxis);
                foreach (var rd in renderers[i]) if (rd != null) rd.enabled = visible;
            }
        }
    }
}
