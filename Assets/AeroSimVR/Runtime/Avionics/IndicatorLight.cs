using AeroSimVR.Flight;
using UnityEngine;

namespace AeroSimVR.Avionics
{
    /// <summary>
    /// Cockpit status lamp next to a switch (IND_* meshes from build_cockpit_v5.py). Swaps between shared unlit
    /// materials (cheap on Quest, SRP-batcher friendly) when the system state changes: green = on / down and locked,
    /// amber = starting, in transit or caution (canopy open, brake lock, wings folded). All lamps need battery power.
    /// </summary>
    [RequireComponent(typeof(Renderer))]
    public sealed class IndicatorLight : MonoBehaviour
    {
        public enum Source { Battery, Apu, Engine1, Engine2, HudPower, MfdPower, Canopy, ParkingBrake, NoseWheelSteering, WingFold, GearNose, GearLeft, GearRight, WeaponBay }
        public enum Lamp { Off, Green, Amber }

        public AircraftSystems systems;
        public Source source;
        public Material offMaterial, greenMaterial, amberMaterial;

        public Lamp Current { get; private set; } = (Lamp)(-1);
        Renderer rend;

        void Awake() => rend = GetComponent<Renderer>();
        void OnEnable() => Refresh();
        void LateUpdate() => Refresh();

        public void Refresh()
        {
            if (rend == null) rend = GetComponent<Renderer>();
            var lamp = Evaluate(systems, source);
            if (lamp == Current) return;
            Current = lamp;
            var m = lamp == Lamp.Green ? greenMaterial : lamp == Lamp.Amber ? amberMaterial : offMaterial;
            if (m != null && rend != null) rend.sharedMaterial = m;
        }

        /// <summary>Lamp state for a source. Pure function of the systems state (tests call it directly).</summary>
        public static Lamp Evaluate(AircraftSystems s, Source source)
        {
            if (s == null || !s.BatteryOn) return Lamp.Off;
            switch (source)
            {
                case Source.Battery: return Lamp.Green;
                case Source.WeaponBay: return s.Get(SwitchFunction.WeaponBay) == 1 ? Lamp.Amber : Lamp.Off;
                case Source.Apu:
                    return s.Apu == ApuState.Running ? Lamp.Green : s.Apu == ApuState.Off ? Lamp.Off : Lamp.Amber;
                case Source.Engine1:
                case Source.Engine2:
                {
                    var e = s.EngineStateOf(source == Source.Engine1 ? 0 : 1);
                    return e == EngineState.Running ? Lamp.Green : e == EngineState.Starting ? Lamp.Amber : Lamp.Off;
                }
                case Source.HudPower: return s.HudPowered ? Lamp.Green : Lamp.Off;
                case Source.MfdPower: return s.MfdPowered ? Lamp.Green : Lamp.Off;
                case Source.Canopy: return s.Get(SwitchFunction.Canopy) == 1 ? Lamp.Amber : Lamp.Off;
                case Source.ParkingBrake: return s.Get(SwitchFunction.ParkingBrake) == 1 ? Lamp.Amber : Lamp.Off;
                case Source.NoseWheelSteering: return s.Get(SwitchFunction.NoseWheelSteering) == 1 ? Lamp.Green : Lamp.Off;
                case Source.WingFold: return s.WingsFolded ? Lamp.Amber : Lamp.Off;
                default:   // gear: green when down and locked, amber in transit, off when up
                    return s.GearDownAndLocked ? Lamp.Green : s.GearPosition > 0f ? Lamp.Amber : Lamp.Off;
            }
        }
    }
}
