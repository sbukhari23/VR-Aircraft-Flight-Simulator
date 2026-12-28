using System;
using UnityEngine;

namespace AeroSimVR.Flight
{
    // Append only: values are serialised by index in prefabs and scenes.
    public enum SwitchFunction { Battery, APU, Engine1, Engine2, Flaps, Canopy, Gear, ParkingBrake, NoseWheelSteering, HudPower, MfdPower, WingFold, SpeedBrake, WeaponBay, ExteriorLights, LandingLight, CockpitLights, MasterArm }
    public enum ApuState { Off, Starting, Running, SpoolingDown }

    /// <summary>
    /// Aircraft systems for a cold-and-dark start (original AeroSim logic):
    /// BATTERY on (first, and left on) → HUD / MFD power → APU on (refused without battery; ≈8 s spool) → ENG 1 / ENG 2
    /// (refused until bleed air is available from the fully spooled APU or the other running engine) → APU off once
    /// both engines run (turning it off earlier aborts a start in progress) → release BRAKE LOCK → NWS on for taxi. Switch positions are the single source of
    /// truth; cockpit switches, controller buttons and scripts all go through SetSwitch so visuals, systems and
    /// displays agree. The gear travels between up and down over <see cref="gearTransitSeconds"/>; the wheels only
    /// take load when the gear is down and locked.
    /// </summary>
    public sealed class AircraftSystems : MonoBehaviour
    {
        public FlightModel flight;
        public AircraftCommandBuffer commands;
        [Tooltip("Spawn ready to fly (battery, displays, engines on, APU off, brake released).")]
        public bool hotStart;
        [Min(0.5f)] public float apuStartSeconds = 8f;
        [Min(0.1f)] public float gearTransitSeconds = 4f;
        [Tooltip("Wings may only fold on the ground below this ground speed (m/s).")]
        public float wingFoldMaxGroundSpeed = 3f;

        public event Action<SwitchFunction, int> SwitchChanged;

        public ApuState Apu { get; private set; } = ApuState.Off;
        public float ApuSpool { get; private set; }
        /// <summary>0 = fully up, 1 = down and locked.</summary>
        public float GearPosition { get; private set; } = 1f;
        public bool GearDownAndLocked => GearPosition >= 1f;
        public bool BatteryOn => Get(SwitchFunction.Battery) == 1;
        public bool ApuRunning => Apu == ApuState.Running;
        public bool BleedAirAvailable => ApuRunning || EngineRunning(0) || EngineRunning(1);
        /// <summary>Generators online (APU or an engine) — full avionics power.</summary>
        public bool AcPower => BatteryOn && (ApuRunning || EngineRunning(0) || EngineRunning(1));
        /// <summary>Battery bus live.</summary>
        public bool HudPowered => BatteryOn && Get(SwitchFunction.HudPower) == 1 && !Flicker;
        public bool MfdPowered => BatteryOn && Get(SwitchFunction.MfdPower) == 1 && !Flicker;
        /// <summary>Generators shot out: the displays drop out in short bursts.</summary>
        public bool DisplayFault { get; set; }
        /// <summary>With a display fault: about this share of the time the displays are dark (1 = always).</summary>
        public float DisplayDarkness { get; set; } = 0.3f;
        bool Flicker => DisplayFault && (DisplayDarkness >= 1f || Mathf.PerlinNoise(Time.unscaledTime * 3.1f, 0.37f) < 0.42f + (DisplayDarkness - 0.3f) * 0.45f);
        /// <summary>Gear lever position (1 = DOWN). See <see cref="GearPosition"/> for the actual gear.</summary>
        public bool GearDown => Get(SwitchFunction.Gear) == 1;
        public bool WingsFolded => Get(SwitchFunction.WingFold) == 1;

        readonly int[] positions = new int[Enum.GetValues(typeof(SwitchFunction)).Length];
        bool initialised;

        public static int PositionCount(SwitchFunction f) => f == SwitchFunction.Flaps || f == SwitchFunction.CockpitLights ? 3 : 2;

        /// <summary>Flaps are set by the FCS from the gear handle (F-22A): half with the gear down, up otherwise.</summary>
        public bool AutomaticFlaps => flight != null && flight.config != null && flight.config.automaticFlaps;

        readonly bool[] legFailed = new bool[3];
        /// <summary>A collapsed or shot-away leg (0 nose, 1 left, 2 right) carries no load any more.</summary>
        /// <summary>The canopy has been torn off.</summary>
        public bool CanopyGone { get; set; }
        /// <summary>The cockpit is open to the outside: canopy open or gone.</summary>
        public bool CabinOpen => CanopyGone || Get(SwitchFunction.Canopy) == 1;

        public bool LegFailed(int i) => legFailed[i];
        public void FailLeg(int i) { if (i < 0 || i > 2 || legFailed[i]) return; legFailed[i] = true; ApplyWheels(); }

        void Awake() => Initialise();

        public void Initialise()
        {
            if (initialised) return;
            initialised = true;
            Set(SwitchFunction.Gear, 1, true);
            GearPosition = 1f;
            Set(SwitchFunction.ParkingBrake, hotStart ? 0 : 1, true);
            Set(SwitchFunction.NoseWheelSteering, hotStart ? 1 : 0, true);
            // HUD and MFD switches are left ON (as in a parked jet): the displays come alive with the battery and can
            // still be switched off on their own (2026-12-10b, user: needing both switches on top of BATT was "weird").
            Set(SwitchFunction.HudPower, 1, true);
            Set(SwitchFunction.MfdPower, 1, true);
            if (hotStart)
            {
                Set(SwitchFunction.Battery, 1, true);
                Set(SwitchFunction.Engine1, 1, true);
                Set(SwitchFunction.Engine2, 1, true);
                if (flight != null) { flight.startEnginesRunning = true; }
            }
            else if (flight != null) flight.startEnginesRunning = false;
            Publish();
        }

        /// <summary>Puts a hot aircraft straight into flight configuration (gear up and locked) for an airborne start.</summary>
        public void StartAirborne()
        {
            Initialise();
            positions[(int)SwitchFunction.Gear] = 0; positions[(int)SwitchFunction.NoseWheelSteering] = 0;
            GearPosition = 0f;
            if (AutomaticFlaps) positions[(int)SwitchFunction.Flaps] = 0;
            positions[(int)SwitchFunction.MasterArm] = 1;      // already over the fight
            Publish();
        }

        public int Get(SwitchFunction f) => positions[(int)f];

        /// <summary>Requests a switch position. Returns false if the change is refused (e.g. gear up on the ground).</summary>
        public bool SetSwitch(SwitchFunction f, int position) => Set(f, position, false);

        public void Cycle(SwitchFunction f) => SetSwitch(f, (Get(f) + 1) % PositionCount(f));

        bool Set(SwitchFunction f, int position, bool force)
        {
            position = Mathf.Clamp(position, 0, PositionCount(f) - 1);
            if (!force && Refused(f, position)) return false;
            if (positions[(int)f] == position && !force) return true;
            positions[(int)f] = position;
            // the gear handle takes the flap lever along on this jet; the pilot can still move it (2026-12-25)
            if (f == SwitchFunction.Gear && AutomaticFlaps) positions[(int)SwitchFunction.Flaps] = position == 1 ? 1 : 0;
            Publish();
            SwitchChanged?.Invoke(f, position);
            return true;
        }

        bool Refused(SwitchFunction f, int position)
        {
            // Start interlocks (BATTERY first, APU on battery, engines on bleed air from a fully spooled APU or the
            // other running engine). Refused switches simply do not move.
            if (f == SwitchFunction.APU && position == 1 && !BatteryOn) return true;
            if ((f == SwitchFunction.Engine1 || f == SwitchFunction.Engine2) && position == 1 && !(BatteryOn && BleedAirAvailable)) return true;
            if (flight == null) return false;
            var s = flight.State;
            if (f == SwitchFunction.Gear && position == 0 && s.onGround) return true;          // weight on wheels
            if (f == SwitchFunction.WeaponBay && position == 1 && !BatteryOn) return true;
            if (f == SwitchFunction.WingFold && position == 1 && (!s.onGround || s.groundSpeed > wingFoldMaxGroundSpeed)) return true;
            return false;
        }

        void Publish()
        {
            if (commands != null)
            {
                commands.parkingBrake = Get(SwitchFunction.ParkingBrake) == 1;
                commands.flaps = FlightInputShaping.FlapDetents[Get(SwitchFunction.Flaps)];
                commands.canopyOpen = Get(SwitchFunction.Canopy) == 1;
                commands.nwsEngaged = Get(SwitchFunction.NoseWheelSteering) == 1;
                commands.speedBrake = Get(SwitchFunction.SpeedBrake);
            }
            ApplyWheels();
        }

        // 2026-11-25f: wheels are never disabled. Re-enabling a WheelCollider in flight reset the rigidbody's velocity
        // (reproduced: 165 m/s → 0.2 m/s in one step the moment the gear locked down), which was the "jet stops at zero
        // speed, then speeds back up" seen on the headset. A gear that is not down and locked now just carries no load:
        // zero spring, damper and tyre grip (belly contact is the fuselage colliders' job).
        struct WheelTuning { public JointSpring spring; public WheelFrictionCurve fwd, side; public Vector3 center; }
        const float WheelTuck = 1.75f;
        readonly System.Collections.Generic.Dictionary<WheelCollider, WheelTuning> wheelTuning = new();

        void ApplyWheels()
        {
            if (flight == null) return;
            bool load = GearDownAndLocked && GearDown;
            for (int i = 0; i < flight.mainWheels.Length; i++) SetWheelLoad(flight.mainWheels[i], load && !legFailed[Mathf.Min(i + 1, 2)]);
            SetWheelLoad(flight.noseWheel, load && !legFailed[0]);
        }

        void SetWheelLoad(WheelCollider w, bool load)
        {
            if (w == null) return;
            if (!w.enabled) w.enabled = true;   // only ever turned on (at initialise), never toggled in flight
            if (!wheelTuning.TryGetValue(w, out var t))
            {
                t = new WheelTuning { spring = w.suspensionSpring, fwd = w.forwardFriction, side = w.sidewaysFriction, center = w.center };
                wheelTuning[w] = t;
            }
            if (load)
            {
                w.center = t.center; w.suspensionSpring = t.spring; w.forwardFriction = t.fwd; w.sidewaysFriction = t.side;
            }
            else
            {
                // Even with zero spring a wheel is a hard, frictionless stop at the end of its travel: wheels-up landings
                // floated 0.8 m above the runway and never slowed down. Tucked into the body, the belly touches instead.
                w.center = t.center + Vector3.up * WheelTuck;
                var s = t.spring; s.spring = 0f; s.damper = 0f; w.suspensionSpring = s;
                var f = t.fwd; f.stiffness = 0f; w.forwardFriction = f;
                var sd = t.side; sd.stiffness = 0f; w.sidewaysFriction = sd;
            }
        }

        /// <summary>True when the wheels carry load (gear down and locked).</summary>
        public bool WheelsLoaded => GearDownAndLocked && GearDown;

        bool EngineRunning(int i) =>
            flight != null && i < flight.engines.Length && flight.engines[i].State == EngineState.Running;

        public EngineState EngineStateOf(int i) => flight != null && i < flight.engines.Length ? flight.engines[i].State : EngineState.Off;

        void Update() => Step(Time.deltaTime);

        /// <summary>Advances APU, engine start and gear travel. Public for tests.</summary>
        public void Step(float dt)
        {
            if (!initialised) Initialise();
            // Gear travel (hydraulics assumed available).
            float gearTarget = GearDown ? 1f : 0f;
            if (GearPosition != gearTarget)   // exact: MoveTowards lands on the target, Approximately could stop short of locked
            {
                bool wasLocked = GearDownAndLocked;
                GearPosition = Mathf.MoveTowards(GearPosition, gearTarget, dt / gearTransitSeconds);
                if (wasLocked != GearDownAndLocked) ApplyWheels();
            }
            // APU
            bool apuSwitch = Get(SwitchFunction.APU) == 1 && BatteryOn;
            switch (Apu)
            {
                case ApuState.Off: if (apuSwitch) Apu = ApuState.Starting; break;
                case ApuState.Starting:
                    if (!apuSwitch) { Apu = ApuState.SpoolingDown; break; }
                    ApuSpool = Mathf.MoveTowards(ApuSpool, 1f, dt / apuStartSeconds);
                    if (ApuSpool >= 1f) Apu = ApuState.Running;
                    break;
                case ApuState.Running: if (!apuSwitch) Apu = ApuState.SpoolingDown; break;
                case ApuState.SpoolingDown:
                    if (apuSwitch) { Apu = ApuState.Starting; break; }
                    ApuSpool = Mathf.MoveTowards(ApuSpool, 0f, dt / 4f);
                    if (ApuSpool <= 0f) Apu = ApuState.Off;
                    break;
            }
            // Engines: switch ON requests a start once bleed air and battery are available; OFF shuts down.
            if (flight == null) return;
            for (int i = 0; i < flight.engines.Length && i < 2; i++)
            {
                var e = flight.engines[i];
                bool on = Get(i == 0 ? SwitchFunction.Engine1 : SwitchFunction.Engine2) == 1;
                bool idle = e.State == EngineState.Off || e.State == EngineState.ShuttingDown;
                bool active = e.State == EngineState.Running || e.State == EngineState.Starting;
                if (on && BatteryOn && idle && BleedAirAvailable) e.RequestStart();
                else if (active && (!on || (e.State == EngineState.Starting && (!BatteryOn || !BleedAirAvailable))))
                    e.RequestShutdown();   // switched off, or the start lost battery / bleed air (APU off too early): start aborts
            }
        }
    }
}
