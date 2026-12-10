using System.Collections.Generic;
using AeroSimVR.XR;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;

namespace AeroSimVR.Core
{
    public sealed class DeviceProofStatus : MonoBehaviour
    {
        public TMP_Text statusText;
        public SeatCalibration calibration;
        public CockpitProofButton powerButton;
        public int ObservedFrames { get; private set; }
        readonly List<XRDisplaySubsystem> displays = new();
        float nextUpdate;

        void Start()
        {
            Application.targetFrameRate = 72;
            SubsystemManager.GetSubsystems(displays);
        }

        void Update()
        {
            ObservedFrames++;
#if UNITY_EDITOR
            if (Keyboard.current != null && Keyboard.current.pKey.wasPressedThisFrame)
                powerButton.Toggle();
#endif
            if (Time.unscaledTime < nextUpdate || statusText == null) return;
            nextUpdate = Time.unscaledTime + 0.25f;
            var head = InputSystem.GetDevice<XRHMD>();
            var left = UnityEngine.InputSystem.XR.XRController.leftHand;
            var right = UnityEngine.InputSystem.XR.XRController.rightHand;
            float refresh = 0;
            foreach (var display in displays)
                if (display.running) display.TryGetDisplayRefreshRate(out refresh);
            statusText.text = "AEROSIM VR  /  DEVICE PROOF\n" +
                $"HEAD {Tracking(head)}   L {Tracking(left)}   R {Tracking(right)}\n" +
                $"POWER {(powerButton.IsOn ? "ON" : "OFF")}   INPUTS {powerButton.InteractionCount}   RECENTER {calibration.RecenterCount}\n" +
                $"DISPLAY {(refresh > 0 ? refresh.ToString("F0") + " Hz" : "EDITOR")}   TARGET 72 FPS\n" +
                "Aim at POWER and squeeze grip. B: recenter.\n" +
                "Desktop: P power / R recenter. Flight model pending.";
        }

        static string Tracking(TrackedDevice device)
        {
            return device != null && device.isTracked.isPressed ? "OK" : "--";
        }
    }
}
