using System;
using System.Text;
using AeroSimVR.Combat;
using UnityEngine;

namespace AeroSimVR.Flight
{
    /// <summary>
    /// What is inside the airframe, and what happens when it is hit (original AeroSim design, 2026-12-22). Every round and
    /// missile fragment is a ray through the aircraft: it damages the structural parts it crosses and the components on its
    /// way, so where the jet is hit decides what stops working.
    /// <list type="bullet">
    /// <item>engine: loses thrust and core speed, then fails; can burn (shutting it down starves the fire)</item>
    /// <item>fuel tank: leaks (weight and fuel drain away, vapour trail); a leak can catch fire, and a fire that burns
    /// through the tank explodes</item>
    /// <item>hydraulics: two circuits; a holed one bleeds dry and the actuators slow down; both dry = controls frozen</item>
    /// <item>flight computer: direct law, no limiters, no thrust vectoring</item>
    /// <item>generators: flickering displays. Radar: no radar missiles. Gun: jams. Gear leg: collapses at touchdown</item>
    /// </list>
    /// </summary>
    [RequireComponent(typeof(AircraftDamage))]
    public sealed class AircraftInternals : MonoBehaviour
    {
        public enum Kind { Engine, FuelTank, Hydraulics, FlightComputer, Generator, Radar, Gun, GearLeg }

        [Serializable]
        public sealed class Component
        {
            public string displayName = "";
            public Kind kind;
            [Tooltip("Engine 0/1, hydraulic circuit 0/1, gear leg 0 nose / 1 left / 2 right.")] public int index;
            [Tooltip("Ends of the component's axis in aircraft space (Unity).")] public Vector3 a, b;
            [Min(0.05f)] public float radius = 0.4f;
            [Tooltip("Health lost to one cannon round through the middle.")] [Range(0, 1)] public float hitDamage = 0.2f;
            [Tooltip("Structural part it sits in; it is gone when that part separates.")] public BreakablePart inside;
            public float Health { get; set; } = 1f;
            /// <summary>0 = no fire, 1 = fully developed.</summary>
            public float Fire { get; set; }
            /// <summary>Distance of a point (aircraft space) from this component's axis.</summary>
            public float DistanceTo(Vector3 at) => SegmentSegment(at, at, a, b);
            public bool Lost => inside != null && inside.Separated;
            public Vector3 Centre => (a + b) * 0.5f;
        }

        public Component[] components = Array.Empty<Component>();
        [Tooltip("Fuselage axis and radius (aircraft space) for hits on the centre body.")]
        public Vector3 bodyNose = new(0, 0, 8f), bodyTail = new(0, 0, -7f);
        [Min(0.1f)] public float bodyRadius = 1f;
        [Tooltip("Seconds a full fire needs to burn through a fuel tank.")] [Min(1)] public float tankBurnSeconds = 32f;
        [Tooltip("Tail section: tears off when the centre body is shot through (null = the jet breaks up instead).")]
        public BreakablePart tail;

        /// <summary>Centre-body structure left, 1..0.</summary>
        public float BodyHealth { get; private set; } = 1f;
        public bool RadarWorks => Works(Kind.Radar);
        public bool GunWorks => Works(Kind.Gun);
        public bool OnFire { get { foreach (var c in components) if (c.Fire > 0f && !c.Lost) return true; return false; } }
        public bool AnyDamage { get { if (BodyHealth < 0.995f) return true; foreach (var c in components) if (c.Health < 0.995f) return true; return false; } }

        AircraftDamage damage; FlightModel flight; AircraftSystems systems;
        System.Random rng;
        readonly float[] pressure = { 1f, 1f };
        float hydraulicLimit = 1f, limitGoal = 1f, limitPerSecond;

        /// <summary>The hydraulics that are left sink to this level (0..1) over some seconds and stay there.</summary>
        public void LimitHydraulics(float level, float seconds) { limitGoal = Mathf.Min(limitGoal, Mathf.Clamp01(level)); limitPerSecond = 1f / Mathf.Max(seconds, 0.1f); }

        void Awake() => Initialise();

        public void Initialise()
        {
            damage = GetComponent<AircraftDamage>(); flight = GetComponent<FlightModel>(); systems = GetComponent<AircraftSystems>();
            rng ??= new System.Random(Application.isPlaying ? Environment.TickCount : 1234);
        }

        /// <summary>Fixed random sequence for tests.</summary>
        public void Seed(int seed) => rng = new System.Random(seed);
        float Roll() { if (rng == null) Initialise(); return (float)rng.NextDouble(); }

        bool Works(Kind k) { foreach (var c in components) if (c.kind == k && (c.Lost || c.Health < 0.3f)) return false; return true; }

        // ------------------------------------------------------------------ hits
        /// <summary>One round or fragment along a world-space line. energy 1 = a 20 mm round. Returns true if it hit anything.</summary>
        public bool Hit(Vector3 worldPoint, Vector3 worldDirection, float energy)
        {
            if (damage == null) Initialise();
            if (energy <= 0f || worldDirection.sqrMagnitude < 1e-6f) return false;
            Vector3 d = transform.InverseTransformDirection(worldDirection).normalized, p = transform.InverseTransformPoint(worldPoint);
            Vector3 from = p - d * 12f, to = p + d * 12f;
            bool hit = false;
            foreach (var part in damage.parts)
            {
                if (part == null || part.Separated || !part.TryGetComponent(out BoxCollider box)) continue;
                Vector3 a = part.transform.InverseTransformPoint(transform.TransformPoint(from)), b = part.transform.InverseTransformPoint(transform.TransformPoint(to));
                if (!SegmentHitsBox(a, b, box.center, box.size * 0.5f)) continue;
                hit = true;
                if (part.Damage(0.075f * energy * part.fragility)) damage.Break(part, "shot away");
            }
            float body = SegmentSegment(from, to, bodyNose, bodyTail);
            if (body < bodyRadius * 1.1f) { hit = true; BodyHealth = Mathf.Max(0f, BodyHealth - 0.018f * energy); }
            foreach (var c in components)
            {
                if (c.Lost) continue;
                float miss = SegmentSegment(from, to, c.a, c.b);
                if (miss > c.radius) continue;
                hit = true;
                Wound(c, c.hitDamage * energy * (1f - 0.5f * miss / c.radius), true);
            }
            if (BodyHealth <= 0f && !damage.Crashed)
            {
                if (tail != null && !tail.Separated) { damage.Break(tail, "airframe broken"); BodyHealth = 0.25f; }
                else damage.Crash("airframe broke up");
            }
            return hit;
        }

        /// <summary>A warhead bursting near the jet: fragments towards the aircraft plus blast on the parts closest to it.</summary>
        public void Blast(Vector3 worldPoint, float power)
        {
            if (damage == null) Initialise();
            Vector3 p = transform.InverseTransformPoint(worldPoint);
            const int fragments = 26;
            float energy = power / 9f / fragments * 4f;
            // fragments leave in all directions; the ones aimed at the near side of the jet dominate
            Vector3 near = new(Mathf.Clamp(p.x, -5f, 5f), Mathf.Clamp(p.y, -0.6f, 1.2f), Mathf.Clamp(p.z, -7f, 7f));
            for (int i = 0; i < fragments; i++)
            {
                Vector3 aim = Vector3.Lerp(near, new Vector3((Roll() - 0.5f) * 11f, (Roll() - 0.5f) * 2f, (Roll() - 0.5f) * 15f), Roll());
                Vector3 dir = aim - p;
                if (dir.sqrMagnitude < 0.01f) dir = Vector3.up;
                Hit(transform.TransformPoint(aim), transform.TransformDirection(dir), energy);
            }
            foreach (var part in damage.parts)
            {
                if (part == null || part.Separated) continue;
                float dist = Vector3.Distance(part.WorldCentre(), worldPoint);
                if (dist < 10f && part.Damage(power * 0.0062f * (1f - dist / 10f))) damage.Break(part, "blast");
            }
        }

        /// <summary>The body hits the ground at this speed (m/s) without a full crash: skin and lower tanks suffer.</summary>
        public void Slam(float speed)
        {
            if (speed < 3f) return;
            if (damage == null) Initialise();
            BodyHealth = Mathf.Max(0.05f, BodyHealth - (speed - 3f) * 0.05f);
            foreach (var c in components) if (c.kind == Kind.FuelTank && c.inside == null) Wound(c, (speed - 3f) * 0.03f, true);
            damage.Report($"BELLY IMPACT {speed:0} m/s");
        }

        /// <summary>A torn-off cover takes pipes and wiring with it: damages the closest component (aircraft space) within 2.5 m.</summary>
        public void WoundNearest(Vector3 at, float amount)
        {
            Component best = null; float distance = 2.5f;
            foreach (var c in components)
            {
                if (c.Lost || c.kind == Kind.GearLeg) continue;
                float d = SegmentSegment(at, at, c.a, c.b);
                if (d < distance) { distance = d; best = c; }
            }
            Wound(best, amount, true);
        }

        /// <summary>Takes health off a component and starts what follows from it: leaks, fires, failures.</summary>
        public void Wound(Component c, float amount, bool incendiary)
        {
            if (c == null || c.Lost || amount <= 0f) return;
            float before = c.Health;
            c.Health = Mathf.Max(0f, c.Health - amount);
            if (before > 0.3f && c.Health <= 0.3f && damage != null) damage.Report(c.displayName + " FAILED");
            if (!incendiary || c.Fire > 0f) return;
            float chance = c.kind == Kind.FuelTank && FuelLeft > 50f ? 0.16f * (1.2f - c.Health) : c.kind == Kind.Engine && EngineRunning(c.index) ? 0.10f * (1.2f - c.Health) : 0f;
            if (Roll() < chance) Ignite(c);
        }

        public void Ignite(Component c)
        {
            if (c == null || c.Fire > 0f || c.Lost) return;
            c.Fire = 0.05f;
            if (damage != null) damage.Report(c.displayName + " FIRE");
        }

        float FuelLeft => flight == null || flight.config == null || flight.config.fuelKg <= 0f ? 1000f : flight.FuelKg;
        bool EngineRunning(int i) => flight != null && i < flight.engines.Length && flight.engines[i] != null && flight.engines[i].State == EngineState.Running;

        // ------------------------------------------------------------------ consequences
        /// <summary>Advances leaks, fires and failures (called by AircraftDamage.Step).</summary>
        public void Step(float dt)
        {
            if (flight == null) Initialise();
            if (flight == null || damage.Crashed) return;
            float leak = 0f, hydraulics = 0f; bool computer = true, power = true; int circuits = 0;
            foreach (var c in components)
            {
                float h = c.Lost ? 0f : c.Health;
                switch (c.kind)
                {
                    case Kind.Engine:
                        if (c.index >= flight.engines.Length || flight.engines[c.index] == null) break;
                        var e = flight.engines[c.index];
                        e.Condition = h * damage.EngineFactor(c.index); e.NozzleLost = damage.NozzleLost(c.index);
                        if ((c.Lost || h < 0.12f) && e.State != EngineState.Failed) { e.Fail(); damage.Report(c.displayName + " FAILED"); }
                        if (c.Fire > 0f)
                        {
                            bool fed = e.State == EngineState.Running || e.State == EngineState.Starting;
                            c.Fire = Mathf.Clamp01(c.Fire + (fed ? dt / 8f : -dt / 6f));      // no fuel flow: the fire dies
                            c.Health = Mathf.Max(0f, c.Health - c.Fire * dt / 30f);
                            if (c.Fire >= 1f && fed) Spread(c, dt);
                        }
                        break;
                    case Kind.FuelTank:
                        if (!c.Lost && h < 0.95f && FuelLeft > 0f) leak += (1f - h) * 14f;
                        if (c.Lost && FuelLeft > 0f) leak += 9f;
                        if (c.Fire > 0f && !c.Lost)
                        {
                            c.Fire = FuelLeft > 0f ? Mathf.Clamp01(c.Fire + dt / 10f) : Mathf.Max(0f, c.Fire - dt / 4f);
                            c.Health = Mathf.Max(0f, c.Health - c.Fire * dt / tankBurnSeconds);
                            if (c.inside != null && c.inside.Damage(c.Fire * dt / (tankBurnSeconds * 1.3f))) damage.Break(c.inside, "burnt through");
                            else if (c.Health <= 0f && FuelLeft > 50f) { damage.Crash("fuel tank exploded"); return; }
                        }
                        break;
                    case Kind.Hydraulics:
                        int i = Mathf.Clamp(c.index, 0, 1); circuits++;
                        pressure[i] = h < 0.6f ? Mathf.MoveTowards(pressure[i], 0f, dt / Mathf.Lerp(8f, 60f, h / 0.6f)) : pressure[i];
                        hydraulics += pressure[i];
                        break;
                    case Kind.FlightComputer: computer &= h >= 0.3f; break;
                    case Kind.Generator: power &= h >= 0.3f; break;
                    case Kind.GearLeg: if (h < 0.3f && systems != null) damage.CollapseLeg(c.index, "leg shot through"); break;
                }
            }
            flight.FuelLeak = leak;
            hydraulicLimit = Mathf.MoveTowards(hydraulicLimit, limitGoal, limitPerSecond * dt);
            flight.DirectLaw = !computer;
            if (flight.rig != null && circuits > 0) flight.rig.Hydraulics = Mathf.Min(hydraulicLimit, hydraulics / circuits * 1.25f);   // one good circuit = 62 % rate
            if (systems != null) systems.DisplayFault = !power;
        }

        void Spread(Component from, float dt)
        {
            foreach (var c in components)
                if (c != from && !c.Lost && c.kind != Kind.GearLeg && (c.Centre - from.Centre).sqrMagnitude < 9f)
                {
                    c.Health = Mathf.Max(0f, c.Health - dt / 60f);
                    if (c.kind == Kind.FuelTank && c.Health < 0.8f && c.Fire <= 0f && Roll() < dt * 0.05f) Ignite(c);
                }
        }

        // ------------------------------------------------------------------ pictures
        float puff;
        void Update()
        {
            if (flight == null || CombatEffects.Instance == null) return;
            puff += Time.deltaTime * 60f;
            int n = Mathf.Min((int)puff, 3); puff -= (int)puff;
            if (n <= 0) return;
            Vector3 v = flight.Body != null ? flight.Body.linearVelocity : Vector3.zero;
            foreach (var c in components)
            {
                if (c.Lost && c.kind != Kind.FuelTank) continue;
                bool fuel = c.kind == Kind.FuelTank && FuelLeft > 0f && (c.Lost || c.Health < 0.9f), engine = c.kind == Kind.Engine && c.Health < 0.6f && EngineRunning(c.index);
                if (!fuel && !engine && c.Fire <= 0f) continue;
                Vector3 at = transform.TransformPoint(c.kind == Kind.Engine ? c.b : c.Centre);
                for (int i = 0; i < n; i++)
                {
                    Vector3 p = at - v * (Time.deltaTime * (0.93f + (float)i / n));   // particles move on once more this frame
                    if (c.Fire > 0f)
                    {
                        CombatEffects.Glow(p, v * 0.93f, 0.8f + 2.2f * c.Fire, 0.16f, new Color(1f, 0.55f, 0.2f, 1f));
                        CombatEffects.Smoke(p, v * 0.55f, 2.6f + 4f * c.Fire, 4f, new Color(0.07f, 0.07f, 0.07f, 0.75f));
                    }
                    else CombatEffects.Smoke(p, v * 0.7f, fuel ? 1.6f : 2.2f, fuel ? 1.6f : 3f, fuel ? new Color(0.9f, 0.92f, 0.95f, 0.35f) : new Color(0.25f, 0.25f, 0.26f, 0.5f));
                }
            }
        }

        /// <summary>Lines for the damage page: "ENG 1 45%", "L TANK LEAK", "HYD A 0%".</summary>
        public void Summarise(StringBuilder sb)
        {
            if (BodyHealth < 0.995f) sb.Append("BODY ").Append(Mathf.RoundToInt(BodyHealth * 100f)).Append("%\n");
            foreach (var c in components)
            {
                if (c.Lost || (c.Health >= 0.995f && c.Fire <= 0f)) continue;
                sb.Append(c.displayName).Append(' ');
                if (c.Fire > 0f) sb.Append("FIRE");
                else if (c.kind == Kind.FuelTank) sb.Append(FuelLeft > 0f ? "LEAK" : "EMPTY");
                else if (c.Health < 0.3f && c.kind != Kind.Engine) sb.Append("FAIL");
                else sb.Append(Mathf.RoundToInt(c.Health * 100f)).Append('%');
                sb.Append('\n');
            }
        }

        // ------------------------------------------------------------------ geometry
        public static bool SegmentHitsBox(Vector3 a, Vector3 b, Vector3 centre, Vector3 half)
        {
            Vector3 d = b - a; float t0 = 0f, t1 = 1f;
            for (int i = 0; i < 3; i++)
            {
                float lo = centre[i] - half[i] - a[i], hi = centre[i] + half[i] - a[i];
                if (Mathf.Abs(d[i]) < 1e-7f) { if (lo > 0f || hi < 0f) return false; continue; }
                float u = lo / d[i], w = hi / d[i]; if (u > w) (u, w) = (w, u);
                t0 = Mathf.Max(t0, u); t1 = Mathf.Min(t1, w);
                if (t0 > t1) return false;
            }
            return true;
        }

        /// <summary>Shortest distance between two segments.</summary>
        public static float SegmentSegment(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2)
        {
            Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
            float a = d1.sqrMagnitude, e = d2.sqrMagnitude, f = Vector3.Dot(d2, r), s, t;
            if (a < 1e-9f) { s = 0f; t = e < 1e-9f ? 0f : Mathf.Clamp01(f / e); }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e < 1e-9f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                else
                {
                    float b = Vector3.Dot(d1, d2), den = a * e - b * b;
                    s = den > 1e-9f ? Mathf.Clamp01((b * f - c * e) / den) : 0f;
                    t = (b * s + f) / e;
                    if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); } else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); }
                }
            }
            return Vector3.Distance(p1 + d1 * s, p2 + d2 * t);
        }
    }
}
