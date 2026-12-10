using UnityEngine;

namespace AeroSimVR.Flight
{
    /// <summary>
    /// Structural damage and break-up for the aircraft (original AeroSim design, 2026-12-10). Decides when the
    /// <see cref="BreakablePart"/>s take damage and separate:
    /// <list type="bullet">
    /// <item>Overstress: above the structural load limit parts lose health with the excess g; above a part's ultimate
    /// load it is torn off at once. Left and right have slightly different strength, so one wing goes first and the
    /// jet rolls, as a real asymmetric failure would.</item>
    /// <item>Overspeed: dynamic pressure above a part's limit (flutter) damages it.</item>
    /// <item>Impacts: a collision on a part's collider damages it, or tears it off above its impact speed. A hard
    /// fuselage impact is a crash: every part separates and the engines fail.</item>
    /// </list>
    /// A separated part takes its mass with it (the centre of mass shifts) and its aerodynamic sections stop acting,
    /// so the flight model feels the missing wing or tail. After a crash the scene reloads (<see cref="reloadAfterCrashSeconds"/>).
    /// </summary>
    [RequireComponent(typeof(FlightModel))]
    public sealed class AircraftDamage : MonoBehaviour
    {
        public BreakablePart[] parts = System.Array.Empty<BreakablePart>();
        [Tooltip("Colliders of the fuselage itself: a hard hit on one of these is a crash.")]
        public Collider[] fuselageColliders = System.Array.Empty<Collider>();
        [Tooltip("Fuselage impact speed along the contact normal (m/s) that counts as a crash.")]
        [Min(1)] public float crashImpactSpeed = 14f;
        [Tooltip("Health lost per second per g above the structural limit (FlightModel config positiveGLimit / negativeGLimit).")]
        [Min(0)] public float overstressDamagePerG = 0.12f;
        [Tooltip("Health lost per second per 10 % of dynamic pressure above a part's limit.")]
        [Min(0)] public float overspeedDamageRate = 0.25f;
        [Tooltip("Separated debris is removed after this many seconds (0 = keep).")]
        [Min(0)] public float debrisLifetimeSeconds = 45f;
        [Tooltip("After a crash the active scene reloads after this many seconds (0 = never).")]
        [Min(0)] public float reloadAfterCrashSeconds = 8f;

        public bool Crashed { get; private set; }
        public int SeparatedCount { get; private set; }
        public string LastEvent { get; private set; } = "";

        FlightModel flight;
        float crashTimer;

        FlightModel Flight => flight != null ? flight : flight = GetComponent<FlightModel>();

        void Awake()
        {
            foreach (var p in parts)
                if (p != null) foreach (var c in p.children) if (c != null) c.ParentPart = p;
        }

        void FixedUpdate()
        {
            var f = Flight;
            if (f == null || f.config == null) return;
            var s = f.State;
            float q = 0.5f * Atmosphere.Density(s.altitude) * s.airspeed * s.airspeed;
            Evaluate(s.loadFactor, q, Time.fixedDeltaTime);
            if (Crashed && reloadAfterCrashSeconds > 0f && Application.isPlaying)
            {
                crashTimer += Time.fixedDeltaTime;
                if (crashTimer >= reloadAfterCrashSeconds)
                    UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
            }
        }

        /// <summary>One damage step from the current load factor and dynamic pressure (public for tests).</summary>
        public void Evaluate(float loadFactor, float dynamicPressure, float dt)
        {
            var f = Flight;
            float posLimit = f != null && f.config != null ? f.config.positiveGLimit : 9f;
            float negLimit = f != null && f.config != null ? f.config.negativeGLimit : 4.5f;
            bool airborne = f == null || !f.State.onGround;
            for (int i = 0; i < parts.Length; i++)
            {
                var p = parts[i];
                if (p == null || p.Separated) continue;
                // Left/right asymmetry so a symmetric overload tears off one side first.
                float strength = p.name.EndsWith("_R") ? 0.97f : 1f;
                if (airborne && p.ultimateLoadFactor > 0f)
                {
                    float ult = p.ultimateLoadFactor * strength;
                    if (loadFactor > ult || loadFactor < -ult * (negLimit / posLimit)) { Break(p, $"overstress {loadFactor:0.0} g"); continue; }
                    float excess = loadFactor > posLimit ? loadFactor - posLimit : loadFactor < -negLimit ? -negLimit - loadFactor : 0f;
                    if (excess > 0f && p.Damage(excess * overstressDamagePerG / strength * dt)) { Break(p, $"overstress fatigue {loadFactor:0.0} g"); continue; }
                }
                if (p.maxDynamicPressure > 0f && dynamicPressure > p.maxDynamicPressure * strength)
                {
                    float over = (dynamicPressure / (p.maxDynamicPressure * strength) - 1f) * 10f;
                    if (p.Damage(over * overspeedDamageRate * dt)) Break(p, $"overspeed q={dynamicPressure / 1000f:0} kPa");
                }
            }
        }

        /// <summary>Tears a part off now: removes its mass from the aircraft and spawns it as debris.</summary>
        public void Break(BreakablePart p, string reason)
        {
            if (p == null || p.Separated) return;
            var f = Flight;
            var body = f != null ? f.Body : GetComponent<Rigidbody>();
            if (body != null)
            {
                float m = p.TotalMass();
                float total = body.mass;
                if (m > 0f && total - m > 100f)
                {
                    Vector3 partLocal = body.transform.InverseTransformPoint(p.WorldCentre());
                    body.centerOfMass = (body.centerOfMass * total - partLocal * m) / (total - m);
                    body.mass = total - m;
                }
            }
            p.Separate(body, debrisLifetimeSeconds);
            SeparatedCount++;
            foreach (var c in p.children) if (c != null && c.Separated) SeparatedCount++;
            LastEvent = $"BREAK {p.name} ({reason})";
            if (Application.isPlaying) Debug.Log($"[AeroSim] Damage {LastEvent} V={(f != null ? f.State.airspeed : 0f):0} alt={(f != null ? f.State.altitude : 0f):0}");
        }

        /// <summary>Hard fuselage impact: every part separates and the engines fail.</summary>
        public void Crash(string reason)
        {
            if (Crashed) return;
            Crashed = true;
            foreach (var p in parts) if (p != null && !p.Separated && p.ParentPart == null) Break(p, "crash");
            var f = Flight;
            if (f != null) foreach (var e in f.engines) e?.Fail();
            LastEvent = "CRASH " + reason;
            if (Application.isPlaying) Debug.Log($"[AeroSim] Damage {LastEvent}");
        }

        void OnCollisionEnter(Collision c) => OnImpact(c);

        void OnImpact(Collision c)
        {
            for (int i = 0; i < c.contactCount; i++)
            {
                var contact = c.GetContact(i);
                float normalSpeed = Mathf.Abs(Vector3.Dot(c.relativeVelocity, contact.normal));
                var col = contact.thisCollider;
                if (col == null) continue;
                if (System.Array.IndexOf(fuselageColliders, col) >= 0)
                {
                    if (normalSpeed >= crashImpactSpeed) { Crash($"fuselage impact {normalSpeed:0} m/s"); return; }
                    continue;
                }
                var part = col.GetComponentInParent<BreakablePart>();
                if (part == null || part.Separated || !part.transform.IsChildOf(transform)) continue;
                if (normalSpeed >= part.impactBreakSpeed) Break(part, $"impact {normalSpeed:0} m/s");
                else part.Damage(normalSpeed / part.impactBreakSpeed * 0.5f);
            }
        }
    }
}
