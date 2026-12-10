using AeroSimVR.Flight;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR.Haptics;

namespace AeroSimVR.XR
{
    /// <summary>
    /// Quest Touch buttons/thumbsticks for the seated cockpit. Writes the AircraftCommandBuffer when present
    /// (the FlightModel then drives the surfaces); otherwise drives a ControlSurfaceRig directly (visual review).
    /// Right thumbstick: pitch (pull back = nose up) and roll — only while no VR stick is held; while the VR stick is
    /// held it trims pitch instead. Left thumbstick: x rudder / nose-wheel steering, y throttle rate (while the VR
    /// throttle is not held). Left trigger: wheel brakes (unless pressing a switch). Left X: flap switch. Left Y: canopy
    /// switch. Right A: nose-wheel steering. Right B: recenter (SeatCalibration). Engines start from cockpit switches.
    /// </summary>
    public sealed class ControllerFlightInput : MonoBehaviour
    {
        public ControlSurfaceRig rig;
        public AircraftCommandBuffer commands;
        [Tooltip("When set, X/Y/A move the cockpit switches (flaps, canopy, NWS) through the aircraft systems.")]
        public AircraftSystems systems;
        [Range(0, 0.5f)] public float deadZone = 0.12f;
        [Range(0, 1)] public float expo = 0.35f;
        [Tooltip("Off: pull the stick back for nose up (aircraft convention).")]
        public bool invertPitch;
        [Tooltip("Throttle change per second at full thumbstick deflection.")]
        [Min(0.05f)] public float throttleRatePerSecond = 0.5f;
        [Tooltip("Pitch trim change per second at full deflection (VR stick held).")]
        [Min(0.01f)] public float trimRatePerSecond = 0.25f;
        [Range(0, 1)] public float buttonHapticAmplitude = 0.3f;

        public float Pitch { get; private set; }
        public float Roll { get; private set; }
        public float Yaw { get; private set; }
        public float Flaps { get; private set; }
        public bool CanopyOpen { get; private set; }

        InputAction stick, leftStick, flapStep, canopyToggle, brake, engineToggle, speedBrakeToggle;

        void Awake()
        {
            stick = new InputAction("Flight Stick", InputActionType.Value,
                "<XRController>{RightHand}/{Primary2DAxis}", expectedControlType: "Vector2");
            leftStick = new InputAction("Rudder/Throttle", InputActionType.Value,
                "<XRController>{LeftHand}/{Primary2DAxis}", expectedControlType: "Vector2");
            flapStep = new InputAction("Flap Step", InputActionType.Button, "<XRController>{LeftHand}/{PrimaryButton}");
            canopyToggle = new InputAction("Canopy", InputActionType.Button, "<XRController>{LeftHand}/{SecondaryButton}");
            brake = new InputAction("Brake", InputActionType.Value, "<XRController>{LeftHand}/{Trigger}", expectedControlType: "Axis");
            engineToggle = new InputAction("Engines", InputActionType.Button, "<XRController>{RightHand}/{PrimaryButton}");
            // Speed brake: left thumbstick click (reachable with the throttle in hand, like a throttle-mounted switch).
            speedBrakeToggle = new InputAction("Speed Brake", InputActionType.Button, "<XRController>{LeftHand}/{Primary2DAxisClick}");
            speedBrakeToggle.AddBinding("<XRController>{LeftHand}/thumbstickClicked");
#if UNITY_EDITOR
            // Desktop fallback on keys the XR Device Simulator leaves free.
            flapStep.AddBinding("<Keyboard>/f");
            canopyToggle.AddBinding("<Keyboard>/numpad0");
            engineToggle.AddBinding("<Keyboard>/numpadEnter");
            speedBrakeToggle.AddBinding("<Keyboard>/numpadPeriod");
#endif
        }

        void OnEnable() { foreach (var a in Actions()) a.Enable(); }
        void OnDisable() { foreach (var a in Actions()) a.Disable(); }
        void OnDestroy() { foreach (var a in Actions()) a.Dispose(); }
        InputAction[] Actions() => new[] { stick, leftStick, flapStep, canopyToggle, brake, engineToggle, speedBrakeToggle };

        void Update()
        {
            float dt = Time.deltaTime;
            Vector2 s = stick.ReadValue<Vector2>();
            Vector2 l = leftStick.ReadValue<Vector2>();
            float brakeValue = brake.ReadValue<float>();
            float throttleAxis = l.y;
#if UNITY_EDITOR
            var k = Keyboard.current;
            if (k != null)
            {
                s.y += (k.numpad8Key.isPressed ? 1f : 0f) - (k.numpad2Key.isPressed ? 1f : 0f);
                s.x += (k.numpad6Key.isPressed ? 1f : 0f) - (k.numpad4Key.isPressed ? 1f : 0f);
                l.x += (k.numpad9Key.isPressed ? 1f : 0f) - (k.numpad7Key.isPressed ? 1f : 0f);
                throttleAxis += (k.numpadPlusKey.isPressed ? 1f : 0f) - (k.numpadMinusKey.isPressed ? 1f : 0f);
                if (k.numpad5Key.isPressed) brakeValue = 1f;
            }
#endif
            SetStick(s, l.x);
            if (systems != null)
            {
                if (flapStep.WasPressedThisFrame()) { systems.Cycle(SwitchFunction.Flaps); Pulse(flapStep); }
                if (canopyToggle.WasPressedThisFrame()) { systems.Cycle(SwitchFunction.Canopy); Pulse(canopyToggle); }
                if (engineToggle.WasPressedThisFrame()) { systems.Cycle(SwitchFunction.NoseWheelSteering); Pulse(engineToggle); }
                if (speedBrakeToggle.WasPressedThisFrame()) { systems.Cycle(SwitchFunction.SpeedBrake); Pulse(speedBrakeToggle); }
                Flaps = commandsFlaps(); CanopyOpen = commands != null && commands.canopyOpen;
            }
            else
            {
                if (flapStep.WasPressedThisFrame()) { Flaps = FlightInputShaping.NextFlapDetent(Flaps); Pulse(flapStep); }
                if (canopyToggle.WasPressedThisFrame()) { CanopyOpen = !CanopyOpen; Pulse(canopyToggle); }
            }
            if (CockpitHand.IsPoking(Hand.Left)) brakeValue = 0f;   // left trigger is on a switch, not the brakes
            if (commands != null)
            {
                if (commands.ThrottleFree(CommandSource.Thumbstick))
                    commands.Throttle = commands.Throttle + FlightInputShaping.Axis(throttleAxis, deadZone, 0f) * throttleRatePerSecond * dt;
                if (commands.StickOwner == CommandSource.VirtualStick)
                    commands.pitchTrim = Mathf.Clamp(commands.pitchTrim + FlightInputShaping.Axis(-s.y, deadZone, 0f) * trimRatePerSecond * dt, -1f, 1f);
                commands.brake = Mathf.Clamp01(brakeValue);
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

        void Pulse(InputAction action)
        {
            if (buttonHapticAmplitude <= 0 || action.activeControl?.device == null) return;
            var command = SendHapticImpulseCommand.Create(0, buttonHapticAmplitude, 0.05f);
            action.activeControl.device.ExecuteCommand(ref command);
        }
    }
}
