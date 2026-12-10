using System.Text;
using AeroSimVR.Flight;
using TMPro;
using UnityEngine;

namespace AeroSimVR.Avionics
{
    /// <summary>
    /// Simplified cockpit flight-data panel (world-space TMP, not a collimated HUD). Reads live AircraftState only;
    /// refreshes text at a fixed rate (default 15 Hz) to limit allocations on Quest.
    /// </summary>
    public sealed class FlightDataDisplay : MonoBehaviour
    {
        public FlightModel flight;
        public AircraftSystems systems;
        public TMP_Text text;
        [Range(1, 60)] public float refreshHz = 15f;

        public string LastText { get; private set; } = "";
        readonly StringBuilder sb = new(256);
        float next;

        void Update()
        {
            if (flight == null || text == null || Time.unscaledTime < next) return;
            next = Time.unscaledTime + 1f / refreshHz;
            string s = systems == null || systems.MfdPowered ? Format(flight.State) : "";
            if (s != LastText) text.text = LastText = s;
        }

        public string Format(AircraftState s)
        {
            sb.Clear();
            sb.Append("SPD ").Append(Mathf.RoundToInt(s.airspeed * 1.94384f)).Append(" KT   M ").Append(s.mach.ToString("0.00")).Append('\n');
            sb.Append("ALT ").Append(Mathf.RoundToInt(s.altitude * 3.28084f)).Append(" FT   VS ").Append(Mathf.RoundToInt(s.verticalSpeed * 196.85f)).Append(" FPM\n");
            sb.Append("HDG ").Append(Mathf.RoundToInt(s.headingDegrees).ToString("000"))
              .Append("   G ").Append(s.loadFactor.ToString("0.0")).Append("   AOA ").Append(s.angleOfAttack.ToString("0")).Append('\n');
            sb.Append("THR ").Append(Mathf.RoundToInt(s.throttle * 100f)).Append('%').Append(s.afterburner ? " AB" : "   ")
              .Append("  FLAP ").Append(s.flaps < 0.25f ? "UP" : s.flaps < 0.75f ? "HALF" : "FULL").Append('\n');
            if (s.stallWarning) sb.Append("<color=#ff5040>STALL</color>  ");
            if (s.structureHealth < 0.99f) sb.Append("<color=#ffb030>OVERSTRESS ").Append(Mathf.RoundToInt(s.structureHealth * 100f)).Append("%</color>  ");
            if (s.onGround) sb.Append("GND");
            return sb.ToString();
        }
    }
}
