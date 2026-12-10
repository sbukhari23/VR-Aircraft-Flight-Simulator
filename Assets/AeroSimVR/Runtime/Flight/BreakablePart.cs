using UnityEngine;

namespace AeroSimVR.Flight
{
    /// <summary>
    /// A structural panel that can be damaged and torn off (inner wing, outer wing, stabilator, fin). Original AeroSim
    /// design (2026-12-10): health 1 → 0 scales the lift of its aerodynamic sections (damage changes the
    /// aerodynamics); at 0 the part separates. Only then does it become a debris rigidbody, carrying its child parts,
    /// meshes, colliders and aero sections with it (which stop acting on the aircraft). <see cref="AircraftDamage"/>
    /// decides when parts take damage and removes their mass from the aircraft.
    /// </summary>
    public sealed class BreakablePart : MonoBehaviour
    {
        [Tooltip("Mass carried away when this part separates (kg), not counting child parts.")]
        [Min(0)] public float massKg = 500f;
        [Tooltip("Aerodynamic sections whose lift scales with this part's health and that stop acting when it separates.")]
        public AeroSurface[] surfaces = System.Array.Empty<AeroSurface>();
        [Tooltip("Parts mounted on this one (an outer wing on the inner wing). They leave with it.")]
        public BreakablePart[] children = System.Array.Empty<BreakablePart>();
        [Tooltip("Load factor (g) beyond which the part is torn off at once (ultimate load). 0 = not load-limited.")]
        [Min(0)] public float ultimateLoadFactor = 13.5f;
        [Tooltip("Dynamic pressure (Pa) beyond which the part takes overspeed (flutter) damage. 0 = none.")]
        [Min(0)] public float maxDynamicPressure = 120000f;
        [Tooltip("Impact speed along the contact normal (m/s) that tears the part off; slower hits damage it.")]
        [Min(0.1f)] public float impactBreakSpeed = 9f;
        [Tooltip("Lift left on its sections just before it separates (health → 0). Lift = lerp(this, 1, health).")]
        [Range(0, 1)] public float minimumLiftFraction = 0.35f;

        public float Health { get; private set; } = 1f;
        public bool Separated { get; private set; }
        public BreakablePart ParentPart { get; set; }
        public Rigidbody Debris { get; private set; }

        /// <summary>Total mass that leaves with this part (itself and attached children), kg.</summary>
        public float TotalMass()
        {
            float m = massKg;
            foreach (var c in children) if (c != null && !c.Separated) m += c.TotalMass();
            return m;
        }

        /// <summary>Removes health; scales the lift of the part's sections. Returns true when health reached 0.</summary>
        public bool Damage(float amount)
        {
            if (Separated || amount <= 0f) return false;
            Health = Mathf.Clamp01(Health - amount);
            ApplyIntegrity();
            return Health <= 0f;
        }

        void ApplyIntegrity()
        {
            float k = Mathf.Lerp(minimumLiftFraction, 1f, Health);
            foreach (var s in surfaces) if (s != null) s.integrity = k;
        }

        /// <summary>Tears the part off: detaches it as a debris rigidbody moving with the aircraft at that point.</summary>
        public void Separate(Rigidbody aircraft, float debrisLifetime)
        {
            if (Separated) return;
            MarkSeparated(this);
            Vector3 centre = WorldCentre();
            transform.SetParent(null, true);
            Debris = gameObject.AddComponent<Rigidbody>();
            Debris.mass = Mathf.Max(1f, TotalMassIncludingSeparatedChildren());
            Debris.linearDamping = 0.15f; Debris.angularDamping = 0.3f;
            Debris.interpolation = RigidbodyInterpolation.Interpolate;
            Debris.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            if (aircraft != null)
            {
                Debris.linearVelocity = aircraft.GetPointVelocity(centre);
                // a little tumble away from the fuselage, so the panel visibly peels off
                Vector3 away = centre - aircraft.worldCenterOfMass;
                Debris.angularVelocity = aircraft.angularVelocity + Vector3.Cross(aircraft.transform.forward, away).normalized * 1.5f;
            }
            if (debrisLifetime > 0f && Application.isPlaying) Destroy(gameObject, debrisLifetime);
        }

        float TotalMassIncludingSeparatedChildren()
        {
            float m = massKg;
            foreach (var c in children) if (c != null && c.transform.IsChildOf(transform)) m += c.TotalMassIncludingSeparatedChildren();
            return m;
        }

        static void MarkSeparated(BreakablePart p)
        {
            p.Separated = true; p.Health = 0f;
            foreach (var s in p.surfaces) if (s != null) { s.integrity = 0f; s.enabled = false; }
            foreach (var s in p.GetComponentsInChildren<AeroSurface>(true)) s.enabled = false;   // sections parented under it
            foreach (var c in p.children) if (c != null && !c.Separated && c.transform.IsChildOf(p.transform)) MarkSeparated(c);
        }

        /// <summary>World-space centre of the part's meshes (its own transform origin may sit at the aircraft origin).</summary>
        public Vector3 WorldCentre()
        {
            var rs = GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return transform.position;
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b.center;
        }
    }
}
