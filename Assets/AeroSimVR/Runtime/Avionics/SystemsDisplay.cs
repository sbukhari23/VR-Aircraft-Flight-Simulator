using System.Text;
using AeroSimVR.Flight;
using TMPro;
using UnityEngine;

namespace AeroSimVR.Avionics
{
    /// <summary>
    /// Right MFD systems page: electrical, APU and engine status plus the cold-start checklist, with each step ticked
    /// from live system state. Blank when the battery is off.
    /// </summary>
    public sealed class SystemsDisplay : MonoBehaviour
    {
        public AircraftSystems systems;
        public FlightModel flight;
        public TMP_Text text;
        [Range(1, 30)] public float refreshHz = 8f;
        public string LastText { get; private set; } = "";
        readonly StringBuilder sb = new(512);
        float next;
        AircraftDamage damage;

        void Update()
        {
            if (text == null || Time.unscaledTime < next) return;
            next = Time.unscaledTime + 1f / refreshHz;
            string s = systems != null && systems.MfdPowered ? Format() : "";
            if (s != LastText) { text.text = LastText = s; }
        }

        static string Tick(bool done) => done ? "<color=#5dff7a>[x]</color>" : "[ ]";

        public string Format()
        {
            sb.Clear();
            var sys = systems;
            sb.Append("SYSTEMS\n");
            sb.Append("APU  ").Append(sys.Apu.ToString().ToUpperInvariant()).Append(' ').Append(Mathf.RoundToInt(sys.ApuSpool * 100f)).Append("%\n");
            for (int i = 0; i < 2; i++)
            {
                float rpm = flight != null && i < flight.engines.Length
                    ? EngineModel.DisplayRpmPercent(flight.engines[i].Spool, flight.config != null ? flight.config.idleSpool : 0.12f) : 0f;
                sb.Append("ENG ").Append(i + 1).Append(' ').Append(sys.EngineStateOf(i).ToString().ToUpperInvariant())
                  .Append(' ').Append(Mathf.RoundToInt(rpm)).Append("%\n");
            }
            sb.Append("GEN ").Append(sys.AcPower ? "ON" : "OFF").Append("   BLEED ").Append(sys.BleedAirAvailable ? "ON" : "OFF").Append('\n');
            sb.Append('\n').Append("START\n");
            bool e1 = sys.EngineStateOf(0) == EngineState.Running, e2 = sys.EngineStateOf(1) == EngineState.Running;
            sb.Append(Tick(sys.BatteryOn)).Append(" BATTERY ON\n");
            sb.Append(Tick(sys.HudPowered && sys.MfdPowered)).Append(" HUD / MFD ON\n");
            sb.Append(Tick(sys.ApuRunning || (e1 && e2))).Append(" APU ON (100%)\n");
            sb.Append(Tick(e1)).Append(" ENGINE 1 START\n");
            sb.Append(Tick(e2)).Append(" ENGINE 2 START\n");
            sb.Append(Tick(e1 && e2 && sys.Apu == ApuState.Off)).Append(" APU OFF\n");
            sb.Append(Tick(!sys.WingsFolded)).Append(" WINGS SPREAD\n");
            sb.Append(Tick(sys.Get(SwitchFunction.ParkingBrake) == 0)).Append(" BRAKE LOCK OFF\n");
            sb.Append(Tick(sys.Get(SwitchFunction.NoseWheelSteering) == 1)).Append(" NWS ON");
            // Structural damage (2026-12-10b): damaged, jammed and missing parts, shown only when there is any.
            if (damage == null && flight != null) damage = flight.GetComponent<AircraftDamage>();
            if (damage != null && damage.AnyDamage)
                sb.Append("\n\n<color=#ff5040>DAMAGE</color>\n").Append(damage.DamageSummary());
            return sb.ToString();
        }
    }
}
