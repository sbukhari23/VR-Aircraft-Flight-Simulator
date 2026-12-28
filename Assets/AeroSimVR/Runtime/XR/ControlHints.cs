using AeroSimVR.Combat;
using AeroSimVR.Flight;
using TMPro;
using UnityEngine;

namespace AeroSimVR.XR
{
    /// <summary>
    /// Small labels at the pilot's hands (2026-12-24): what the buttons do on the control just grabbed, and the name and
    /// position of the switch a free hand is about to press. Can be switched off in the briefing menu.
    /// </summary>
    public sealed class ControlHints : MonoBehaviour
    {
        const string Key = "AeroSim.ControlHints";
        public static bool Shown { get => PlayerPrefs.GetInt(Key, 1) == 1; set => PlayerPrefs.SetInt(Key, value ? 1 : 0); }

        [Tooltip("Text material that draws over the cockpit.")] public Material textMaterial;
        [Tooltip("Seconds the button list stays after a control is grabbed.")] [Min(1)] public float listSeconds = 7f;

        sealed class Side { public Hand hand; public TextMeshPro text; public ControlContext context; public float left; public bool ground, latched; }
        readonly Side[] sides = { new() { hand = Hand.Left }, new() { hand = Hand.Right } };
        FlightModel flight; AircraftSystems systems; WeaponSystem weapons; Mission.SessionControls session;

        void Start() { flight = GetComponent<FlightModel>(); systems = GetComponent<AircraftSystems>(); weapons = GetComponent<WeaponSystem>(); session = GetComponent<Mission.SessionControls>(); }

        void OnDisable() { foreach (var s in sides) if (s.text != null) s.text.gameObject.SetActive(false); }

        void LateUpdate()
        {
            var cam = OutsideView.Active || Mission.SessionControls.Paused ? null : Camera.main;
            foreach (var s in sides)
            {
                var hand = CockpitHand.Get(s.hand);
                string text = hand != null && cam != null ? Shown ? Text(s, hand, Time.deltaTime) : Prompt(s, hand) : null;
                if (s.text == null) { if (text == null) continue; s.text = Label(s.hand); }
                if (s.text.gameObject.activeSelf != (text != null)) s.text.gameObject.SetActive(text != null);
                if (text == null) continue;
                if (s.text.text != text) s.text.text = text;
                Vector3 at = s.context == ControlContext.Free ? hand.FingerTip + transform.up * 0.035f
                                                              : hand.Pose.position + transform.up * 0.075f + transform.right * (s.hand == Hand.Left ? 0.05f : -0.05f);
                s.text.transform.SetPositionAndRotation(at, Quaternion.LookRotation(at - cam.transform.position, transform.up));
                s.text.alpha = s.context == ControlContext.Free ? 1f : Mathf.Clamp01(s.left * 1.5f);
            }
        }

        string Text(Side s, CockpitHand hand, float dt)
        {
            bool ground = flight == null || flight.State.onGround;
            if (s.context != hand.Context || s.latched != hand.Latched || (s.ground != ground && hand.Context == ControlContext.Throttle)) { s.context = hand.Context; s.latched = hand.Latched; s.ground = ground; s.left = listSeconds; }
            s.left -= dt;
            if (hand.Context != ControlContext.Free)
            {
                string grip = hand.Latched ? "GRIP  let go" : "TAP GRIP  keep hold";
                if (hand.Latched && session != null && session.OfferClimbOut) { s.left = 1f; return grip; }      // the hand must be free to climb out
                return s.left > 0f ? Describe(hand.Context, s.hand, ground, weapons != null) + "\n" + grip : null;
            }
            var c = hand.Poking != null ? hand.Poking : hand.PokeTarget;
            return c != null ? Name(c, systems) : Prompt(s, hand);
        }

        /// <summary>Shown even with the button help off: there is no other sign that the pilot can get out now.</summary>
        string Prompt(Side s, CockpitHand hand)
        {
            if (hand.Context != ControlContext.Free || s.hand != Hand.Right || session == null || !session.OfferClimbOut) return null;
            s.context = ControlContext.Free;
            return "HOLD A  climb out\n" + (Mission.ServicePoint.Near(transform.position) ? "weapons, repairs and other jets here" : "weapons and other jets: park at a hangar");
        }

        /// <summary>The button list of a held control; the same mapping as <see cref="ContextControls"/>.</summary>
        public static string Describe(ControlContext context, Hand hand, bool ground, bool armed)
        {
            string a = hand == Hand.Left ? "X" : "A", b = hand == Hand.Left ? "Y" : "B";
            if (context == ControlContext.Stick)
                return (armed ? $"TRIGGER  fire\n{a}  next weapon, hold: A/A - A/G\n{b}  next target\n" : "") + "TWIST  rudder\nTHUMBSTICK  trim\nCLICK  trim to zero";
            if (context != ControlContext.Throttle) return "";
            return (ground ? $"TRIGGER  wheel brakes\n{a}  nose-wheel steering" : $"TRIGGER  speed brake\n{a}  flares + chaff") +
                   $"\n{b}  flaps\nCLICK  hold speed brake\nTHUMBSTICK  rudder";
        }

        /// <summary>"LANDING GEAR  DOWN" for a switch in reach.</summary>
        public static string Name(CockpitPokeControl c, AircraftSystems systems)
        {
            SwitchFunction f;
            switch (c)
            {
                case CockpitGuard: return "SAFETY COVER";
                case CockpitSessionButton b: return b.action == CockpitSessionButton.Action.Pause ? "PAUSE" : "OUTSIDE CAMERA";
                case MasterModeKey m: return m.mode == Combat.MasterMode.Air ? "AIR TO AIR" : "AIR TO GROUND";
                case CockpitRocker r: return r.vertical ? "SEAT  UP / DOWN" : "SEAT  FORWARD / BACK";
                case CockpitToggleSwitch t: f = t.function; break;
                case CockpitPushButton p: f = p.function; break;
                default: return "NEXT PAGE";      // a display: pressing it changes the page
            }
            int at = systems != null ? systems.Get(f) : 0; string onOff = at == 0 ? "OFF" : "ON";
            return f switch
            {
                SwitchFunction.Battery => "BATTERY  " + onOff, SwitchFunction.APU => "APU  " + onOff, SwitchFunction.Engine1 => "ENGINE 1  " + onOff, SwitchFunction.Engine2 => "ENGINE 2  " + onOff,
                SwitchFunction.Flaps => "FLAPS  " + (at == 0 ? "UP" : at == 1 ? "HALF" : "FULL"), SwitchFunction.Canopy => "CANOPY  " + (at == 0 ? "CLOSED" : "OPEN"),
                SwitchFunction.Gear => "LANDING GEAR  " + (at == 0 ? "UP" : "DOWN"), SwitchFunction.ParkingBrake => "PARKING BRAKE  " + onOff,
                SwitchFunction.NoseWheelSteering => "NOSE-WHEEL STEERING  " + onOff, SwitchFunction.HudPower => "HUD  " + onOff, SwitchFunction.MfdPower => "DISPLAYS  " + onOff,
                SwitchFunction.WingFold => "WING FOLD  " + (at == 0 ? "SPREAD" : "FOLDED"), SwitchFunction.SpeedBrake => "SPEED BRAKE  " + (at == 0 ? "IN" : "OUT"),
                SwitchFunction.WeaponBay => "WEAPON BAY  " + (at == 0 ? "SHUT" : "OPEN"), SwitchFunction.ExteriorLights => "OUTSIDE LIGHTS  " + onOff,
                SwitchFunction.LandingLight => "LANDING LIGHT  " + onOff + (at == 1 && !systems.WheelsLoaded ? "  (NEEDS GEAR DOWN)" : ""), SwitchFunction.CockpitLights => "COCKPIT LIGHTS  " + onOff, SwitchFunction.MasterArm => "MASTER ARM  " + (at == 0 ? "SAFE" : "ARMED"), _ => f.ToString().ToUpperInvariant(),
            };
        }

        TextMeshPro Label(Hand hand)
        {
            var g = new GameObject("Control Hint " + hand); g.transform.SetParent(transform, false);
            var t = g.AddComponent<TextMeshPro>(); var r = (RectTransform)g.transform; r.sizeDelta = new Vector2(0.24f, 0.10f); r.pivot = new Vector2(0.5f, 0f);
            if (textMaterial != null) t.fontSharedMaterial = textMaterial;
            t.fontSize = 0.115f; t.alignment = TextAlignmentOptions.Bottom; t.color = new Color(0.72f, 1f, 0.82f); t.textWrappingMode = TextWrappingModes.NoWrap; t.raycastTarget = false;
            return t;
        }
    }
}
