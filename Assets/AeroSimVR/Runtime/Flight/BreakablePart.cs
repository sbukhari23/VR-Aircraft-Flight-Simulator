using UnityEngine;

namespace AeroSimVR.Flight
{
    /// <summary>
    /// A structural panel that can be damaged and torn off (inner wing, outer wing, stabilator, fin) or a control
    /// surface (aileron, flap, rudder). Original AeroSim design (2026-12-10). Health 1 → 0:
    /// <list type="bullet">
    /// <item>on a panel it lowers the lift of its aerodynamic sections, adds drag, lowers their stall angle and weakens
    /// the control surface mounted on them (<see cref="AeroSurface.integrity"/>);</item>
    /// <item>on a control surface it weakens its control effect on the host panel, and below
    /// <see cref="jamBelowHealth"/> the surface jams where it is (<see cref="AircraftDamage"/> freezes it).</item>
    /// </list>
    /// At 0 the part separates: only then does it become a debris rigidbody, carrying its child parts, meshes,
    /// colliders and aero sections with it (which stop acting on the aircraft). The panels it was attached to lose
    /// the area it covered (<see cref="linkedSurfaces"/>), and the torn root left behind adds drag (<see cref="stubDragArea"/>).
    /// <see cref="AircraftDamage"/> decides when parts take damage and removes their mass from the aircraft.
    /// </summary>
    public sealed class BreakablePart : MonoBehaviour
    {
        [Tooltip("Name shown on the systems MFD (e.g. \"L WING\").")]
        public string displayName = "";
        [Tooltip("Mass carried away when this part separates (kg), not counting child parts.")]
        [Min(0)] public float massKg = 500f;
        [Tooltip("Aerodynamic sections whose lift scales with this part's health and that stop acting when it separates.")]
        public AeroSurface[] surfaces = System.Array.Empty<AeroSurface>();
        [Tooltip("Sections this part is attached to that keep flying without it: they lose linkedAreaShare of their area " +
                 "and their control effect (the host panel of an aileron, flap or rudder; the body lift a wing carries over).")]
        public AeroSurface[] linkedSurfaces = System.Array.Empty<AeroSurface>();
        [Range(0, 1)] public float linkedAreaShare = 0.15f;
        [Tooltip("ControlSurfaceRig label if this part is a control surface (aileron, flap, rudder); empty otherwise.")]
        public string controlLabel = "";
        [Tooltip("A control surface damaged below this health jams at its current deflection.")]
        [Range(0, 1)] public float jamBelowHealth = 0.3f;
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
        [Tooltip("Drag area (m², Cd × A) of the torn root left on the aircraft after separation.")]
        [Min(0)] public float stubDragArea = 0f;

        public float Health { get; private set; } = 1f;
        public bool Separated { get; private set; }
        public bool IsControlSurface => !string.IsNullOrEmpty(controlLabel);
        /// <summary>True once a damaged control surface has jammed (it stays jammed).</summary>
        public bool Jammed { get; set; }
        public BreakablePart ParentPart { get; set; }
        public Rigidbody Debris { get; private set; }
        /// <summary>Aircraft-local point of the torn root (set when the part separates).</summary>
        public Vector3 StubLocal { get; set; }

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
            if (IsControlSurface)
                foreach (var s in linkedSurfaces) if (s != null) s.controlIntegrity = Mathf.Lerp(0.3f, 1f, Health);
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
            if (debrisLifetime > 0f && Application.isPlaying) StartCoroutine(Despawn(debrisLifetime));
        }

        // Debris is hidden, not destroyed: the aircraft keeps its record of the missing part (root drag, MFD list,
        // DAMAGE warning). Destroying it made a lost wing "come back" on the displays after the debris lifetime.
        System.Collections.IEnumerator Despawn(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            if (Debris != null) Destroy(Debris);
            gameObject.SetActive(false);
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
            foreach (var s in p.linkedSurfaces)
                if (s != null)
                {
                    s.missingArea = Mathf.Clamp01(s.missingArea + p.linkedAreaShare);
                    if (p.IsControlSurface) s.controlIntegrity = 0f;
                }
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

        /// <summary>Aircraft-local point where the part meets the airframe: the inboard edge of its own mesh.</summary>
        public Vector3 RootPointLocal(Transform aircraft)
        {
            var mf = GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return aircraft.InverseTransformPoint(WorldCentre());
            Bounds b = mf.sharedMesh.bounds;
            Vector3 c = aircraft.InverseTransformPoint(transform.TransformPoint(b.center));
            float inner = float.MaxValue;   // smallest |x| of the mesh box corners in the aircraft frame
            for (int k = 0; k < 8; k++)
            {
                Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
                inner = Mathf.Min(inner, Mathf.Abs(aircraft.InverseTransformPoint(transform.TransformPoint(corner)).x));
            }
            c.x = Mathf.Sign(c.x) * inner;
            return c;
        }
    }
}
