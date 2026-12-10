using AeroSimVR.Flight;
using UnityEngine;

namespace AeroSimVR.Avionics
{
    /// <summary>
    /// Round-dial needle (engine / APU RPM, standby airspeed and altimeter). The needle mesh's origin is the dial
    /// centre and it points at the dial's zero at rest; it sweeps about <see cref="axis"/> (aircraft space, the dial
    /// normal) by <c>value / fullScale × sweepDegrees</c>, with a little lag like a real movement.
    /// </summary>
    public sealed class GaugeNeedle : MonoBehaviour
    {
        public enum Source { Engine1Rpm, Engine2Rpm, ApuRpm, AirspeedKnots, AltitudeFeet }

        public Source source;
        public Transform needle;
        public Transform aircraftFrame;
        public FlightModel flight;
        public AircraftSystems systems;
        [Tooltip("Dial normal in aircraft space; sign chosen so positive sweep is clockwise to the pilot.")]
        public Vector3 axis = Vector3.back;
        [Tooltip("Value at full sweep (RPM %, knots, or feet per needle revolution for the altimeter).")]
        public float fullScale = 110f;
        public float sweepDegrees = 300f;
        [Min(0f)] public float lagSeconds = 0.25f;

        public float Shown { get; private set; }
        Quaternion restRot; bool hasRest;

        Transform Frame => aircraftFrame != null ? aircraftFrame : transform.root;

        public float Value()
        {
            switch (source)
            {
                case Source.Engine1Rpm: return EngineRpm(0);
                case Source.Engine2Rpm: return EngineRpm(1);
                case Source.ApuRpm: return systems != null ? systems.ApuSpool * 100f : 0f;
                case Source.AirspeedKnots: return flight != null ? flight.State.airspeed * 1.94384f : 0f;
                case Source.AltitudeFeet: return flight != null ? flight.State.altitude * 3.28084f : 0f;
                default: return 0f;
            }
        }

        float EngineRpm(int i) => flight != null && i < flight.engines.Length
            ? AeroSimVR.Flight.EngineModel.DisplayRpmPercent(flight.engines[i].Spool, flight.config != null ? flight.config.idleSpool : 0.12f) : 0f;

        void LateUpdate() => Sync(Time.deltaTime);

        /// <summary>Updates the needle; dt &lt;= 0 snaps to the current value.</summary>
        public void Sync(float dt)
        {
            if (needle == null) return;
            if (!hasRest) { restRot = Quaternion.Inverse(Frame.rotation) * needle.rotation; hasRest = true; }
            float v = Value();
            Shown = dt <= 0f || lagSeconds <= 0f ? v : Mathf.Lerp(Shown, v, 1f - Mathf.Exp(-dt / lagSeconds));
            // The altimeter wraps (one revolution per fullScale feet); the others stop at the end of the scale.
            float frac = source == Source.AltitudeFeet ? Mathf.Repeat(Shown, fullScale) / fullScale : Mathf.Clamp01(Shown / fullScale);
            needle.rotation = Frame.rotation * Quaternion.AngleAxis(frac * sweepDegrees, axis) * restRot;
        }
    }
}
