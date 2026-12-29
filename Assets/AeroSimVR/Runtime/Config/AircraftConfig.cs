using UnityEngine;

namespace AeroSimVR.Config
{
    /// <summary>
    /// Data-driven aircraft definition. Geometry-bound aerodynamic surfaces live on the prefab (AeroSurface);
    /// whole-aircraft parameters live here so a second aircraft can reuse every component with different data.
    /// All values are provisional AeroSim tuning inputs (SI units), not validated real-aircraft data.
    /// </summary>
    [CreateAssetMenu(menuName = "AeroSim VR/Aircraft Configuration")]
    public sealed class AircraftConfig : ScriptableObject
    {
        public string aircraftId;
        public string displayName;
        [TextArea] public string developmentNotes;
        public bool designConfirmed;
        public GameObject visualPrefab;
        [Min(1)] public int engineCount = 2;
        [Min(1)] public float massKg = 15000;
        [Min(0.1f)] public float wingAreaSquareMetres = 46;
        [Min(0)] public float maxThrustPerEngineNewtons = 50000;
        public Vector3 centreOfMassMetres;

        [Header("Mass properties (Unity axes: x pitch, y yaw, z roll)")]
        [Tooltip("Principal moments of inertia in kg m^2 about the aircraft's X (pitch), Y (yaw) and Z (roll) axes.")]
        public Vector3 inertiaKgM2 = new(205000, 230000, 31000);

        [Header("Engines")]
        [Tooltip("Thrust multiplier when the throttle is in the afterburner zone.")]
        [Min(1)] public float afterburnerThrustFactor = 1.6f;
        [Tooltip("Throttle position above which afterburner thrust is available.")]
        [Range(0.5f, 1)] public float afterburnerThreshold = 0.92f;
        [Tooltip("Spool-up time constant, seconds (first-order).")]
        [Min(0.05f)] public float spoolUpSeconds = 2.2f;
        [Tooltip("Spool-down time constant, seconds.")]
        [Min(0.05f)] public float spoolDownSeconds = 1.6f;
        [Range(0, 0.5f)] public float idleSpool = 0.12f;
        [Tooltip("Thrust fraction remaining at Mach 1 relative to static (simple linear lapse).")]
        [Range(0.2f, 1.5f)] public float thrustAtMachOne = 0.85f;

        [Tooltip("Pitch thrust vectoring: nozzle deflection at full pitch command, degrees. 0 = fixed nozzles.")]
        [Range(0, 30)] public float thrustVectorDegrees = 0f;
        [Tooltip("Nozzle deflection rate, degrees per second.")]
        [Min(1)] public float thrustVectorRate = 60f;
        [Tooltip("Differential nozzle deflection at full roll command, degrees (added to the pitch deflection). 0 = both nozzles move together.")]
        [Range(0, 20)] public float thrustVectorRollDegrees = 0f;

        [Header("Fuel")]
        [Tooltip("Internal fuel at the start, kg (part of massKg). 0 = fuel is not modelled.")]
        [Min(0)] public float fuelKg = 0f;
        [Tooltip("Fuel burned per newton of thrust and second, kg: without / with afterburner.")]
        public Vector2 fuelPerNewtonSecond = new(2.3e-5f, 5.0e-5f);

        [Header("Post-stall manoeuvring (thrust-vectoring aircraft only)")]
        [Tooltip("Angle of attack the FCS allows with the stick on its aft stop, degrees. 0 or below aoaLimitDegrees = no post-stall mode: " +
                 "the aircraft stays at its normal limit.")]
        [Min(0)] public float postStallAoaDegrees = 0f;
        [Tooltip("Stick position where the limit starts to open from the normal to the post-stall value.")]
        [Range(0.5f, 0.99f)] public float postStallStick = 0.85f;
        [Tooltip("Rotation rate about the flight path at full stick or pedal in post-stall flight, deg/s.")]
        [Min(1)] public float postStallRotationRate = 50f;
        [Tooltip("Roll and yaw control moment left in post-stall flight, N m per Pa of dynamic pressure (x roll, y yaw): rudders and " +
                 "differential tail in the wing's wake, lumped into one term.")]
        public Vector2 postStallMomentPerPa = new(35f, 110f);

        [Header("Automatic configuration")]
        [Tooltip("No flap lever: the flaps follow the landing gear handle.")]
        public bool automaticFlaps = false;

        [Header("Flight control system (original rate-command design)")]
        [Tooltip("Assisted: stick commands body rates with feedback. Direct: stick commands surface deflection.")]
        public bool assistedControl = true;
        [Tooltip("Pitch rate commanded at full stick, deg/s.")]
        [Min(1)] public float maxPitchRateDegPerSec = 22;
        [Tooltip("Roll rate commanded at full stick, deg/s.")]
        [Min(1)] public float maxRollRateDegPerSec = 160;
        public float pitchRateKp = 0.06f;
        public float pitchRateKi = 0.12f;
        public float rollRateKp = 0.012f;
        [Tooltip("Yaw-rate damping, normalised rudder per deg/s.")]
        public float yawDamping = 0.03f;
        [Tooltip("Rudder per degree of sideslip: steers the nose back into the wind at high angle of attack. 0 = off.")]
        [Min(0)] public float sideslipFeedback = 0f;
        [Tooltip("Dynamic pressure (Pa) above which control deflection is progressively reduced.")]
        [Min(100)] public float controlFadeDynamicPressure = 25000;
        [Tooltip("Angle-of-attack limiter onset, degrees. 0 disables.")]
        [Min(0)] public float aoaLimitDegrees = 22;
        [Tooltip("Negative angle-of-attack limit, degrees (positive number). Forward stick fades out before it. 0 disables.")]
        [Min(0)] public float negativeAoaLimitDegrees = 12;
        [Tooltip("Stick command fades to zero over this many degrees before either AoA limit.")]
        [Min(0.5f)] public float aoaFadeDegrees = 4;
        [Tooltip("Hands-off flight-path hold: with the stick neutral the FCS holds the flight-path angle (1 g, like a " +
                 "fly-by-wire jet) instead of the attitude, so flaps, gear or speed changes do not make it climb or sink. " +
                 "Pitch-rate command per degree of flight-path error (deg/s per deg); 0 = attitude hold.")]
        [Min(0)] public float pathHoldGain = 0.8f;
        [Tooltip("Stick (incl. trim) below this counts as hands-off for the flight-path hold.")]
        [Range(0, 0.3f)] public float pathHoldStickThreshold = 0.05f;
        [Header("Approach (flaps-down) mode — AoA command")]
        [Tooltip("Flap setting at and above which the FCS switches to approach mode: the stick commands angle of attack " +
                 "around approachAoaDegrees instead of pitch rate, so thrust sets climb/descent (no floating up at idle). " +
                 "0 disables the mode.")]
        [Range(0, 1)] public float approachModeFlaps = 0.25f;
        [Tooltip("Hands-off (trimmed) angle of attack in approach mode, degrees (on-speed AoA).")]
        [Range(2, 15)] public float approachAoaDegrees = 8.1f;
        [Tooltip("Pitch trim ±1 moves the approach-mode trimmed AoA by this many degrees.")]
        [Range(0, 10)] public float approachTrimAoaRange = 4f;
        [Tooltip("Approach mode: commanded pitch rate per degree of AoA error (deg/s per deg).")]
        [Range(0.2f, 5)] public float approachAoaGain = 2f;
        [Tooltip("Flap limit speed (m/s, true airspeed). Above it the flaps blow back (retract automatically) and come " +
                 "back as the jet slows, so flaps selected at high speed cannot zoom it upward. 125 m/s ≈ 243 kt.")]
        [Min(0)] public float flapLimitSpeed = 125f;
        [Tooltip("Speed band above flapLimitSpeed over which the flaps go from fully extended to fully retracted (m/s).")]
        [Min(1)] public float flapBlowbackRange = 15f;
        [Tooltip("Time for the flaps to travel from up to full (s). 0 = instant.")]
        [Min(0)] public float flapTravelSeconds = 4f;
        [Tooltip("Load factor the assisted FCS will command at full aft stick (g). The pitch-rate command is capped at " +
                 "(limit - cos(pitch)cos(bank)) g / V, plus load-factor feedback above the limit.")]
        [Min(1)] public float fcsGLimit = 7.5f;
        [Tooltip("Negative load factor the assisted FCS will command at full forward stick (g, positive number).")]
        [Min(0.5f)] public float fcsNegativeGLimit = 3f;
        [Tooltip("Normalised pitch command removed per g above the FCS limit.")]
        [Min(0)] public float gLimiterGain = 0.15f;

        [Header("Drag")]
        [Tooltip("Peak transonic wave-drag area (m^2, = reference area x delta CD) reached just above Mach 1.")]
        [Min(0)] public float transonicDragAreaM2 = 1.4f;
        [Tooltip("Drag area (Cd x A, m²) of the fully open speed brake, applied at the centre of mass.")]
        [Min(0)] public float speedBrakeDragAreaM2 = 2.2f;
        [Tooltip("Seconds for the speed brake to travel fully in or out.")]
        [Min(0)] public float speedBrakeTravelSeconds = 1.5f;
        [Tooltip("Dynamic pressure (Pa) up to which the speed brake opens fully; above it the air pushes it back and its force stays the same. 0 = never.")]
        [Min(0)] public float speedBrakeHoldPressure = 11000f;
        [Tooltip("Lift (Cl x A, m²) that the open speed brake and the spoilers take away on the ground, so that the weight comes on the wheels.")]
        [Min(0)] public float groundSpoilerAreaM2 = 14f;

        [Header("Ground")]
        [Min(0)] public float maxBrakeTorqueNm = 9000;
        [Tooltip("Slip of a braked wheel at which the anti-skid starts to let go. 0 = no anti-skid.")]
        [Min(0)] public float antiSkidSlip = 0.35f;
        [Tooltip("Bank (degrees) up to which the flight control levels the wings by itself below levelWingsSpeed while stick and pedals are centred. 0 = off.")]
        [Min(0)] public float levelWingsBank = 12f;
        [Min(0)] public float levelWingsSpeed = 140f;
        [Min(0)] public float noseWheelMaxSteerDegrees = 40;
        [Tooltip("Ground speed (m/s) at which nose-wheel steering authority reaches zero.")]
        [Min(1)] public float noseWheelSteerFadeSpeed = 30;

        [Header("Structure")]
        [Tooltip("Positive load-factor limit (g) before structural damage accrues.")]
        [Min(1)] public float positiveGLimit = 7.5f;
        [Tooltip("Negative load-factor limit (g, positive number).")]
        [Min(0.5f)] public float negativeGLimit = 3f;
    }
}
