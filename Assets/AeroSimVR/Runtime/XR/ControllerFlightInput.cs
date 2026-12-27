using AeroSimVR.Flight;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AeroSimVR.XR
{
    /// <summary>
    /// Quest Touch thumbsticks for the seated cockpit. Writes the AircraftCommandBuffer when present (the FlightModel then
    /// drives the surfaces); otherwise drives a ControlSurfaceRig directly (visual review).
    /// Nothing held: the right thumbstick flies (pull back = nose up), the left one is rudder and throttle.
    /// Stick held: the thumbstick of that hand trims pitch and the other hand's is the rudder, whichever hand holds what.
    /// Throttle held: its thumbstick keeps the rudder but no longer moves the lever. Buttons are in <see cref="ContextControls"/>.
    /// </summary>
    public sealed class ControllerFlightInput : MonoBehaviour
    {
        public ControlSurfaceRig rig;
        public AircraftCommandBuffer commands;
        [Tooltip("When set, the flap and canopy state is read from the aircraft systems.")]
        public AircraftSystems systems;
        [Range(0, 0.5f)] public float deadZone = 0.12f;
        [Range(0, 1)] public float expo = 0.35f;
        [Tooltip("Off: pull the stick back for nose up (aircraft convention).")]
        public bool invertPitch;
        [Tooltip("Throttle change per second at full thumbstick deflection.")]
        [Min(0.05f)] public float throttleRatePerSecond = 0.5f;
        [Tooltip("Pitch trim change per second at full deflection (VR stick held).")]
        [Min(0.01f)] public float trimRatePerSecond = 0.25f;

        public float Pitch { get; private set; }
        public float Roll { get; private set; }
        public float Yaw { get; private set; }
        public float Flaps { get; private set; }
        public bool CanopyOpen { get; private set; }

        InputAction stick, leftStick;

        void Awake()
        {
            stick = new InputAction("Flight Stick", InputActionType.Value,
                "<XRController>{RightHand}/{Primary2DAxis}", expectedControlType: "Vector2");
            leftStick = new InputAction("Rudder/Throttle", InputActionType.Value,
                "<XRController>{LeftHand}/{Primary2DAxis}", expectedControlType: "Vector2");
        }

        void OnEnable() { foreach (var a in Actions()) a.Enable(); }
        void OnDisable() { foreach (var a in Actions()) a.Disable(); }
        void OnDestroy() { foreach (var a in Actions()) a.Dispose(); }
        InputAction[] Actions() => new[] { stick, leftStick };

        void Update()
        {
            float dt = Time.deltaTime;
            Vector2 s = stick.ReadValue<Vector2>();
            Vector2 l = leftStick.ReadValue<Vector2>();
            // The stick in the left hand: the thumbsticks change places.
            if (CockpitHand.ContextOf(Hand.Left) == ControlContext.Stick || CockpitHand.ContextOf(Hand.Right) == ControlContext.Throttle) (s, l) = (l, s);
            if (OutsideView.Active)      // an empty hand's thumbstick moves the outside camera
            {
                if (CockpitHand.Holding(ControlContext.Stick) == null) s = Vector2.zero;
                if (CockpitHand.Holding(ControlContext.Throttle) == null) l = Vector2.zero;
            }
            float throttleAxis = l.y;
#if UNITY_EDITOR
            var k = Keyboard.current;
            if (k != null)
            {
                s.y += (k.numpad8Key.isPressed ? 1f : 0f) - (k.numpad2Key.isPressed ? 1f : 0f);
                s.x += (k.numpad6Key.isPressed ? 1f : 0f) - (k.numpad4Key.isPressed ? 1f : 0f);
                l.x += (k.numpad9Key.isPressed ? 1f : 0f) - (k.numpad7Key.isPressed ? 1f : 0f);
                throttleAxis += (k.numpadPlusKey.isPressed ? 1f : 0f) - (k.numpadMinusKey.isPressed ? 1f : 0f);
            }
#endif
            SetStick(s, l.x);
            if (systems != null) { Flaps = commandsFlaps(); CanopyOpen = commands != null && commands.canopyOpen; }
            if (commands != null)
            {
                if (commands.ThrottleFree(CommandSource.Thumbstick))
                    commands.Throttle = commands.Throttle + FlightInputShaping.Axis(throttleAxis, deadZone, 0f) * throttleRatePerSecond * dt;
                if (commands.StickOwner == CommandSource.VirtualStick)
                    commands.pitchTrim = Mathf.Clamp(commands.pitchTrim + FlightInputShaping.Axis(-s.y, deadZone, 0f) * trimRatePerSecond * dt, -1f, 1f);
            }
            ApplyToRig();
        }

        /// <summary>Converts raw stick values into shaped commands. Stick y forward is +1.</summary>
        public void SetStick(Vector2 rightStick, float rudderX)
        {
            float pitch = FlightInputShaping.Axis(-rightStick.y, deadZone, expo);
            Pitch = invertPitch ? -pitch : pitch;
            Roll = FlightInputShaping.Axis(rightStick.x, deadZone, expo);
            Yaw = FlightInputShaping.Axis(rudderX, deadZone, expo);
        }

        public void SetFlaps(float detent) => Flaps = Mathf.Clamp01(detent);
        public void SetCanopy(bool open) => CanopyOpen = open;

        /// <summary>Publishes the commands: to the command buffer if present, otherwise straight to the rig.</summary>
        public void ApplyToRig()
        {
            if (commands != null)
            {
                if (commands.StickFree(CommandSource.Thumbstick) && commands.StickOwner != CommandSource.VirtualStick)
                { commands.pitch = Pitch; commands.roll = Roll; }
                // While the VR stick is held its twist owns yaw, unless the left thumbstick is deflected.
                if (commands.StickOwner != CommandSource.VirtualStick || Mathf.Abs(Yaw) > 0.01f) commands.yaw = Yaw;
                if (systems == null) { commands.flaps = Flaps; commands.canopyOpen = CanopyOpen; }
                return;
            }
            if (rig == null) return;
            rig.pitch = Pitch;
            rig.roll = Roll;
            rig.yaw = Yaw;
            rig.flaps = Flaps;
            rig.canopyOpen = CanopyOpen ? 1f : 0f;
        }

        float commandsFlaps() => commands != null ? commands.flaps : Flaps;
    }
}
