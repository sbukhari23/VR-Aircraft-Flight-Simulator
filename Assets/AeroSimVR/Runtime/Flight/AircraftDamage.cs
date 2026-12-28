using AeroSimVR.Combat;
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
    /// parts of their own since 2026-12-10b: damage weakens them, heavy damage jams them, losing one removes its control. After a crash the scene reloads (<see cref="reloadAfterCrashSeconds"/>).
    /// </summary>
    [RequireComponent(typeof(FlightModel))]
    public sealed class AircraftDamage : MonoBehaviour
    {
        public BreakablePart[] parts = System.Array.Empty<BreakablePart>();
        [Tooltip("Colliders of the fuselage itself: a hard hit on one of these is a crash.")]
        public Collider[] fuselageColliders = System.Array.Empty<Collider>();
        [Tooltip("Fuselage impact speed along the contact normal (m/s) that counts as a crash.")]
        [Min(1)] public float crashImpactSpeed = 12f;
        [Tooltip("Share of the speed along the ground (above 40 m/s) that counts as impact speed: a fast scrape hits harder than a slow one.")]
        [Range(0, 0.3f)] public float slidingShare = 0.08f;
        [Tooltip("Health lost per second per g above the structural limit (FlightModel config positiveGLimit / negativeGLimit).")]
        [Min(0)] public float overstressDamagePerG = 0.12f;
        [Tooltip("Health lost per second per 10 % of dynamic pressure above a part's limit.")]
        [Min(0)] public float overspeedDamageRate = 0.25f;
        [Tooltip("Separated debris is removed after this many seconds (0 = keep).")]
        [Min(0)] public float debrisLifetimeSeconds = 45f;
        [Tooltip("Speed (m/s) of the jolt a part gives the aircraft as it tears away (varies 0.6-1.4x per part).")]
        [Min(0)] public float separationKick = 3f;
        [Tooltip("Sink rate at touchdown (m/s) that collapses the gear. Wheels are raycasts and never collide, " +
                 "so landings are judged here.")]
        [Min(0)] public float maxTouchdownSinkSpeed = 6.5f;
        [Tooltip("Sink rate at touchdown (m/s) that breaks the airframe. Between maxTouchdownSinkSpeed and this the gear collapses " +
                 "and the jet slides on its belly.")]
        [Min(0)] public float crashSinkSpeed = 9.5f;
        [Tooltip("Ground speed (m/s) on the wheels above which the tyres heat up. They burst after some seconds there (about 12 s at 10 m/s above, 3 s at 40).")]
        [Min(0)] public float maxWheelSpeed = 150f;
        [Tooltip("After a crash the active scene reloads after this many seconds (0 = never).")]
        [Min(0)] public float reloadAfterCrashSeconds = 8f;

        public bool Crashed { get; private set; }
        /// <summary>Still in one piece but not flying again: lying on the ground with a collapsed gear.</summary>
        public bool Disabled { get; private set; }
        /// <summary>Raised when the reset after a crash is due. With no listener the active scene reloads instead.</summary>
        public event System.Action CrashReset;
        /// <summary>Raised for every new failure, for the cockpit and the radio ("ENG 1 FIRE").</summary>
        public event System.Action<string> Failure;
        readonly bool[] burstTyres = new bool[3];
        readonly float[] tyreHeat = new float[3];
        /// <summary>0..1, one = bursts (1 left, 2 right).</summary>
        public float TyreHeat(int i) => tyreHeat[i];
        /// <summary>Rolling so fast that the pilot should lift off (or slow down) now.</summary>
        public bool TyresHot { get; private set; }
        public bool TyreBurst(int i) => burstTyres[i];

        string notice = ""; float noticeLeft;
        /// <summary>Short text for the HUD while a failure is new ("ENGINE"), else empty.</summary>
        public string Notice => noticeLeft > 0f ? notice : "";
        public void Announce(string text, float seconds = 10f) { notice = text; noticeLeft = seconds; }

        public void Report(string what)
        {
            LastEvent = what;
            if (Application.isPlaying) Debug.Log($"[AeroSim] Damage {what}");
            Failure?.Invoke(what);
        }

        AircraftInternals internals; bool internalsKnown;
        public AircraftInternals Internals
        {
            get { if (!internalsKnown) { internalsKnown = true; internals = GetComponent<AircraftInternals>(); if (internals != null) internals.Initialise(); } return internals; }
        }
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
            if (noticeLeft > 0f) noticeLeft -= dt;
            if (f.rig != null)
                foreach (var p in parts)
                    if (p != null && p.isCanopy && !p.Separated) p.Openness = Mathf.Abs(f.rig.CurrentAngleDegrees(f.rig.IndexOf(p.name))) / 30f;
            Evaluate(s.loadFactor, q, dt);
            Vector3 v = f.Body != null ? f.Body.linearVelocity : Vector3.zero;
            CheckLanding(s.onGround, lastVerticalSpeed, v);
            HeatTyres(s.onGround, new Vector2(v.x, v.z).magnitude, s.rollDegrees, dt);
            if (f.Body != null) { velocityBefore = v; spinBefore = f.Body.angularVelocity; }
            lastVerticalSpeed = s.verticalSpeed;
            ApplyControlDamage();
            ApplyStubDrag(Atmosphere.Density(s.altitude));
            if (Internals != null) Internals.Step(dt);
            GroundDamage(f, s, dt);
            if (Crashed) BurnWreck(f, dt);
            if ((Crashed || Disabled) && reloadAfterCrashSeconds > 0f && Application.isPlaying)
            {
                crashTimer += dt;
                if (crashTimer >= reloadAfterCrashSeconds && !reloadRequested)
                {
                    reloadRequested = true;
                    if (CrashReset != null) CrashReset();
                    else UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
                }
            }
        }

        Vector3 velocityBefore, spinBefore;      // before the physics step: what the parts hit the ground with

        /// <summary>Tyres rolling above their speed limit heat up and burst, the one under the low wing first (public for tests).</summary>
        public void HeatTyres(bool onGround, float speed, float bank, float dt)
        {
            TyresHot = onGround && !Crashed && maxWheelSpeed > 0f && speed > maxWheelSpeed * 0.93f;
            float over = onGround ? speed - maxWheelSpeed : -1f;
            for (int i = 1; i <= 2; i++)
            {
                if (burstTyres[i] || maxWheelSpeed <= 0f) continue;
                if (over <= 0f) { tyreHeat[i] = Mathf.Max(0f, tyreHeat[i] - dt * 0.05f); continue; }
                tyreHeat[i] += over / 120f * Load(i, bank) * dt;
                if (tyreHeat[i] >= 1f) BurstTyre(i, $"{speed:0} m/s");
            }
        }

        /// <summary>Share of the weight on one side: even as long as the jet rolls about level.</summary>
        static float Load(int i, float bank) => 1f + Mathf.Clamp((Mathf.Abs(bank) - 3f) * 0.12f, 0f, 0.5f) * (bank > 0f == (i == 2) ? 1f : -1f);

        void BurstTyre(int i, string why) { if (burstTyres[i]) return; burstTyres[i] = true; tyreHeat[i] = 1f; Report($"{(i == 1 ? "L" : "R")} tyres burst at {why}"); }

        float airborneFor = 10f;      // seconds since the wheels left the ground; a jet that starts in the air has flown

        /// <summary>Judges a touchdown: too high a sink rate collapses the gear, far too fast bursts the tyres at once
        /// (public for tests). sinkBefore is the vertical speed in the step before the wheels touched.</summary>
        public void CheckLanding(bool onGround, float sinkBefore, Vector3 velocity)
        {
            if (Crashed) { wasOnGround = onGround; return; }
            float sink = -sinkBefore, speed = new Vector2(velocity.x, velocity.z).magnitude;
            if (onGround && !wasOnGround && maxTouchdownSinkSpeed > 0f && sink > maxTouchdownSinkSpeed * 0.7f)
            {
                if (sink > crashSinkSpeed) Crash($"hard landing, sink {sink:0.0} m/s");
                else if (sink > maxTouchdownSinkSpeed)
                {
                    // the leg under the low wing goes first; close to the limit the others hold
                    float bank = Flight != null ? Flight.State.rollDegrees : 0f, over = Mathf.InverseLerp(maxTouchdownSinkSpeed, crashSinkSpeed, sink);
                    string why = $"hard landing, sink {sink:0.0} m/s";
                    CollapseLeg(bank >= 0f ? 2 : 1, why);
                    if (over > 0.25f) CollapseLeg(bank >= 0f ? 1 : 2, why);
                    if (over > 0.6f) CollapseLeg(0, why);
                }
                else WoundGear(Mathf.InverseLerp(maxTouchdownSinkSpeed * 0.7f, maxTouchdownSinkSpeed, sink) * 0.6f);
            }
            // wheels that stand still and meet the runway at this speed do not live long enough to heat up
            // (only after a flight: a jet that skips on its take-off run has wheels that turn already. That used to burst one tyre
            // at once, and always the right one in a level jet, 2026-12-28)
            if (onGround && !wasOnGround && maxWheelSpeed > 0f && speed > maxWheelSpeed * 1.1f && airborneFor > 5f)
            {
                float bank = Flight != null ? Flight.State.rollDegrees : 0f;
                for (int i = 1; i <= 2; i++) if (speed * Load(i, bank) > maxWheelSpeed * 1.15f) BurstTyre(i, $"{speed:0} m/s");
            }
            airborneFor = onGround ? 0f : airborneFor + Time.fixedDeltaTime;
            wasOnGround = onGround;
        }

        /// <summary>Breaks a landing-gear leg (0 nose, 1 left, 2 right): it carries no load any more and tears off.</summary>
        public void CollapseLeg(int i, string reason)
        {
            var sys = GetComponent<AircraftSystems>();
            if (sys == null || sys.LegFailed(i)) return;
            sys.FailLeg(i);
            Report($"{(i == 0 ? "NOSE" : i == 1 ? "L" : "R")} GEAR COLLAPSED ({reason})");
            if (!Application.isPlaying || !TryGetComponent(out GearAnimator gear) || i >= gear.legs.Length || gear.legs[i].leg == null) return;
            var leg = gear.legs[i].leg; var body = Flight.Body;
            if (sys.GearPosition <= 0f) return;                       // lost inside its bay: nothing to see
            Vector3 at = leg.position + Vector3.down;
            leg.SetParent(null, true);
            var rb = leg.gameObject.AddComponent<Rigidbody>(); rb.mass = 250f; rb.linearVelocity = body.GetPointVelocity(at) * 0.8f + Vector3.up * 3f; rb.angularVelocity = transform.right * -6f;
            var box = leg.gameObject.AddComponent<BoxCollider>();
            foreach (var c in GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(box, c);
            CombatEffects.Sparks(at, body.linearVelocity * 0.6f, 24);
            CombatEffects.Smoke(at, body.linearVelocity * 0.3f, 4f, 3f, new Color(0.4f, 0.38f, 0.35f, 0.7f));
            Destroy(leg.gameObject, 30f);
        }

        void WoundGear(float amount)
        {
            if (Internals == null || amount <= 0.05f) return;
            foreach (var c in internals.components) if (c.kind == AircraftInternals.Kind.GearLeg) internals.Wound(c, amount * (c.index == 0 ? 0.6f : 1f), false);
            Report("GEAR OVERLOADED");
        }

        float scrapeTimer, stillTimer, wreckTimer; int blasts;

        /// <summary>Burst tyres drag their side; a jet that has slid to a stop on its belly is out of the sortie.</summary>
        void GroundDamage(FlightModel f, AircraftState s, float dt)
        {
            if (f.Body == null || Crashed) return;
            Vector3 v = f.Body.linearVelocity;
            for (int i = 1; i <= 2; i++)
                if (burstTyres[i] && s.onGround && s.airspeed > 1f && f.mainWheels.Length >= i && f.mainWheels[i - 1] != null)
                {
                    Vector3 at = f.mainWheels[i - 1].transform.position + Vector3.down * 0.5f;
                    f.Body.AddForceAtPosition(-Vector3.ProjectOnPlane(v, Vector3.up).normalized * f.Body.mass * 0.9f, at);
                    if (Application.isPlaying && s.airspeed > 15f) CombatEffects.Sparks(at, v * 0.5f, 1);
                }
            var sys = f.GetComponent<AircraftSystems>();
            bool legGone = sys != null && (sys.LegFailed(0) || sys.LegFailed(1) || sys.LegFailed(2));
            scrapeTimer -= dt;
            bool down = s.onGround || scrapeTimer > 0f;
            stillTimer = (legGone || !s.onGround) && down && v.sqrMagnitude < 4f ? stillTimer + dt : 0f;
            if (stillTimer > 3f && !Disabled) { Disabled = true; Report("AIRCRAFT DISABLED"); }
        }

        void OnCollisionStay(Collision c)
        {
            Judge(c);       // parts that touch only now, after the first ones gave way
            if (Crashed || Flight == null || Flight.Body == null || c.contactCount == 0) return;
            Vector3 v = Flight.Body.linearVelocity;
            if (v.sqrMagnitude < 100f) return;
            CombatEffects.Sparks(c.GetContact(0).point, v * 0.55f, 2);
            // a wing or fin dragged along the ground is ground away
            for (int i = 0; i < c.contactCount; i++)
            {
                var col = c.GetContact(i).thisCollider; var part = col != null ? col.GetComponentInParent<BreakablePart>() : null;
                if (part == null || part.Separated || part.bodySection || !worn.Add(part)) continue;
                if (part.Damage(Time.fixedDeltaTime * v.magnitude * 0.0035f)) Break(part, "ground away");
            }
            worn.Clear();
            // skin worn away by the slide: tanks near the contact suffer, slowly (a scraped tail does not hole the forward tank)
            if (Internals == null || Crashed) return;
            Vector3 at = transform.InverseTransformPoint(c.GetContact(0).point);
            foreach (var k in internals.components)
                if (k.kind == AircraftInternals.Kind.FuelTank && k.inside == null && k.DistanceTo(at) < 2.5f)
                {
                    internals.Wound(k, Time.fixedDeltaTime * v.magnitude * 0.0006f, false);
                    if (k.Health < 0.9f && Random.value < Time.fixedDeltaTime * 0.12f * (1f - k.Health)) internals.Ignite(k);   // sparks on a holed tank
                }
        }

        /// <summary>After a crash the wreck burns, with a few more explosions as the fuel cooks off.</summary>
        void BurnWreck(FlightModel f, float dt)
        {
            if (!Application.isPlaying || f.Body == null) return;
            wreckTimer += dt;
            Vector3 p = f.Body.worldCenterOfMass, v = f.Body.linearVelocity;
            if (blasts < 3 && wreckTimer > 0.5f + blasts * 1.1f) { blasts++; CombatEffects.Explosion(p + Random.insideUnitSphere * 5f, 16f - blasts * 3f, v * 0.5f); }
            if (Random.value < dt * 25f) CombatEffects.Glow(p + Random.insideUnitSphere * 3f, v + Vector3.up * 2f, 4f, 0.5f, new Color(1f, 0.5f, 0.18f, 1f));
            if (Random.value < dt * 10f) CombatEffects.Smoke(p, v * 0.5f + Vector3.up * 7f, 7f, 9f, new Color(0.06f, 0.06f, 0.06f, 0.85f));
        }

        /// <summary>One damage step from the current load factor and dynamic pressure (public for tests).</summary>
        public void Evaluate(float loadFactor, float dynamicPressure, float dt)
        {
            var f = Flight;
            float posLimit = f != null && f.config != null ? f.config.positiveGLimit : 9f;
            float negLimit = f != null && f.config != null ? f.config.negativeGLimit : 4.5f;
            bool airborne = f == null || (!f.State.onGround && scrapeTimer <= 0f);   // a belly bump is an impact, not flight load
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
                if (p.maxOpenPressure > 0f && p.Openness > 0.12f && dynamicPressure > p.maxOpenPressure * strength)
                {
                    Break(p, $"open at q={dynamicPressure / 1000f:0.0} kPa"); continue;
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
                Jam(p);
            }
        }

        /// <summary>Freezes one control surface where it is, or lets it run away to a share of its travel first (runaway > 0).
        /// False if it has no hinge or is stuck or gone already.</summary>
        public bool Jam(BreakablePart p, float runaway = 0f)
        {
            var rig = Flight != null ? Flight.rig : null;
            if (rig == null || p == null || !p.IsControlSurface || p.Separated || p.Jammed) return false;
            int i = rig.IndexOf(p.controlLabel);
            if (i < 0) return false;
            float a = runaway > 0f ? rig.surfaces[i].maxDegrees * runaway : rig.CurrentAngleDegrees(i);
            rig.surfaces[i].minDegrees = rig.surfaces[i].maxDegrees = a;
            p.Jammed = true;
            LastEvent = $"JAM {p.name} at {a:0}°";
            if (Application.isPlaying) Debug.Log($"[AeroSim] Damage {LastEvent}");
            return true;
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
                if (p == null || (p.Health >= 0.995f && !p.Jammed)) continue;
                if (p.ParentPart != null && p.ParentPart.Separated) continue;   // went with its parent
                string n = string.IsNullOrEmpty(p.displayName) ? p.name : p.displayName;
                sb.Append(n).Append(' ').Append(p.Separated ? "OFF" : p.Jammed ? "JAM" : Mathf.RoundToInt(p.Health * 100f) + "%").Append('\n');
            }
            if (Internals != null) internals.Summarise(sb);
            for (int i = 1; i <= 2; i++) if (burstTyres[i]) sb.Append(i == 1 ? "L TYRES\n" : "R TYRES\n");
            if (TryGetComponent(out AircraftSystems sys)) for (int i = 0; i < 3; i++) if (sys.LegFailed(i)) sb.Append(i == 0 ? "NOSE" : i == 1 ? "L" : "R").Append(" GEAR OFF\n");
            return sb.ToString().TrimEnd('\n');
        }

        /// <summary>Lowest health of the parts still on the aircraft (1 when undamaged); shown as STRUCT on the flight MFD.</summary>
        public float WeakestAttachedHealth()
        {
            float h = 1f;
            foreach (var p in parts) if (p != null && !p.Separated && p.Health < h) h = p.Health;
            return h;
        }

        public bool AnyDamage { get { foreach (var p in parts) if (p != null && (p.Health < 0.995f || p.Jammed)) return true; return (Internals != null && internals.AnyDamage) || burstTyres[1] || burstTyres[2]; } }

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
            if (p.isCanopy && TryGetComponent(out AircraftSystems cabin)) cabin.CanopyGone = true;
            if (p.coversSystems && Internals != null) internals.WoundNearest(transform.InverseTransformPoint(centre), 0.35f);
            if (p.carriesEngines && f != null) foreach (var e in f.engines) e?.Fail();
            if (Application.isPlaying)
            {
                Vector3 v0 = body != null ? body.linearVelocity : Vector3.zero;
                CombatEffects.Sparks(centre, v0 * 0.9f, 18);
                CombatEffects.Smoke(centre, v0 * 0.7f, 4f, 2.5f, new Color(0.3f, 0.3f, 0.3f, 0.6f));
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
            if (Application.isPlaying && f != null && f.Body != null)
            {
                float fuel = f.config != null && f.config.fuelKg > 0f ? f.FuelKg / f.config.fuelKg : 0.7f;
                CombatEffects.Explosion(f.Body.worldCenterOfMass, Mathf.Lerp(14f, 38f, fuel), f.Body.linearVelocity * 0.4f);
                f.Body.angularVelocity += Random.insideUnitSphere * 2.5f;
            }
            LastEvent = "CRASH " + reason;
            if (Application.isPlaying) Debug.Log($"[AeroSim] Damage {LastEvent}");
        }

        /// <summary>Thrust left on an engine after damage to its intake and nozzle, 1..0.</summary>
        public float EngineFactor(int index)
        {
            float k = 1f;
            foreach (var p in parts)
                if (p != null && p.engineIndex == index) k *= 1f - p.engineLoss * (p.Separated ? 1f : 0.5f * (1f - p.Health));
            return k;
        }

        /// <summary>The engine's nozzle has been torn off.</summary>
        public bool NozzleLost(int index)
        {
            foreach (var p in parts) if (p != null && p.engineIndex == index && p.Separated && p.name.StartsWith("Nozzle")) return true;
            return false;
        }

        /// <summary>The body scrapes or hits the ground at this speed: the belly skin goes first.</summary>
        public void HitBelly(float speed)
        {
            if (Internals != null) Internals.Slam(speed);
            if (speed < 3f || Crashed) return;
            foreach (var p in parts) if (p != null && p.belly && !p.Separated) Impact(p, speed);
        }

        void OnCollisionEnter(Collision c) => Judge(c);

        readonly System.Collections.Generic.Dictionary<Collider, float> touched = new();
        readonly System.Collections.Generic.HashSet<BreakablePart> worn = new();

        /// <summary>How hard a contact is (m/s): the speed into the surface, plus a share of a fast slide along it.</summary>
        public float Severity(Vector3 velocity, Vector3 normal)
        {
            float into = Mathf.Abs(Vector3.Dot(velocity, normal));
            float along = (velocity - normal * Vector3.Dot(velocity, normal)).magnitude;
            return into < 0.5f ? into : into + Mathf.Max(0f, along - 40f) * slidingShare;
        }

        /// <summary>
        /// Judges every collider that touches something now and did not a moment ago, by the speed it had before the physics
        /// step. The solver stops the whole jet at the first part that touches; without this the drop tank took the entire blow
        /// and the body behind it was never looked at (2026-12-25f). A part that gives way takes only a little speed off the jet.
        /// </summary>
        void Judge(Collision c)
        {
            if (c.collider is CharacterController) return;      // somebody on foot bumps into the jet
            impactSpeeds.Clear(); scrapeTimer = 0.3f; var body = Flight != null ? Flight.Body : null;
            if (Crashed) { Settle(body, 1f); return; }
            float now = Time.time, belly = 0f, hardest = 0f;
            for (int i = 0; i < c.contactCount; i++)
            {
                var contact = c.GetContact(i); var col = contact.thisCollider;
                if (col == null) continue;
                bool known = touched.TryGetValue(col, out float last) && now - last < 0.25f && last < now;
                touched[col] = now;
                if (known) continue;
                Vector3 v = body != null ? velocityBefore + 0.5f * Vector3.Cross(spinBefore, contact.point - body.worldCenterOfMass)      // a rotating end carries only part of the jet
                                       : c.relativeVelocity;
                if (c.rigidbody != null) v -= c.rigidbody.GetPointVelocity(contact.point);
                float speed = Severity(v, contact.normal);
                if (c.rigidbody != null) speed *= Mathf.Clamp01(Mathf.Sqrt(c.rigidbody.mass / 3000f));      // loose pieces hit no harder than they weigh
                var part = col.GetComponentInParent<BreakablePart>();
                bool fuselage = part == null || !part.transform.IsChildOf(transform) || System.Array.IndexOf(fuselageColliders, col) >= 0;
                if (fuselage) belly = Mathf.Max(belly, speed);
                else if (!part.Separated) impactSpeeds[part] = impactSpeeds.TryGetValue(part, out float s) ? Mathf.Max(s, speed) : speed;
            }
            if (belly >= crashImpactSpeed) { Crash($"fuselage impact {belly:0} m/s"); Settle(body, 0.5f); return; }
            int gone = SeparatedCount; float strongest = 0f;
            foreach (var kv in impactSpeeds) { hardest = Mathf.Max(hardest, kv.Value); Impact(kv.Key, kv.Value); if (Crashed) { Settle(body, 0.5f); return; } if (kv.Key.Separated) strongest = Mathf.Max(strongest, kv.Key.impactBreakSpeed); }
            HitBelly(belly);
            // only broken parts touched: the jet goes on almost as fast as before, into whatever comes next
            if (body != null && belly <= 0f && SeparatedCount > gone && hardest > 0f)
            {
                float kept = 1f - Mathf.Clamp01(strongest / Mathf.Max(hardest, 0.1f)) * 0.45f;
                body.linearVelocity = Vector3.Lerp(body.linearVelocity, velocityBefore, kept);
                body.angularVelocity = Vector3.Lerp(body.angularVelocity, spinBefore, kept * 0.6f);
            }
        }

        /// <summary>A wreck crumples: it slides on, but does not leap back into the air (it climbed 200 m before 2026-12-25f).</summary>
        static void Settle(Rigidbody body, float kept)
        {
            if (body == null) return;
            Vector3 v = body.linearVelocity * kept; v.y = Mathf.Min(v.y, Mathf.Max(3f, new Vector2(v.x, v.z).magnitude * 0.12f)); body.linearVelocity = v;
        }

        /// <summary>One hit on a part at this speed along the contact normal: tears it off above its impact speed,
        /// otherwise damages it, and tears it off when that wears it to zero (public for tests).</summary>
        public void Impact(BreakablePart part, float speed)
        {
            if (part == null || part.Separated) return;   // e.g. left with a parent broken earlier in the same collision
            // The nose or tail driven into something, or any part at a speed no airframe survives: the whole jet is lost.
            if (speed >= (part.bodySection ? crashImpactSpeed * 1.3f : crashImpactSpeed * 2.6f)) { Crash($"{part.displayName} impact {speed:0} m/s"); return; }
            if (speed >= part.impactBreakSpeed || part.Damage(speed / part.impactBreakSpeed * 0.6f))
                Break(part, $"impact {speed:0} m/s");
        }
    }
}
