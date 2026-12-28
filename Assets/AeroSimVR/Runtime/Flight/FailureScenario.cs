using UnityEngine;

namespace AeroSimVR.Flight
{
    /// <summary>Failures that can be picked before a flight to practise them.</summary>
    public enum FailureKind { None, Engine, Hydraulics, Electrical, ControlJam }

    /// <summary>How bad the failure is. Every kind has all three.</summary>
    public enum FailureSeverity { Low, Medium, High }

    /// <summary>
    /// Lets one chosen system fail in flight (2026-12-27). It works through the jet's own damage model, so displays, warnings
    /// and handling react as they do to real damage:
    /// <list type="bullet">
    /// <item>engine: one engine dies; medium: its fragments also weaken the other one; high: the other one burns and dies too</item>
    /// <item>hydraulics: one of the two circuits runs dry; medium: the other one is weak; high: it bleeds down to an emergency rest</item>
    /// <item>electrical: the displays drop out in bursts; medium: most of the time, and no radar; high: they stay dark and the hydraulic pumps weaken</item>
    /// <item>control jam: one aileron stays where it is; medium: it runs away to half; high: to its stop, and a rudder jams too</item>
    /// </list>
    /// All of them can be flown home (high needs a quick and gentle hand). Add it with <see cref="Arm"/>; it strikes once, after <see cref="delaySeconds"/> in the air.
    /// </summary>
    [RequireComponent(typeof(AircraftDamage))]
    public sealed class FailureScenario : MonoBehaviour
    {
        public const float DefaultDelay = 30f;

        public FailureKind kind;
        public FailureSeverity severity = FailureSeverity.Medium;
        [Tooltip("Seconds in the air before it happens. Touching the ground starts the count again.")]
        [Min(0)] public float delaySeconds = DefaultDelay;
        [Tooltip("0 left, 1 right, -1 either.")] [Range(-1, 1)] public int side = -1;

        /// <summary>The failure has happened.</summary>
        public bool Struck { get; private set; }

        float airborne;
        AircraftDamage damage; FlightModel flight;

        /// <summary>Sets the failure of a jet; None takes a pending one away. One that has struck stays.</summary>
        public static FailureScenario Arm(FlightModel jet, FailureKind kind, FailureSeverity severity = FailureSeverity.Medium, float delaySeconds = DefaultDelay)
        {
            if (jet == null || !jet.TryGetComponent(out AircraftDamage _)) return null;
            if (!jet.TryGetComponent(out FailureScenario s))
            {
                if (kind == FailureKind.None) return null;
                s = jet.gameObject.AddComponent<FailureScenario>();
            }
            if (!s.Struck && s.kind != kind) { s.kind = kind; s.airborne = 0f; }
            if (!s.Struck) s.severity = severity;
            s.delaySeconds = delaySeconds;
            return s;
        }

        /// <summary>One line for the menus: what this failure does at this level.</summary>
        public static string Describe(FailureKind kind, FailureSeverity severity) => (kind, severity) switch
        {
            (FailureKind.None, _) => "Nothing fails.",
            (FailureKind.Engine, FailureSeverity.Low) => "One engine stops.",
            (FailureKind.Engine, FailureSeverity.Medium) => "One engine stops, the other loses power and its afterburner.",
            (FailureKind.Engine, _) => "One engine stops, the other catches fire. Expect to glide.",
            (FailureKind.Hydraulics, FailureSeverity.Low) => "One circuit is lost, the controls move slower.",
            (FailureKind.Hydraulics, FailureSeverity.Medium) => "One circuit is lost, the other is weak. The controls are slow.",
            (FailureKind.Hydraulics, _) => "The pressure drains away until the controls hardly move.",
            (FailureKind.Electrical, FailureSeverity.Low) => "The screens flicker.",
            (FailureKind.Electrical, FailureSeverity.Medium) => "The screens are dark most of the time, no radar.",
            (FailureKind.Electrical, _) => "All screens dark, no radar, slow controls.",
            (_, FailureSeverity.Low) => "One aileron sticks where it is.",
            (_, FailureSeverity.Medium) => "One aileron runs to half and sticks. The jet rolls.",
            _ => "One aileron runs to its stop and a rudder jams.",
        };

        void FixedUpdate() { if (Bind()) Step(Time.fixedDeltaTime, !flight.State.onGround); }

        bool Bind()
        {
            if (damage == null) damage = GetComponent<AircraftDamage>();
            if (flight == null) flight = GetComponent<FlightModel>();
            return damage != null && flight != null;
        }

        /// <summary>Counts the time in the air (public for tests).</summary>
        public void Step(float dt, bool inTheAir)
        {
            if (Struck || kind == FailureKind.None || !Bind() || damage.Crashed) return;
            airborne = inTheAir ? airborne + dt : 0f;
            if (inTheAir && airborne >= delaySeconds) Strike();
        }

        /// <summary>Makes it happen now. False if this jet has nothing left that could fail that way.</summary>
        public bool Strike()
        {
            if (Struck || kind == FailureKind.None || !Bind()) return false;
            Struck = true;
            int first = side < 0 ? Random.Range(0, 2) : side;
            bool done = Hit(first) || (side < 0 && Hit(1 - first));
            if (done) damage.Announce(kind switch { FailureKind.Engine => "ENGINE", FailureKind.Hydraulics => "HYD", FailureKind.Electrical => "GEN", _ => "JAM" });
            if (Application.isPlaying) Debug.Log($"[AeroSim] Failure scenario {kind} {severity}: {(done ? damage.LastEvent : "nothing left to fail")}");
            return done;
        }

        bool Hit(int i) => kind switch
        {
            FailureKind.Engine => Engine(i),
            FailureKind.Hydraulics => Hydraulics(i),
            FailureKind.Electrical => Electrics(),
            FailureKind.ControlJam => Controls(i == 0 ? "L" : "R"),
            _ => false,
        };

        bool Engine(int i)
        {
            if (i >= flight.engines.Length || flight.engines[i] == null || flight.engines[i].State == EngineState.Failed) return false;
            if (damage.Internals != null)
                foreach (var c in damage.Internals.components)
                    if (c.kind == AircraftInternals.Kind.Engine && c.index == i) c.Health = 0f;     // reads 0 % on the damage page
            flight.engines[i].Fail();
            damage.Report($"ENG {i + 1} FAILED");
            if (severity != FailureSeverity.Low && damage.Internals != null)
                foreach (var c in damage.Internals.components)
                    if (c.kind == AircraftInternals.Kind.Engine && c.index != i && !c.Lost)
                    {
                        c.Health = Mathf.Min(c.Health, severity == FailureSeverity.High ? 0.5f : 0.38f);      // below 0.4 there is no afterburner
                        if (severity == FailureSeverity.High) damage.Internals.Ignite(c);                      // burns out in about 15 s; shutting it down saves it
                    }
            return true;
        }

        bool Hydraulics(int i)
        {
            if (!Component(AircraftInternals.Kind.Hydraulics, i)) return false;
            if (severity == FailureSeverity.Medium) damage.Internals.LimitHydraulics(0.12f, 8f);
            else if (severity == FailureSeverity.High) damage.Internals.LimitHydraulics(0.05f, 45f);
            return true;
        }

        bool Electrics()
        {
            if (!Component(AircraftInternals.Kind.Generator, 0)) return false;
            if (severity == FailureSeverity.Low) return true;
            if (TryGetComponent(out AircraftSystems systems)) systems.DisplayDarkness = severity == FailureSeverity.High ? 1f : 0.75f;
            Component(AircraftInternals.Kind.Radar, 0);
            if (severity == FailureSeverity.High) damage.Internals.LimitHydraulics(0.15f, 15f);       // the pumps lose power too
            return true;
        }

        bool Controls(string side)
        {
            float part = severity == FailureSeverity.High ? 1f : severity == FailureSeverity.Medium ? 0.5f : 0f;
            if (!Surface("Aileron_" + side, part)) return false;
            if (severity == FailureSeverity.High) Surface("Rudder_" + side, 0.3f);
            return true;
        }

        bool Component(AircraftInternals.Kind which, int i)
        {
            if (damage.Internals == null) return false;
            foreach (var c in damage.Internals.components)
                if (c.kind == which && c.index == i && !c.Lost && c.Health >= 0.3f) { damage.Internals.Wound(c, 1f, false); return true; }
            return false;
        }

        /// <summary>part 0 = sticks where it is, otherwise it runs to this share of its upward or right travel first.</summary>
        bool Surface(string label, float part)
        {
            foreach (var p in damage.parts) if (p != null && p.controlLabel == label && damage.Jam(p, part)) { damage.Report(p.displayName.Length > 0 ? p.displayName + " JAMMED" : label + " JAMMED"); return true; }
            return false;
        }
    }
}
