using UnityEngine;

namespace AeroSimVR.Flight
{
    /// <summary>Failures that can be picked before a flight to practise them.</summary>
    public enum FailureKind { None, Engine, Hydraulics, Electrical, ControlJam }

    /// <summary>
    /// Lets one chosen system fail in flight (2026-12-27). It works through the jet's own damage model, so displays, warnings
    /// and handling react as they do to real damage:
    /// <list type="bullet">
    /// <item>engine: one engine dies, the jet yaws and has half its thrust</item>
    /// <item>hydraulics: one of the two circuits runs dry, the control surfaces move slower</item>
    /// <item>electrical: the generator fails, the displays drop out in bursts</item>
    /// <item>control jam: one aileron stays where it is, the jet wants to roll</item>
    /// </list>
    /// All of them leave the jet flyable. Add it with <see cref="Arm"/>; it strikes once, after <see cref="delaySeconds"/> in the air.
    /// </summary>
    [RequireComponent(typeof(AircraftDamage))]
    public sealed class FailureScenario : MonoBehaviour
    {
        public const float DefaultDelay = 30f;

        public FailureKind kind;
        [Tooltip("Seconds in the air before it happens. Touching the ground starts the count again.")]
        [Min(0)] public float delaySeconds = DefaultDelay;
        [Tooltip("0 left, 1 right, -1 either.")] [Range(-1, 1)] public int side = -1;

        /// <summary>The failure has happened.</summary>
        public bool Struck { get; private set; }

        float airborne;
        AircraftDamage damage; FlightModel flight;

        /// <summary>Sets the failure of a jet; None takes a pending one away. One that has struck stays.</summary>
        public static FailureScenario Arm(FlightModel jet, FailureKind kind, float delaySeconds = DefaultDelay)
        {
            if (jet == null || !jet.TryGetComponent(out AircraftDamage _)) return null;
            if (!jet.TryGetComponent(out FailureScenario s))
            {
                if (kind == FailureKind.None) return null;
                s = jet.gameObject.AddComponent<FailureScenario>();
            }
            if (!s.Struck && s.kind != kind) { s.kind = kind; s.airborne = 0f; }
            s.delaySeconds = delaySeconds;
            return s;
        }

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
            if (Application.isPlaying) Debug.Log($"[AeroSim] Failure scenario {kind}: {(done ? damage.LastEvent : "nothing left to fail")}");
            return done;
        }

        bool Hit(int i) => kind switch
        {
            FailureKind.Engine => Engine(i),
            FailureKind.Hydraulics => Component(AircraftInternals.Kind.Hydraulics, i),
            FailureKind.Electrical => Component(AircraftInternals.Kind.Generator, 0),
            FailureKind.ControlJam => Aileron(i == 0 ? "Aileron_L" : "Aileron_R"),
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
            return true;
        }

        bool Component(AircraftInternals.Kind which, int i)
        {
            if (damage.Internals == null) return false;
            foreach (var c in damage.Internals.components)
                if (c.kind == which && c.index == i && !c.Lost && c.Health >= 0.3f) { damage.Internals.Wound(c, 1f, false); return true; }
            return false;
        }

        bool Aileron(string label)
        {
            foreach (var p in damage.parts) if (p != null && p.controlLabel == label && damage.Jam(p)) { damage.Report(p.displayName.Length > 0 ? p.displayName + " JAMMED" : label + " JAMMED"); return true; }
            return false;
        }
    }
}
