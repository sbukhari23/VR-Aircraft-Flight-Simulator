using AeroSimVR.Config;
using UnityEngine;

namespace AeroSimVR.Flight
{
    /// <summary>
    /// Force-based aircraft dynamics (original AeroSim design). Each fixed step:
    /// commands → flight control system → actuators (ControlSurfaceRig) → per-surface aerodynamics + engine thrust
    /// + wheel ground forces on one Rigidbody → published AircraftState. Positions are never set directly.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class FlightModel : MonoBehaviour
    {
        public AircraftConfig config;
        public AircraftCommandBuffer commands;
        public ControlSurfaceRig rig;
        public AeroSurface[] surfaces = System.Array.Empty<AeroSurface>();
        public EngineModel[] engines = System.Array.Empty<EngineModel>();
        public WheelCollider noseWheel;
        public WheelCollider[] mainWheels = System.Array.Empty<WheelCollider>();
        [Tooltip("Spawn with engines at idle (true) or cold (false, use engine start requests).")]
        public bool startEnginesRunning = true;
        [Tooltip("World height of sea level, metres.")]
        public float seaLevelY;

        public AircraftState State => state;
        public Rigidbody Body { get; private set; }

        AircraftState state;
        int[] surfaceControlIndex = System.Array.Empty<int>();
        Vector3 lastVelocity;
        float pitchIntegral;
        bool initialised;

        void Awake() => Initialise();
        void FixedUpdate() { velocityBefore = Body != null ? Body.linearVelocity : Vector3.zero; Step(Time.fixedDeltaTime); }

        Vector3 velocityBefore;
        /// <summary>The velocity that belongs to the picture: between two physics steps, like the interpolated jet. Symbols drawn from the
        /// plain velocity move in steps of 50 a second.</summary>
        public Vector3 ShownVelocity => Body == null ? Vector3.zero : !Application.isPlaying ? Body.linearVelocity :
            Vector3.Lerp(velocityBefore, Body.linearVelocity, (Time.time - Time.fixedTime) / Time.fixedDeltaTime);

        public void Initialise()
        {
            var systems = GetComponent<AircraftSystems>();
            if (systems != null) systems.Initialise();   // decides cold vs hot start before engines are set up
            Body = GetComponent<Rigidbody>();
            if (config != null)
            {
                Body.mass = config.massKg;
                Body.automaticCenterOfMass = false;
                Body.centerOfMass = config.centreOfMassMetres;
                Body.automaticInertiaTensor = false;
                Body.inertiaTensor = config.inertiaKgM2;
                Body.inertiaTensorRotation = Quaternion.identity;
            }
            Body.linearDamping = 0f;
            Body.angularDamping = 0.05f;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            if (rig != null) { rig.externallyDriven = true; rig.CaptureRestPose(); }
            surfaceControlIndex = new int[surfaces.Length];
            for (int i = 0; i < surfaces.Length; i++)
                surfaceControlIndex[i] = rig != null && surfaces[i] != null && !string.IsNullOrEmpty(surfaces[i].controlLabel)
                    ? rig.IndexOf(surfaces[i].controlLabel) : -1;
            foreach (var e in engines)
                if (startEnginesRunning) e.SetRunning(config != null ? config.idleSpool : 0.12f); else e.SetOff();
            state.structureHealth = 1f;
            FuelKg = config != null ? config.fuelKg : 0f; aoaLimit = liftSlope = 0f;
            lastVelocity = Body.linearVelocity;
            initialised = true;
        }

        /// <summary>Advances the simulation by dt. Called from FixedUpdate, or directly by tests with Physics.Simulate.</summary>
        public void Step(float dt)
        {
            if (!initialised) Initialise();
            if (dt <= 0f || config == null) return;
            var c = commands;
            float altitude = transform.position.y - seaLevelY;
            float density = Atmosphere.Density(altitude);
            Vector3 velocity = Body.linearVelocity;
            float airspeed = velocity.magnitude;
            Vector3 localVel = transform.InverseTransformDirection(velocity);
            float alphaDeg = airspeed > 1f ? Mathf.Atan2(-localVel.y, localVel.z) * Mathf.Rad2Deg : 0f;
            float betaDeg = airspeed > 1f ? Mathf.Asin(Mathf.Clamp(localVel.x / airspeed, -1f, 1f)) * Mathf.Rad2Deg : 0f;
            float q = 0.5f * density * airspeed * airspeed;
            Vector3 w = transform.InverseTransformDirection(Body.angularVelocity) * Mathf.Rad2Deg;
            float pitchRateUp = -w.x, rollRateRight = -w.z, yawRateRight = w.y;
            bool onGround = AnyWheelGrounded();
            // Flap blow-back (2026-12-10): above the flap limit speed the flaps retract automatically and return as the
            // jet slows, so flaps selected fast cannot zoom it upward.
            float flapFactor = config.flapLimitSpeed > 0f ? Mathf.Clamp01(1f - (airspeed - config.flapLimitSpeed) / config.flapBlowbackRange) : 1f;
            float flapTarget = (c != null ? c.flaps : 0f) * flapFactor;
            // Flaps travel over flapTravelSeconds (they used to snap out in under a second, faster than the FCS could
            // trim the extra lift away, so the jet ballooned).
            EffectiveFlaps = config.flapTravelSeconds > 0f ? Mathf.MoveTowards(EffectiveFlaps, flapTarget, dt / config.flapTravelSeconds) : flapTarget;

            // Flight control system.
            float pitchCmd = c != null ? c.pitch : 0f, rollCmd = c != null ? c.roll : 0f, yawCmd = c != null ? c.yaw : 0f;
            float trim = c != null ? c.pitchTrim : 0f;
            float pitchOut, rollOut, yawOut;
            // Post-stall mode (thrust-vectoring aircraft only): the last part of the aft stick travel opens the AoA limit from
            // the normal to the post-stall value. Without a post-stall limit in the config this is exactly the normal limiter.
            bool agile = config.postStallAoaDegrees > config.aoaLimitDegrees && config.assistedControl && !DirectLaw && VectoringAvailable;
            float wantedLimit = agile ? Mathf.Lerp(config.aoaLimitDegrees, config.postStallAoaDegrees, Mathf.InverseLerp(config.postStallStick, 1f, pitchCmd)) : config.aoaLimitDegrees;
            aoaLimit = aoaLimit <= 0f ? wantedLimit : Mathf.MoveTowards(aoaLimit, wantedLimit, 45f * dt);
            // The angle that gives the G limit at this speed, from the lift the wing makes right now. A jet that may go to 60 degrees must
            // not take them at 300 m/s: with full stick and pedal it pulled 12.9 g (2026-12-28).
            float gAoa = 180f;
            if (agile && !onGround && q > 3000f)
            {
                if (alphaDeg > 3f && state.loadFactor > 1.2f) liftSlope = Mathf.Lerp(liftSlope <= 0f ? state.loadFactor / (alphaDeg * q) : liftSlope, state.loadFactor / (alphaDeg * q), 1f - Mathf.Exp(-dt / 0.12f));
                if (liftSlope > 0f) gAoa = Mathf.Max(3f, (config.fcsGLimit + 1f) / (liftSlope * q));      // the fade below takes the last G off again
            }
            float pullLimit = Mathf.Min(aoaLimit, gAoa), pullFade = Mathf.Min(config.aoaFadeDegrees, pullLimit * 0.18f);
            float highAlpha = agile && !onGround && airspeed > 15f ? Mathf.InverseLerp(24f, 36f, alphaDeg) : 0f;
            PostStall = highAlpha > 0.5f;
            if (config.assistedControl && !DirectLaw && !onGround && airspeed > (agile ? 12f : 25f))
            {
                // G-limited pitch-rate command: full stick asks for the rate that holds the FCS load-factor limit at
                // this speed and attitude (q = (n - cos(theta)cos(phi)) g / V), never more than maxPitchRate.
                float stick = pitchCmd + trim * 0.3f;
                float gravityNormal = Mathf.Cos(state.pitchDegrees * Mathf.Deg2Rad) * Mathf.Cos(state.rollDegrees * Mathf.Deg2Rad);
                float v = Mathf.Max(airspeed, 30f);
                float upRate = Mathf.Min(config.maxPitchRateDegPerSec, Mathf.Max(2f, (config.fcsGLimit - gravityNormal) * Atmosphere.Gravity / v * Mathf.Rad2Deg));
                float downRate = Mathf.Min(config.maxPitchRateDegPerSec, Mathf.Max(2f, (config.fcsNegativeGLimit + gravityNormal) * Atmosphere.Gravity / v * Mathf.Rad2Deg));
                float cmdRate = stick * (stick >= 0f ? upRate : downRate);
                float gammaDeg = Mathf.Asin(Mathf.Clamp(velocity.y / Mathf.Max(airspeed, 1f), -1f, 1f)) * Mathf.Rad2Deg;
                float bankDeg = state.rollDegrees;
                // Flight-path turn rate: the pitch rate that keeps the current AoA (used by approach mode and the limiter).
                float aoaHoldRate = Mathf.Clamp((state.loadFactor - gravityNormal) * Atmosphere.Gravity / v * Mathf.Rad2Deg, -downRate, upRate);
                ApproachMode = config.approachModeFlaps > 0f && EffectiveFlaps >= config.approachModeFlaps;
                if (ApproachMode)
                {
                    // Approach (flaps half/full) mode, 2026-12-10: the stick commands angle of attack around the trimmed
                    // on-speed AoA, like a carrier jet's powered-approach FCS. Thrust then sets climb or descent, so at idle
                    // the jet glides down at a steady speed instead of floating up (user: "full flaps on no thrust starts
                    // going up completely"), and a small steady stick deflection no longer pitches the nose up forever.
                    float trimAoa = config.approachAoaDegrees + trim * config.approachTrimAoaRange;
                    // Never ask for more AoA hands-off than gives 1 g on this path (lift ~ AoA): above approach speed the
                    // jet then flies level instead of zooming up, and the trimmed AoA takes over as it slows.
                    float aoa1g = alphaDeg * gravityNormal / Mathf.Max(state.loadFactor, 0.3f);
                    float baseAoa = Mathf.Min(trimAoa, Mathf.Max(aoa1g, 0f));
                    float targetAoa = pitchCmd >= 0f ? Mathf.Lerp(baseAoa, aoaLimit, pitchCmd)
                                                     : Mathf.Lerp(baseAoa, -config.negativeAoaLimitDegrees, -pitchCmd);
                    cmdRate = Mathf.Clamp(aoaHoldRate + (targetAoa - alphaDeg) * config.approachAoaGain, -downRate, upRate);
                    stick = pitchCmd;
                    pathHold = false;
                }
                // Hands-off flight-path hold (2026-11-25f, flaps up): rate-command alone holds the *attitude*, so extra lift
                // made the jet climb steadily. With the stick neutral the FCS holds the flight-path angle captured once the
                // pitch rate has settled; scaled by cos(bank), off past 60°.
                else if (agile && alphaDeg > 16f && stick < 0.3f)
                {
                    // Let go of the stick after a post-stall pull: the nose comes down to flying angles at once instead of
                    // the path hold keeping it parked behind the drag curve.
                    pathHold = false;
                    cmdRate = Mathf.Min(cmdRate, -Mathf.Clamp((alphaDeg - 12f) * 2f, 0f, 42f) * Mathf.InverseLerp(0.3f, 0.05f, stick));
                }
                else if (config.pathHoldGain > 0f && Mathf.Abs(stick) < config.pathHoldStickThreshold && Mathf.Abs(bankDeg) < 60f)
                {
                    if (!pathHold && Mathf.Abs(pitchRateUp) < 3f) { pathHold = true; gammaHold = gammaDeg; }
                    if (pathHold)
                        cmdRate += Mathf.Clamp((gammaHold - gammaDeg) * config.pathHoldGain, -4f, 4f) * Mathf.Cos(bankDeg * Mathf.Deg2Rad);
                }
                else pathHold = false;
                // AoA command limiting (both signs). Over the last few degrees before a limit the commanded rate blends
                // toward the rate that HOLDS the current AoA — the flight-path turn rate (n - cos(theta)cos(phi)) g / V —
                // rather than toward zero: a zero-rate command at high AoA actively drops the nose and made full pulls
                // porpoise (2026-11-25b). Without the negative side a full push at low speed drove AoA past the wing's
                // negative stall and the jet departed into an uncommanded roll.
                float holdRate = Mathf.Clamp((state.loadFactor - gravityNormal) * Atmosphere.Gravity / v * Mathf.Rad2Deg, -downRate, upRate);
                // Anticipation: judge the limit on the AoA ~0.3 s ahead (pitch rate in excess of the flight-path rate
                // raises AoA), so an abrupt full pull at low speed is caught before it overshoots the limit.
                float alphaAhead = alphaDeg + (pitchRateUp - holdRate) * 0.3f;
                if (stick > 0f && config.aoaLimitDegrees > 0f)
                {
                    float room = Mathf.Clamp01((pullLimit - Mathf.Max(alphaDeg, alphaAhead)) / pullFade);
                    if (room < 1f) { cmdRate = Mathf.Lerp(Mathf.Min(holdRate, cmdRate), cmdRate, room); pitchIntegral = Mathf.Min(pitchIntegral, 0f); }
                }
                else if (stick < 0f && config.negativeAoaLimitDegrees > 0f)
                {
                    float room = Mathf.Clamp01((Mathf.Min(alphaDeg, alphaAhead) + config.negativeAoaLimitDegrees) / config.aoaFadeDegrees);
                    if (room < 1f) { cmdRate = Mathf.Lerp(Mathf.Max(holdRate, cmdRate), cmdRate, room); pitchIntegral = Mathf.Max(pitchIntegral, 0f); }
                }
                float pitchErr = cmdRate - pitchRateUp;
                pitchIntegral = Mathf.Clamp(pitchIntegral + pitchErr * dt, -8f, 8f);
                pitchOut = config.pitchRateKp * pitchErr + config.pitchRateKi * pitchIntegral;
                // Take-off and landing with the stick in the middle: the last few degrees of bank come out by themselves (2026-12-29).
                float level = config.levelWingsBank > 0f && airspeed < config.levelWingsSpeed && Mathf.Abs(rollCmd) < 0.01f && Mathf.Abs(yawCmd) < 0.01f && highAlpha <= 0f && Mathf.Abs(state.rollDegrees) < config.levelWingsBank
                    ? -Mathf.Clamp(state.rollDegrees * 0.5f, -4f, 4f) : 0f;
                rollOut = config.rollRateKp * (rollCmd * config.maxRollRateDegPerSec + level - rollRateRight);
                yawOut = yawCmd - config.yawDamping * yawRateRight;
                if (config.sideslipFeedback > 0f && airspeed > 40f) yawOut += config.sideslipFeedback * betaDeg * (1f - Mathf.Abs(yawCmd));
                if (highAlpha > 0f)
                {
                    // Post-stall: stick and pedals turn the aircraft about its flight path, not its long axis (a body-axis roll
                    // at 60 degrees of AoA would swap angle of attack for sideslip). p = w cos(a), r = w sin(a).
                    float turn = Mathf.Clamp(rollCmd + yawCmd, -1f, 1f) * Mathf.Lerp(config.maxRollRateDegPerSec * 0.5f, config.postStallRotationRate, Mathf.InverseLerp(24f, 50f, alphaDeg));
                    float a = alphaDeg * Mathf.Deg2Rad, pErr = turn * Mathf.Cos(a) - rollRateRight, rErr = turn * Mathf.Sin(a) - yawRateRight;
                    rollOut = Mathf.Lerp(rollOut, config.rollRateKp * 1.5f * pErr, highAlpha);
                    yawOut = Mathf.Lerp(yawOut, 0.05f * rErr + 0.06f * betaDeg, highAlpha);
                    float qc = Mathf.Min(q, 7000f) + 900f;          // the jet exhaust keeps some control at zero airspeed
                    float roll = Mathf.Clamp(pErr * 0.03f, -1f, 1f), yaw = Mathf.Clamp(rErr * 0.045f + betaDeg * 0.09f, -1f, 1f);
                    Body.AddRelativeTorque(new Vector3(0f, yaw * config.postStallMomentPerPa.y, -roll * config.postStallMomentPerPa.x) * (qc * highAlpha));
                }
                // Load-factor limiter (feedback on the measured g, also catches gusts and rate overshoot).
                float n = state.loadFactor;
                if (n > config.fcsGLimit) pitchOut -= (n - config.fcsGLimit) * config.gLimiterGain;
                else if (n < -config.fcsNegativeGLimit) pitchOut += (-config.fcsNegativeGLimit - n) * config.gLimiterGain;
                GLimiting = n > config.fcsGLimit - 0.3f || n < -config.fcsNegativeGLimit + 0.3f;
            }
            else
            {
                pathHold = false;
                ApproachMode = false;
                pitchIntegral = Mathf.MoveTowards(pitchIntegral, 0f, 4f * dt);
                pitchOut = pitchCmd + trim * 0.3f;
                rollOut = rollCmd;
                yawOut = yawCmd;
                GLimiting = false;
            }
            if (config.aoaLimitDegrees > 0f && !onGround && !DirectLaw && alphaDeg > aoaLimit)
                pitchOut -= (alphaDeg - aoaLimit) * (agile ? 0.06f : 0.12f);
            if (config.negativeAoaLimitDegrees > 0f && !onGround && airspeed > 25f && alphaDeg < -config.negativeAoaLimitDegrees)
                pitchOut += (-config.negativeAoaLimitDegrees - alphaDeg) * 0.12f;
            float fade = q > config.controlFadeDynamicPressure ? Mathf.Sqrt(config.controlFadeDynamicPressure / q) : 1f;

            if (rig != null)
            {
                rig.pitch = Mathf.Clamp(pitchOut * fade, -1f, 1f);
                rig.roll = Mathf.Clamp(rollOut * fade, -1f, 1f);
                rig.yaw = Mathf.Clamp(yawOut * fade, -1f, 1f);
                rig.flaps = EffectiveFlaps;
                rig.speedBrake = SpeedBrakePosition;
                rig.canopyOpen = c != null && c.canopyOpen ? 1f : 0f;
                rig.Apply(dt);
            }

            // Aerodynamics.
            bool anyStall = false;
            for (int i = 0; i < surfaces.Length; i++)
            {
                var s = surfaces[i];
                if (s == null || !s.isActiveAndEnabled) continue;
                float ctrl = rig != null && surfaceControlIndex[i] >= 0 ? rig.CurrentAngleDegrees(surfaceControlIndex[i]) * Mathf.Deg2Rad : 0f;
                Body.AddForceAtPosition(s.ComputeForce(Body, density, ctrl, out bool stalled), s.transform.position);
                anyStall |= stalled && s.areaSquareMetres > 5f;
            }

            // Speed brake (2026-12-10c): drag at the centre of mass, so it slows the jet without a pitch change.
            float sbTarget = c != null ? Mathf.Clamp01(c.speedBrake) : 0f;
            SpeedBrakePosition = config.speedBrakeTravelSeconds > 0f
                ? Mathf.MoveTowards(SpeedBrakePosition, sbTarget, dt / config.speedBrakeTravelSeconds) : sbTarget;
            if (airspeed > 1f && SpeedBrakePosition > 0f && config.speedBrakeDragAreaM2 > 0f)
            {
                float held = config.speedBrakeHoldPressure > 0f ? Mathf.Min(q, config.speedBrakeHoldPressure) : q;
                Body.AddForceAtPosition(-velocity / airspeed * held * config.speedBrakeDragAreaM2 * SpeedBrakePosition, Body.worldCenterOfMass);
                if (onGround) Body.AddForceAtPosition(-transform.up * held * config.groundSpoilerAreaM2 * SpeedBrakePosition, Body.worldCenterOfMass);
            }

            // Transonic wave drag (body-level): rises from Mach 0.85 to a peak just above Mach 1, eases off above.
            float mach = airspeed / Atmosphere.SpeedOfSound(altitude);
            if (airspeed > 1f && config.transonicDragAreaM2 > 0f)
                Body.AddForce(-velocity / airspeed * q * config.transonicDragAreaM2 * WaveDragFraction(mach));

            // Engines. Thrust vectoring follows the same (faded) pitch command as the stabilators, airborne only.
            if (config.thrustVectorDegrees > 0f)
            {
                bool live = rig != null && !onGround && !DirectLaw;
                NozzleDegrees = Mathf.MoveTowards(NozzleDegrees, live ? rig.pitch * config.thrustVectorDegrees : 0f, config.thrustVectorRate * dt);
                // Differential deflection rolls the aircraft; the engines sit close together, so it only matters at low speed.
                NozzleRollDegrees = Mathf.MoveTowards(NozzleRollDegrees, live ? rig.roll * config.thrustVectorRollDegrees * Mathf.Clamp01(1.4f - q / 9000f) : 0f, config.thrustVectorRate * dt);
                MoveNozzles();
            }
            float totalThrust = 0f, burn = 0f; bool ab = false;
            for (int i = 0; i < engines.Length; i++)
            {
                var e = engines[i];
                float throttle = c == null ? 0f : (engines.Length > 1 && i == 1 ? c.throttleRight : c.throttleLeft);
                if (config.fuelKg > 0f && FuelKg <= 0f && e.State == EngineState.Running) e.RequestShutdown();   // flamed out
                float thrust = e.Step(dt, throttle, config.maxThrustPerEngineNewtons, density, mach, config.idleSpool,
                    config.spoolUpSeconds, config.spoolDownSeconds, config.afterburnerThrustFactor, config.afterburnerThreshold, config.thrustAtMachOne);
                Transform t = e.nozzle != null ? e.nozzle : transform;
                // Nose-up command: the thrust line tilts down at the tail (and the nozzle flaps point up).
                Vector3 dir = config.thrustVectorDegrees > 0f ? Quaternion.AngleAxis(NozzleAngle(i), transform.right) * t.forward : t.forward;
                Body.AddForceAtPosition(dir * thrust, t.position);
                totalThrust += thrust; ab |= e.Afterburner;
                burn += thrust * (e.Afterburner ? config.fuelPerNewtonSecond.y : config.fuelPerNewtonSecond.x) + (e.State == EngineState.Running ? 0.12f : 0f);
            }
            BurnFuel(burn * dt, dt);

            // Ground.
            float brake = c == null ? 0f : Mathf.Max(c.brake, c.parkingBrake ? 1f : 0f);
            foreach (var wc in mainWheels)
            {
                if (wc == null) continue;
                float hold = 1f;      // anti-skid: a locked wheel slides with half the grip
                if (config.antiSkidSlip > 0f && brake > 0f && airspeed > 6f && wc.GetGroundHit(out var tyre)) hold = Mathf.Clamp(1f - (Mathf.Abs(tyre.forwardSlip) - config.antiSkidSlip) * 5f, 0.05f, 1f);
                wc.brakeTorque = brake * config.maxBrakeTorqueNm * hold;
                wc.motorTorque = 1e-4f; // keeps free-rolling wheels awake
            }
            if (noseWheel != null)
            {
                float groundSpeed = Vector3.ProjectOnPlane(velocity, Vector3.up).magnitude;
                float steerFade = Mathf.Clamp01(1f - groundSpeed / config.noseWheelSteerFadeSpeed);
                bool nws = c == null || c.nwsEngaged;
                noseWheel.steerAngle = nws ? yawCmd * config.noseWheelMaxSteerDegrees * steerFade : 0f;
                noseWheel.motorTorque = 1e-4f;
                noseWheel.brakeTorque = 0f;
            }

            // Published state.
            Vector3 accel = (velocity - lastVelocity) / dt;
            lastVelocity = velocity;
            float g = Vector3.Dot(accel - Physics.gravity, transform.up) / Atmosphere.Gravity;
            state.time += dt;
            state.airspeed = airspeed;
            state.groundSpeed = Vector3.ProjectOnPlane(velocity, Vector3.up).magnitude;
            state.altitude = altitude;
            state.verticalSpeed = velocity.y;
            state.angleOfAttack = alphaDeg;
            state.sideslip = betaDeg;
            state.loadFactor = Mathf.Lerp(state.loadFactor, g, 0.3f);
            state.mach = mach;
            Vector3 fwd = transform.forward;
            state.headingDegrees = (Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg + 360f) % 360f;
            state.pitchDegrees = Mathf.Asin(Mathf.Clamp(fwd.y, -1f, 1f)) * Mathf.Rad2Deg;
            state.rollDegrees = -Vector3.SignedAngle(Vector3.ProjectOnPlane(Vector3.up, fwd), transform.up, fwd);
            state.throttle = c != null ? c.Throttle : 0f;
            state.thrustNewtons = totalThrust;
            state.flaps = EffectiveFlaps;
            state.speedBrake = SpeedBrakePosition;
            state.onGround = onGround;
            state.afterburner = ab;
            state.stallWarning = !onGround && airspeed > 20f && (agile ? alphaDeg > config.postStallAoaDegrees + 4f || (alphaDeg > 20f && airspeed < 45f && velocity.y < -25f) : anyStall || alphaDeg > config.aoaLimitDegrees * 0.9f);
            state.bodyRatesDegPerSec = new Vector3(pitchRateUp, yawRateRight, rollRateRight);
            if (damage == null) damage = GetComponent<AircraftDamage>();
            if (damage != null) state.structureHealth = damage.WeakestAttachedHealth();   // one source of truth with the parts
            else if (!onGround && (state.loadFactor > config.positiveGLimit || state.loadFactor < -config.negativeGLimit))
            {
                float excess = state.loadFactor > 0 ? state.loadFactor - config.positiveGLimit : -config.negativeGLimit - state.loadFactor;
                state.structureHealth = Mathf.Max(0f, state.structureHealth - excess * 0.04f * dt);
            }
            RecordFlightEvents(dt);
        }

        AircraftDamage damage;

        [Tooltip("Nozzle meshes that swing with thrust vectoring (optional).")]
        public Transform[] nozzleVisuals = System.Array.Empty<Transform>();
        Quaternion[] nozzleRest;
        float aoaLimit, liftSlope;
        /// <summary>Angle-of-attack limit in force now (opens on the aft stop in post-stall-capable aircraft).</summary>
        public float AoaLimit => aoaLimit;
        /// <summary>True while the aircraft flies beyond the stall under thrust-vector control.</summary>
        public bool PostStall { get; private set; }
        /// <summary>Flight computer lost: stick to surfaces directly, no limiters, no vectoring.</summary>
        public bool DirectLaw { get; set; }
        bool VectoringAvailable { get { foreach (var e in engines) if (e.State == EngineState.Running && e.Condition > 0.3f) return true; return false; } }

        /// <summary>Fuel left, kg (0 when the config does not model fuel).</summary>
        public float FuelKg { get; set; }
        /// <summary>Fuel escaping through holed tanks, kg/s (battle damage).</summary>
        public float FuelLeak { get; set; }
        /// <summary>Fuel flow of the engines, kg/s.</summary>
        public float FuelFlow { get; private set; }

        void BurnFuel(float engineKg, float dt)
        {
            FuelFlow = dt > 0f ? engineKg / dt : 0f;
            if (config.fuelKg <= 0f || FuelKg <= 0f) return;
            float used = Mathf.Min(FuelKg, engineKg + FuelLeak * dt);
            FuelKg -= used;
            Body.mass = Mathf.Max(1000f, Body.mass - used);
        }

        /// <summary>Differential part of the thrust-vector angle, degrees (+ = roll right).</summary>
        public float NozzleRollDegrees { get; private set; }
        /// <summary>Deflection of nozzle i (0 left, 1 right).</summary>
        public float NozzleAngle(int i) => Mathf.Clamp(NozzleDegrees + (i == 1 ? NozzleRollDegrees : -NozzleRollDegrees), -config.thrustVectorDegrees, config.thrustVectorDegrees);
        /// <summary>Thrust-vector angle, degrees (+ = nose-up command).</summary>
        public float NozzleDegrees { get; private set; }

        void MoveNozzles()
        {
            if (nozzleVisuals.Length == 0) return;
            if (nozzleRest == null || nozzleRest.Length != nozzleVisuals.Length)
            {
                nozzleRest = new Quaternion[nozzleVisuals.Length];
                for (int i = 0; i < nozzleRest.Length; i++)
                    if (nozzleVisuals[i] != null) nozzleRest[i] = Quaternion.Inverse(transform.rotation) * nozzleVisuals[i].rotation;
            }
            for (int i = 0; i < nozzleVisuals.Length; i++)
                if (nozzleVisuals[i] != null && nozzleVisuals[i].IsChildOf(transform)) nozzleVisuals[i].rotation = transform.rotation * Quaternion.AngleAxis(NozzleAngle(i), Vector3.right) * nozzleRest[i];
        }

        // ---- flight event recorder (device diagnosis: `adb logcat -s Unity | findstr "[AeroSim] Flight"`) ----
        readonly float[] speedHistory = new float[8];   // airspeed every 0.25 s over the last 2 s
        float historyTimer, lastHealthLogged = 1f, eventCooldown;

        void RecordFlightEvents(float dt)
        {
            eventCooldown -= dt;
            historyTimer += dt;
            if (historyTimer >= 0.25f)
            {
                historyTimer = 0f;
                System.Array.Copy(speedHistory, 1, speedHistory, 0, speedHistory.Length - 1);
                speedHistory[speedHistory.Length - 1] = state.airspeed;
                float drop = speedHistory[0] - state.airspeed;          // over the last ~2 s
                if (drop > 60f && speedHistory[0] > 0f && eventCooldown <= 0f) { LogEvent("SPEED LOSS " + drop.ToString("0") + " m/s in 2 s"); eventCooldown = 3f; }
            }
            if (state.structureHealth < lastHealthLogged - 0.05f) { lastHealthLogged = state.structureHealth; LogEvent("DAMAGE"); }
            // 2026-11-25d: the jet "stopped to 0 speed in level flight, then moved again" on the headset but not in the
            // editor (3 min level-flight run: no drop). A trace every 2 s plus pause/focus/hitch lines catch it on device.
            if (!Application.isPlaying) return;
            traceTimer += dt;
            if (traceTimer >= 2f)
            {
                traceTimer = 0f;
                LogEvent($"TRACE gear={(GetComponent<AircraftSystems>() is { } sys ? sys.GearPosition : -1f):0.0} owner={commands?.StickOwner}/{commands?.ThrottleOwner} " +
                         $"ts={Time.timeScale:0.00} kin={Body.isKinematic} sleep={Body.IsSleeping()}");
            }
        }

        float traceTimer;
        AircraftSystems systemsRef;
        bool pathHold;
        float gammaHold;

        /// <summary>True while the hands-off flight-path hold is engaged.</summary>

        /// <summary>True while the FCS is in approach (flaps-down, AoA-command) mode.</summary>
        public bool ApproachMode { get; private set; }

        /// <summary>Flap deflection actually set (0..1): the selected flaps, blown back above the flap limit speed.</summary>
        public float EffectiveFlaps { get; private set; }
        /// <summary>Speed brake position 0 (in) … 1 (fully out).</summary>
        public float SpeedBrakePosition { get; private set; }

        void Update()
        {
            if (Application.isPlaying && Time.unscaledDeltaTime > 0.25f)
                Debug.Log($"[AeroSim] Flight HITCH frame {Time.unscaledDeltaTime:0.00}s V={state.airspeed:0} alt={state.altitude:0}");
        }

        void OnApplicationPause(bool paused) => Debug.Log($"[AeroSim] Flight APP {(paused ? "PAUSED" : "RESUMED")} V={state.airspeed:0} alt={state.altitude:0}");
        void OnApplicationFocus(bool focus) => Debug.Log($"[AeroSim] Flight APP FOCUS {(focus ? "GAINED" : "LOST")} V={state.airspeed:0} alt={state.altitude:0}");

        void LogEvent(string what)
        {
            var s = state;
            Debug.Log($"[AeroSim] Flight {what}: V={s.airspeed:0} alt={s.altitude:0} AoA={s.angleOfAttack:0.0} n={s.loadFactor:0.0} " +
                      $"pitch={s.pitchDegrees:0} roll={s.rollDegrees:0} thrust={s.thrustNewtons:0} health={s.structureHealth:0.00} " +
                      $"cmd(p={commands?.pitch:0.00} r={commands?.roll:0.00} y={commands?.yaw:0.00} thr={commands?.Throttle:0.00} brake={commands?.brake:0.00})");
        }

        void OnCollisionEnter(Collision c) =>
            Debug.Log($"[AeroSim] Flight COLLISION with {c.collider.name} ({c.collider.GetType().Name}) relV={c.relativeVelocity.magnitude:0} m/s at alt={state.altitude:0}");

        /// <summary>True while the assisted FCS is holding the aircraft at its load-factor limit.</summary>
        public bool GLimiting { get; private set; }

        /// <summary>0 below Mach 0.85, 1 at Mach 1.05, easing to 0.7 by Mach 1.4.</summary>
        public static float WaveDragFraction(float mach)
        {
            if (mach <= 0.85f) return 0f;
            if (mach <= 1.05f) { float t = (mach - 0.85f) / 0.2f; return t * t * (3f - 2f * t); }
            return Mathf.Lerp(1f, 0.7f, Mathf.Clamp01((mach - 1.05f) / 0.35f));
        }

        bool AnyWheelGrounded()
        {
            // An unlocked/retracted gear keeps its (enabled, zero-spring) WheelColliders; they do not count as ground.
            if (systemsRef == null) systemsRef = GetComponent<AircraftSystems>();
            if (systemsRef != null && !systemsRef.WheelsLoaded) return false;
            if (noseWheel != null && noseWheel.isGrounded) return true;
            foreach (var w in mainWheels) if (w != null && w.isGrounded) return true;
            return false;
        }
    }
}
