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
    /// A separated part takes its mass with it (the centre of mass shifts), its aerodynamic sections stop acting, the
    /// panels it was attached to lose its area, its torn root adds drag and the jet gets a jolt as it tears away, so the
    /// flight model feels the missing wing, tail or control surface. Control surfaces (ailerons, flaps, rudders) are
    /// parts of their own since 2026-12-10b: damage weakens them, heavy damage jams them, losing one removes its control. After a crash the scene reloads, or <see cref="CrashReset"/> is raised (<see cref="reloadAfterCrashSeconds"/>).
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
        [Tooltip("Speed (m/s) of the jolt a part gives the aircraft as it tears away (varies 0.6-1.4x per part).")]
        [Min(0)] public float separationKick = 3f;
        [Tooltip("Sink rate at touchdown (m/s) that collapses the gear: a crash. Wheels are raycasts and never collide, " +
                 "so landings are judged here. ≈7.5 m/s is a carrier-capable gear's design limit.")]
        [Min(0)] public float maxTouchdownSinkSpeed = 7.5f;
        [Tooltip("Ground speed (m/s) on the wheels above which the tyres fail: a crash.")]
        [Min(0)] public float maxWheelSpeed = 120f;
        [Tooltip("After a crash the active scene reloads after this many seconds (0 = never).")]
        [Min(0)] public float reloadAfterCrashSeconds = 8f;

        public bool Crashed { get; private set; }
        /// <summary>Raised when the crash reset is due. With no listener the active scene reloads instead.</summary>
        public event System.Action CrashReset;
        /// <summary>Parts no longer on the aircraft (children that left with their parent included).</summary>
        public int SeparatedCount { get { int n = 0; foreach (var p in parts) if (p != null && p.Separated) n++; return n; } }
        public string LastEvent { get; private set; } = "";

        FlightModel flight;
        float crashTimer;
        bool reloadRequested;
        float[] strength = System.Array.Empty<float>();   // left/right asymmetry, cached (Object.name allocates)
        readonly System.Collections.Generic.Dictionary<BreakablePart, float> impactSpeeds = new();

        FlightModel Flight => flight != null ? flight : flight = GetComponent<FlightModel>();

        bool linked;

        void Awake() => LinkParts();

        /// <summary>Tells every child part which part it is mounted on (done on first use too, e.g. in edit-mode tests).</summary>
        void LinkParts()
        {
            if (linked && strength.Length == parts.Length) return;
            linked = true;
            strength = new float[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                strength[i] = parts[i] != null && parts[i].name.EndsWith("_R", System.StringComparison.Ordinal) ? 0.97f : 1f;
            foreach (var p in parts)
                if (p != null) foreach (var c in p.children) if (c != null) c.ParentPart = p;
        }

        void FixedUpdate() => Step(Time.fixedDeltaTime);

        bool wasOnGround = true;
        float lastVerticalSpeed;

        /// <summary>One damage step: overstress/overspeed, landing loads, jammed controls, root drag, crash reload.
        /// Runs from FixedUpdate; public so edit-mode simulations can step it with the flight model.</summary>
        public void Step(float dt)
        {
            var f = Flight;
            if (f == null || f.config == null) return;
            var s = f.State;
            float q = 0.5f * Atmosphere.Density(s.altitude) * s.airspeed * s.airspeed;
            Evaluate(s.loadFactor, q, dt);
            CheckLanding(s.onGround, lastVerticalSpeed, f.Body != null ? f.Body.linearVelocity : Vector3.zero);
            lastVerticalSpeed = s.verticalSpeed;
            ApplyControlDamage();
            ApplyStubDrag(Atmosphere.Density(s.altitude));
            if (Crashed && reloadAfterCrashSeconds > 0f && Application.isPlaying)
            {
                crashTimer += dt;
                if (crashTimer >= reloadAfterCrashSeconds && !reloadRequested)
                {
                    reloadRequested = true;
                    if (CrashReset != null) CrashReset();
                    else UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
                }
            }
        }

        /// <summary>Judges a touchdown: too high a sink rate collapses the gear, too fast on the wheels bursts the tyres
        /// (public for tests). sinkBefore is the vertical speed in the step before the wheels touched.</summary>
        public void CheckLanding(bool onGround, float sinkBefore, Vector3 velocity)
        {
            if (Crashed) { wasOnGround = onGround; return; }
            if (onGround && !wasOnGround && -sinkBefore > maxTouchdownSinkSpeed && maxTouchdownSinkSpeed > 0f)
                Crash($"hard landing, sink {-sinkBefore:0.0} m/s");
            else if (onGround && maxWheelSpeed > 0f && new Vector2(velocity.x, velocity.z).magnitude > maxWheelSpeed)
                Crash($"tyres failed at {new Vector2(velocity.x, velocity.z).magnitude:0} m/s");
            wasOnGround = onGround;
        }

        /// <summary>One damage step from the current load factor and dynamic pressure (public for tests).</summary>
        public void Evaluate(float loadFactor, float dynamicPressure, float dt)
        {
            var f = Flight;
            float posLimit = f != null && f.config != null ? f.config.positiveGLimit : 9f;
            float negLimit = f != null && f.config != null ? f.config.negativeGLimit : 4.5f;
            bool airborne = f == null || !f.State.onGround;
            LinkParts();
            for (int i = 0; i < parts.Length; i++)
            {
                var p = parts[i];
                if (p == null || p.Separated) continue;
                // Left/right asymmetry so a symmetric overload tears off one side first.
                float strength = this.strength[i];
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

        /// <summary>Jams every control surface damaged below its jam health at its current deflection (public for tests).</summary>
        public void ApplyControlDamage()
        {
            LinkParts();
            var rig = Flight != null ? Flight.rig : null;
            if (rig == null) return;
            foreach (var p in parts)
            {
                if (p == null || !p.IsControlSurface || p.Separated || p.Jammed || p.Health >= p.jamBelowHealth) continue;
                int i = rig.IndexOf(p.controlLabel);
                if (i < 0) continue;
                float a = rig.CurrentAngleDegrees(i);
                rig.surfaces[i].minDegrees = rig.surfaces[i].maxDegrees = a;
                p.Jammed = true;
                LastEvent = $"JAM {p.name} at {a:0}°";
                if (Application.isPlaying) Debug.Log($"[AeroSim] Damage {LastEvent}");
            }
        }

        /// <summary>Drag of the torn roots left on the airframe by separated parts.</summary>
        void ApplyStubDrag(float density)
        {
            LinkParts();
            var body = Flight != null ? Flight.Body : null;
            if (body == null) return;
            foreach (var p in parts)
            {
                if (p == null || !p.Separated || p.stubDragArea <= 0f || (p.ParentPart != null && p.ParentPart.Separated)) continue;
                Vector3 at = body.transform.TransformPoint(p.StubLocal);
                Vector3 v = body.GetPointVelocity(at);
                body.AddForceAtPosition(-v * v.magnitude * 0.5f * density * p.stubDragArea, at);
            }
        }

        /// <summary>Damaged and missing parts for the systems MFD, e.g. "R WING OFF", "L AILERON JAM", "R FIN 60%".</summary>
        public string DamageSummary()
        {
            LinkParts();
            var sb = new System.Text.StringBuilder();
            foreach (var p in parts)
            {
                if (p == null || p.Health >= 0.995f) continue;
                if (p.ParentPart != null && p.ParentPart.Separated) continue;   // went with its parent
                string n = string.IsNullOrEmpty(p.displayName) ? p.name : p.displayName;
                sb.Append(n).Append(' ').Append(p.Separated ? "OFF" : p.Jammed ? "JAM" : Mathf.RoundToInt(p.Health * 100f) + "%").Append('\n');
            }
            return sb.ToString().TrimEnd('\n');
        }

        /// <summary>Lowest health of the parts still on the aircraft (1 when undamaged); shown as STRUCT on the flight MFD.</summary>
        public float WeakestAttachedHealth()
        {
            float h = 1f;
            foreach (var p in parts) if (p != null && !p.Separated && p.Health < h) h = p.Health;
            return h;
        }

        public bool AnyDamage { get { foreach (var p in parts) if (p != null && p.Health < 0.995f) return true; return false; } }

        /// <summary>Tears a part off now: removes its mass from the aircraft and spawns it as debris.</summary>
        public void Break(BreakablePart p, string reason)
        {
            LinkParts();
            if (p == null || p.Separated) return;
            var f = Flight;
            var body = f != null ? f.Body : GetComponent<Rigidbody>();
            if (body != null)
            {
                p.StubLocal = p.RootPointLocal(body.transform);
                float m = p.TotalMass();
                float total = body.mass;
                if (m > 0f && total - m > 100f)
                {
                    Vector3 partLocal = body.transform.InverseTransformPoint(p.WorldCentre());
                    body.centerOfMass = (body.centerOfMass * total - partLocal * m) / (total - m);
                    body.mass = total - m;
                }
            }
            Vector3 centre = p.WorldCentre();
            float kickMass = p.TotalMass();
            p.Separate(body, debrisLifetimeSeconds);
            if (body != null && separationKick > 0f && body.linearVelocity.sqrMagnitude > 1f)
            {
                // The part yanks the airframe as it tears away (aft along the airflow, plus a sideways component), so even
                // a symmetric loss upsets the jet a little; the size varies per part so pairs do not cancel out.
                int h = 17; foreach (char ch in p.name) h = h * 31 + ch;
                float r = (h & 1023) / 1023f;
                Vector3 impulse = -body.linearVelocity.normalized * (0.6f + 0.8f * r) + body.transform.right * (r - 0.5f);
                body.AddForceAtPosition(impulse * kickMass * separationKick, centre, ForceMode.Impulse);
            }
            LastEvent = $"BREAK {p.name} ({reason})";
            if (Application.isPlaying) Debug.Log($"[AeroSim] Damage {LastEvent} V={(f != null ? f.State.airspeed : 0f):0} alt={(f != null ? f.State.altitude : 0f):0}");
        }

        /// <summary>Hard fuselage impact: every part separates and the engines fail.</summary>
        public void Crash(string reason)
        {
            LinkParts();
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
            // One collision often has several contact points on the same part: take the hardest one, once per part.
            impactSpeeds.Clear();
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
                impactSpeeds[part] = impactSpeeds.TryGetValue(part, out float v) ? Mathf.Max(v, normalSpeed) : normalSpeed;
            }
            foreach (var kv in impactSpeeds) Impact(kv.Key, kv.Value);
        }

        /// <summary>One hit on a part at this speed along the contact normal: tears it off above its impact speed,
        /// otherwise damages it, and tears it off when that wears it to zero (public for tests).</summary>
        public void Impact(BreakablePart part, float speed)
        {
            if (part == null || part.Separated) return;   // e.g. left with a parent broken earlier in the same collision
            if (speed >= part.impactBreakSpeed || part.Damage(speed / part.impactBreakSpeed * 0.5f))
                Break(part, $"impact {speed:0} m/s");
        }
    }
}
