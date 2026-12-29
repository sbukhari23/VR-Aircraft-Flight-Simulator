using AeroSimVR.Combat;
using AeroSimVR.Flight;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AeroSimVR.XR
{
    /// <summary>One controller's buttons in one frame.</summary>
    public struct HandButtons
    {
        public float trigger;
        /// <summary>A or X, B or Y, thumbstick click: true in the frame they go down.</summary>
        public bool primary, secondary, click;
        /// <summary>A or X is down in this frame.</summary>
        public bool primaryHeld;
        public Vector2 stick;
    }

    /// <summary>
    /// The buttons follow what the hand is holding, like the switches on a real stick and throttle (2026-12-24). It works
    /// for either hand, so a left-handed pilot can swap them.
    /// <list type="bullet">
    /// <item>Stick: trigger fires, A/X next weapon, B/Y next target, thumbstick up/down trims, click clears the trim.</item>
    /// <item>Throttle: trigger speed brake (as far as it is squeezed) in the air, wheel brakes plus speed brake on the ground;
    /// A/X flares in the air and nose-wheel steering on the ground; B/Y flaps; click latches the speed brake.</item>
    /// <item>Empty hand: nothing (user, 2026-12-27), so no stray press moves flaps or canopy. The trigger works the cockpit's own switches,
    /// right B recentres the seat (<see cref="SeatCalibration"/>), and holding A/X climbs out once the jet is shut down with the canopy open.</item>
    /// </list>
    /// With an outside camera the empty hand's thumbstick turns and zooms it and its B/Y takes the next camera.
    /// Nothing can be fired without holding the stick, and a trigger that was already down when the hand closed on a control
    /// has to be let go first.
    /// </summary>
    public sealed class ContextControls : MonoBehaviour
    {
        public WeaponSystem weapons;
        public AircraftCommandBuffer commands;
        public AircraftSystems systems;
        [Range(0, 1)] public float buffetAmplitude = 0.3f;

        const float Press = 0.6f, ReleaseBelow = 0.35f, AutoBrake = 0.5f;

        sealed class Side
        {
            public Hand hand;
            public InputAction trigger, primary, secondary, click, stick;
            public ControlContext context;
            public bool triggerReady = true, triggerDown; public float hold = -1f;
            public InputAction[] All => new[] { trigger, primary, secondary, click, stick };
        }

        readonly Side[] sides = { new() { hand = Hand.Left }, new() { hand = Hand.Right } };
        FlightModel flight; OutsideView view; Mission.SessionControls session;
        float brake, airbrake, buffetTimer, warnTimer;
        bool wasLocked;

        /// <summary>Wheel brake and speed brake asked for by the triggers (0..1).</summary>

        void Awake()
        {
            foreach (var s in sides)
            {
                string c = "<XRController>{" + s.hand + "Hand}/";
                s.trigger = new InputAction("Trigger " + s.hand, InputActionType.Value, c + "{Trigger}", expectedControlType: "Axis");
                s.primary = new InputAction("Primary " + s.hand, InputActionType.Button, c + "{PrimaryButton}");
                s.secondary = new InputAction("Secondary " + s.hand, InputActionType.Button, c + "{SecondaryButton}");
                s.click = new InputAction("Stick Click " + s.hand, InputActionType.Button, c + "{Primary2DAxisClick}");
                s.click.AddBinding(c + "thumbstickClicked");
                s.stick = new InputAction("Thumbstick " + s.hand, InputActionType.Value, c + "{Primary2DAxis}", expectedControlType: "Vector2");
            }
        }

        void Start() => Wire();
        void OnEnable() { foreach (var s in sides) foreach (var a in s.All) a?.Enable(); }
        void OnDisable() { foreach (var s in sides) foreach (var a in s.All) a?.Disable(); if (weapons != null) weapons.Trigger(false); }
        void OnDestroy() { foreach (var s in sides) foreach (var a in s.All) a?.Dispose(); }

        void Wire()
        {
            if (flight == null) flight = GetComponent<FlightModel>();
            if (commands == null) commands = GetComponent<AircraftCommandBuffer>();
            if (systems == null) systems = GetComponent<AircraftSystems>();
            if (weapons == null) weapons = GetComponent<WeaponSystem>();
            if (view == null) view = GetComponent<OutsideView>();
            if (session == null) session = GetComponent<Mission.SessionControls>();
        }

        void Update()
        {
            if (Mission.SessionControls.Paused)
            {
                // the triggers belong to the pause board; one that is still down afterwards has to be let go first
                foreach (var s in sides) { s.triggerReady = false; s.triggerDown = false; if (OutsideView.Active) view.Orbit(s.stick.ReadValue<Vector2>(), 0f, Time.unscaledDeltaTime); }
                return;
            }
            Begin();
            foreach (var s in sides)
                Apply(s.hand, CockpitHand.ContextOf(s.hand), new HandButtons
                {
                    trigger = CockpitHand.IsPoking(s.hand) ? 0f : s.trigger.ReadValue<float>(),
                    primary = s.primary.WasPressedThisFrame(), primaryHeld = s.primary.IsPressed(), secondary = s.secondary.WasPressedThisFrame(), click = s.click.WasPressedThisFrame(),
                    stick = s.stick.ReadValue<Vector2>(),
                }, Time.deltaTime);
            Keys(Time.deltaTime);
            Finish();
            Feel(Time.deltaTime);
        }

        /// <summary>Starts a frame: whatever no hand asks for goes back to rest.</summary>
        public void Begin() { Wire(); brake = airbrake = 0f; }

        /// <summary>One hand's buttons in its current context (public for tests and tools).</summary>
        public void Apply(Hand hand, ControlContext context, HandButtons b, float dt)
        {
            var s = sides[hand == Hand.Left ? 0 : 1];
            if (s.context != context)
            {
                if (s.context == ControlContext.Stick && weapons != null) weapons.Trigger(false);
                s.context = context; s.triggerReady = b.trigger < ReleaseBelow; s.triggerDown = false;
            }
            bool wasDown = s.triggerDown;
            if (b.trigger < ReleaseBelow) { s.triggerReady = true; s.triggerDown = false; }
            else if (b.trigger > Press) s.triggerDown = true;
            float squeeze = s.triggerReady ? b.trigger : 0f;
            bool pulled = s.triggerReady && s.triggerDown;
            if (pulled && !wasDown && context == ControlContext.Throttle) Pulse(hand, 0.35f, 0.04f);
            switch (context)
            {
                case ControlContext.Stick: Stick(hand, b, pulled, dt); break;
                case ControlContext.Throttle: Throttle(hand, b, squeeze); break;
                default: Free(s, b, dt); break;
            }
        }

        /// <summary>Publishes the brakes: the latched switch and the trigger, whichever asks for more.</summary>
        public void Finish()
        {
            if (commands == null) return;
            // The speed brake left open after touchdown brakes the wheels too, as long as the throttle is at idle (2026-12-29).
            bool open = systems != null && systems.Get(SwitchFunction.SpeedBrake) == 1;
            if (open && flight != null && flight.State.onGround && flight.State.groundSpeed > 8f && commands.Throttle < 0.08f) brake = Mathf.Max(brake, AutoBrake);
            commands.brake = brake;
            commands.speedBrake = Mathf.Max(airbrake, systems != null ? systems.Get(SwitchFunction.SpeedBrake) : 0f);
        }

        float safeCue, holdTime; bool holding;
        bool Ground => flight == null || flight.State.onGround;

        void Stick(Hand hand, HandButtons b, bool pulled, float dt)
        {
            if (weapons != null)
            {
                bool armed = weapons.Armed;
                bool launched = weapons.Trigger(armed && pulled);
                if (launched) Pulse(hand, 0.8f, 0.2f);
                else if (weapons.Firing && weapons.Selected == Weapon.Gun && weapons.gunRounds > 0) Pulse(hand, 0.35f, 0.03f);
                if (!armed && pulled && weapons.Ready && !weapons.MasterArm && Time.time > safeCue) { weapons.RemindArm(); safeCue = Time.time + 1f; Pulse(hand, 0.25f, 0.12f); }
                // tap = next weapon of this mode, hold = change between A/A and A/G
                if (b.primary) { holdTime = 0f; holding = true; }
                if (holding && weapons.Ready)
                {
                    holdTime += dt;
                    if (!b.primaryHeld) { holding = false; weapons.CycleWeapon(); Pulse(hand, 0.3f, 0.04f); }
                    else if (holdTime > 0.45f) { holding = false; weapons.ToggleMode(); Pulse(hand, 0.6f, 0.12f); }
                }
                if (weapons.Ready && b.secondary) { weapons.NextTarget(); Pulse(hand, 0.3f, 0.04f); }
            }
            if (commands == null) return;
            if (b.click) { commands.pitchTrim = 0f; Pulse(hand, 0.3f, 0.04f); }
        }

        void Throttle(Hand hand, HandButtons b, float squeeze)
        {
            if (squeeze < 0.08f) squeeze = 0f;
            if (!Ground || (flight != null && flight.State.airspeed > 25f)) airbrake = Mathf.Max(airbrake, squeeze);   // not while taxiing
            if (Ground) brake = Mathf.Max(brake, squeeze);
            if (b.primary)
            {
                if (!Ground && weapons != null) { weapons.DropFlares(); Pulse(hand, 0.5f, 0.06f); }
                else Cycle(hand, SwitchFunction.NoseWheelSteering);
            }
            if (b.secondary) Cycle(hand, SwitchFunction.Flaps);
            if (b.click) Cycle(hand, SwitchFunction.SpeedBrake);
        }

        void Free(Side s, HandButtons b, float dt)
        {
            if (OutsideView.Active && view != null)
            {
                view.Orbit(b.stick, 0f, Time.unscaledDeltaTime);
                if (b.secondary) { view.Next(); Pulse(s.hand, 0.3f, 0.05f); }
                return;
            }
            if (b.primary && session != null && session.CanClimbOut) s.hold = 0f;
            if (s.hold < 0f) return;
            s.hold = b.primaryHeld ? s.hold + dt : -1f;
            if (s.hold > 0.5f) { s.hold = -1f; Pulse(s.hand, 0.5f, 0.1f); session.Leave(); }
        }

        void Cycle(Hand hand, SwitchFunction f)
        {
            if (systems == null) return;
            systems.Cycle(f);
            Pulse(hand, 0.3f, 0.05f);
        }

        /// <summary>Desktop keys the XR Device Simulator leaves free (Editor only).</summary>
        void Keys(float dt)
        {
#if UNITY_EDITOR
            var k = Keyboard.current;
            if (k == null) return;
            if (k.numpad5Key.isPressed) brake = 1f;
            if (k.numpadPeriodKey.wasPressedThisFrame) Cycle(Hand.Left, SwitchFunction.SpeedBrake);
            if (k.fKey.wasPressedThisFrame) Cycle(Hand.Left, SwitchFunction.Flaps);
            if (k.numpad0Key.wasPressedThisFrame) Cycle(Hand.Left, SwitchFunction.Canopy);
            if (k.numpadEnterKey.wasPressedThisFrame && Ground) Cycle(Hand.Right, SwitchFunction.NoseWheelSteering);
            if (weapons == null) return;
            if (k.numpad1Key.isPressed || k.numpad1Key.wasReleasedThisFrame) weapons.Trigger(weapons.Armed && k.numpad1Key.isPressed);
            if (k.numpad3Key.wasPressedThisFrame) weapons.DropFlares();
            if (k.numpadMultiplyKey.wasPressedThisFrame && weapons.Ready) weapons.CycleWeapon();
            if (k.numpadMinusKey.wasPressedThisFrame) weapons.ToggleMode();
            if (k.numpadPlusKey.wasPressedThisFrame) Cycle(Hand.Left, SwitchFunction.MasterArm);
            if (k.numpadDivideKey.wasPressedThisFrame && weapons.Ready) weapons.NextTarget();
#endif
        }

        /// <summary>What the pilot feels through the controls: buffet near the stall and under g, lock, incoming missile.</summary>
        void Feel(float dt)
        {
            if (flight == null) return;
            var stick = CockpitHand.Holding(ControlContext.Stick); var lever = CockpitHand.Holding(ControlContext.Throttle);
            buffetTimer -= dt; warnTimer -= dt;
            if (stick != null && buffetTimer <= 0f && !Ground)
            {
                float k = Buffet(flight.State);
                if (k > 0.02f) { stick.Pulse(k * buffetAmplitude, 0.05f); buffetTimer = 0.07f; }
            }
            if (weapons == null) return;
            if (weapons.Locked && !wasLocked && stick != null) stick.Pulse(0.55f, 0.09f);
            wasLocked = weapons.Locked;
            if (weapons.Incoming != null && warnTimer <= 0f)
            {
                (lever != null ? lever : stick)?.Pulse(0.6f, 0.08f);
                warnTimer = Mathf.Lerp(0.15f, 0.6f, weapons.IncomingRange / 5000f);
            }
        }

        /// <summary>0..1 shaking of the airframe: separated flow at high angle of attack, then high load factor.</summary>
        public static float Buffet(AircraftState s)
        {
            if (s.airspeed < 40f) return 0f;
            float stall = s.stallWarning ? 1f : Mathf.InverseLerp(16f, 26f, Mathf.Abs(s.angleOfAttack));
            return Mathf.Clamp01(Mathf.Max(stall, Mathf.InverseLerp(5.5f, 9f, Mathf.Abs(s.loadFactor)) * 0.7f));
        }

        static void Pulse(Hand hand, float amplitude, float seconds) { var h = CockpitHand.Get(hand); if (h != null) h.Pulse(amplitude, seconds); }
    }
}
