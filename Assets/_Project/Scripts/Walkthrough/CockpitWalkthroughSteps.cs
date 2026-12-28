using AeroSimVR.Flight;
using AeroSimVR.XR;
using UnityEngine;

namespace FlightSim.Walkthrough
{
    /// <summary>
    /// Cockpit part of the walkthrough (engine start, report §2.2 flow "cockpit walkthrough → engine start").
    /// Every step finishes on the jet's real state (AircraftSystems / EngineModel / SeatCalibration), so the guide
    /// can never get out of step with what the pilot actually did. Added to the guide after the airport steps.
    /// </summary>
    [RequireComponent(typeof(WalkthroughGuide))]
    public sealed class CockpitWalkthroughSteps : MonoBehaviour, IWalkthroughSteps
    {
        [Tooltip("Panel pose in jet space while seated: just right of the HUD, above the right console where the start controls are.")]
        public Vector3 panelLocalPosition = new Vector3(0.27f, 0.84f, 4.68f);
        [Tooltip("Panel size while seated (1 = 64 cm wide).")]
        public float panelScale = 0.4f;

        Transform jet;
        AircraftSystems systems;
        SeatCalibration calibration;
        int recenterAtStart = -1;
        bool centred;
        float seatedTime;

        const string PressHint = "Point at it and pull the TRIGGER.";

        public void AddTo(WalkthroughGuide guide)
        {
            guide.CustomPlacement = PlaceInCockpit;
            guide.AddSteps(new[]
            {
                new WalkthroughGuide.Step
                {
                    title = "Centre your view",
                    body = "Sit back comfortably, as if in a real seat. Then press B on the RIGHT controller to line your view up with the pilot's eyes.",
                    hint = "B works at any time. To get out again: left MENU button, then CLIMB OUT.",
                    isDone = Recentered, settled = () => { recenterAtStart = -1; return centred; }, onDone = () => centred = true,
                },
                new WalkthroughGuide.Step
                {
                    title = "Turn on the battery",
                    body = "Find the switch marked BATT on the panel to your right and flip it on. This powers the screens.",
                    hint = PressHint,
                    target = () => Control("SW_Battery"), beaconHeight = 0.12f, beaconSize = 0.07f,
                    isDone = () => Sys != null && Sys.BatteryOn,
                },
                new WalkthroughGuide.Step
                {
                    title = "Start the APU",
                    body = "Flip on the APU switch next to it. The APU is a small engine that gives the air needed to start the main engines.",
                    hint = PressHint,
                    liveHint = () => Sys != null && Sys.Get(SwitchFunction.APU) == 1
                        ? "APU starting: " + Mathf.RoundToInt(Sys.ApuSpool * 100f) + "%. Wait for 100%."
                        : null,
                    target = () => Control("SW_APU"), beaconHeight = 0.12f, beaconSize = 0.07f,
                    isDone = () => Sys != null && Sys.ApuRunning,
                    settled = () => Sys != null && (Sys.ApuRunning || Sys.EngineStateOf(0) == EngineState.Running || Sys.EngineStateOf(1) == EngineState.Running),
                },
                EngineStep(0, "ENG 1", "GRD_Eng1", "SW_Eng1", "Start engine 1"),
                EngineStep(1, "ENG 2", "GRD_Eng2", "SW_Eng2", "Start engine 2"),
                new WalkthroughGuide.Step
                {
                    title = "Wait for the engines",
                    body = "Both engines are spooling up. This takes a few seconds. Listen to the sound rising.",
                    hint = "Nothing to press.",
                    liveHint = () => Sys == null ? null
                        : "Engine 1: " + Sys.EngineStateOf(0) + "   Engine 2: " + Sys.EngineStateOf(1),
                    isDone = () => Sys != null && Sys.EngineStateOf(0) == EngineState.Running && Sys.EngineStateOf(1) == EngineState.Running,
                },
                new WalkthroughGuide.Step
                {
                    title = "Get ready to roll",
                    body = "Three last switches: APU OFF (no longer needed), BRAKE OFF (releases the parking brake) and the NWS button ON (lets you steer on the ground).",
                    hint = PressHint + " The arrow shows the next one.",
                    liveHint = () => "Next: " + NextReadyItem(),
                    target = () => Control(NextReadyControl()), beaconHeight = 0.12f, beaconSize = 0.07f,
                    isDone = () => Sys != null && Sys.Get(SwitchFunction.APU) == 0 && Sys.Get(SwitchFunction.ParkingBrake) == 0
                                   && Sys.Get(SwitchFunction.NoseWheelSteering) == 1,
                },
                new WalkthroughGuide.Step
                {
                    title = "Ready to taxi",
                    body = "The jet is ready. Grab the throttle with your LEFT hand (hold the GRIP button, or tap it once to keep hold) and push it gently forward to start rolling.",
                    hint = "The walkthrough ends when the jet starts moving. Enjoy the flight!",
                    target = () => Control("ThrottleControl"), beaconHeight = 0.1f, beaconSize = 0.12f,
                    isDone = () => Flight != null && Flight.State.groundSpeed > 1f,
                },
            });
        }

        WalkthroughGuide.Step EngineStep(int index, string label, string guard, string sw, string title) => new WalkthroughGuide.Step
        {
            title = title,
            body = "First lift the red cover over the " + label + " switch, then flip the switch on. Covers stop important switches being hit by accident.",
            hint = PressHint,
            liveHint = () => GuardOpen(guard) ? "Cover open. Now flip " + label + " on." : "Lift the red cover first.",
            target = () => Control(GuardOpen(guard) ? sw : guard), beaconHeight = 0.12f, beaconSize = 0.07f,
            isDone = () => Sys != null && (Sys.EngineStateOf(index) == EngineState.Starting || Sys.EngineStateOf(index) == EngineState.Running),
        };

        // ---------------- Helpers ----------------

        AircraftSystems Sys { get { Bind(); return systems; } }
        FlightModel Flight { get { Bind(); return systems != null ? systems.GetComponent<FlightModel>() : null; } }

        void Bind()
        {
            if (systems != null) return;
            var rig = FindFirstObjectByType<CockpitPilotRig>();
            if (rig == null) return;
            jet = rig.transform;
            systems = rig.GetComponent<AircraftSystems>();
        }

        Transform Control(string name)
        {
            Bind();
            if (jet == null || string.IsNullOrEmpty(name)) return null;
            foreach (var t in jet.GetComponentsInChildren<Transform>(true))
                if (t.name == name)
                {
                    var poke = t.GetComponent<CockpitPokeControl>();
                    if (poke != null && poke.pressPoint != null) return poke.pressPoint;
                    var grab = t.GetComponent<CockpitGrabControl>();
                    if (grab != null && grab.grabPoint != null) return grab.grabPoint;
                    return t;
                }
            return null;
        }

        bool GuardOpen(string name)
        {
            var t = Control(name);
            var g = t != null ? t.GetComponentInParent<CockpitGuard>() : null;
            return g != null && g.IsOpen;
        }

        string NextReadyControl()
        {
            if (Sys == null) return null;
            if (Sys.Get(SwitchFunction.APU) == 1) return "SW_APU";
            if (Sys.Get(SwitchFunction.ParkingBrake) == 1) return "SW_BrakeLock";
            if (Sys.Get(SwitchFunction.NoseWheelSteering) == 0) return "BTN_NWS";
            return null;
        }

        string NextReadyItem()
        {
            switch (NextReadyControl())
            {
                case "SW_APU": return "APU switch OFF";
                case "SW_BrakeLock": return "BRAKE switch OFF";
                case "BTN_NWS": return "press the NWS button";
                default: return "done";
            }
        }

        bool Recentered()
        {
            if (calibration == null) calibration = FindFirstObjectByType<SeatCalibration>();
            if (calibration != null && recenterAtStart < 0) { recenterAtStart = calibration.RecenterCount; seatedTime = Time.time; }
            if (calibration != null && calibration.RecenterCount > recenterAtStart) return true;
            // Already lined up (within 6 cm of the pilot's eye) for 3 s: no need to force a button press.
            var eye = Control("PilotEye");
            var cam = Camera.main;
            return eye != null && cam != null && Time.time - seatedTime > 3f
                   && Vector3.Distance(cam.transform.position, eye.position) < 0.06f;
        }

        bool PlaceInCockpit(Transform panel)
        {
            if (!BoardingPad.IsSeated) return false;
            Bind();
            var eye = Control("PilotEye");
            if (jet == null || eye == null) return false;
            Vector3 pos = jet.TransformPoint(panelLocalPosition);
            Quaternion rot = Quaternion.LookRotation(pos - eye.position, jet.up); // face the pilot's eye
            var p = panel.GetComponent<WalkthroughPanel>();
            p.PlaceAt(pos, rot, panelScale);
            if (panel.parent != jet) panel.SetParent(jet, true); // ride with the jet once it moves
            return true;
        }
    }
}
