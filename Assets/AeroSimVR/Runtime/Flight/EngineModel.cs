using System;
using UnityEngine;

namespace AeroSimVR.Flight
{
    public enum EngineState { Off, Starting, Running, ShuttingDown, Failed }

    /// <summary>
    /// First-order turbofan spool model with explicit start/stop states. Plain C# so it can be unit tested and
    /// stepped by the fixed physics loop. Thrust = max × spool × density ratio × Mach lapse (× afterburner).
    /// </summary>
    [Serializable]
    public sealed class EngineModel
    {
        public string name = "Engine";
        public Transform nozzle;          // thrust point; thrust acts along nozzle.forward
        public EngineState State { get; private set; } = EngineState.Off;
        /// <summary>Normalised core speed 0..1 (idle ≈ idleSpool).</summary>
        public float Spool { get; private set; }
        public float ThrustNewtons { get; private set; }
        public bool Afterburner { get; private set; }
        /// <summary>1 = healthy, 0 = wrecked (battle damage): scales thrust, limits core speed, no afterburner below 0.4.</summary>
        public float Condition { get; set; } = 1f;
        /// <summary>The nozzle has been torn off: dry thrust only.</summary>
        public bool NozzleLost { get; set; }

        const float StartSeconds = 6f;
        float startTimer;

        public void SetRunning(float idleSpool) { State = EngineState.Running; Spool = idleSpool; }
        public void SetOff() { State = EngineState.Off; Spool = 0; ThrustNewtons = 0; }

        /// <summary>Cockpit RPM (N2-style) for a core spool: 0..60 % through the start, 60 % at idle, 100 % at full power.</summary>
        public static float DisplayRpmPercent(float spool, float idleSpool) =>
            spool <= idleSpool ? 60f * spool / Mathf.Max(idleSpool, 1e-3f) : 60f + 40f * (spool - idleSpool) / Mathf.Max(1f - idleSpool, 1e-3f);

        public void RequestStart() { if (State == EngineState.Off || State == EngineState.ShuttingDown) { State = EngineState.Starting; startTimer = 0; } }
        public void RequestShutdown() { if (State == EngineState.Running || State == EngineState.Starting) State = EngineState.ShuttingDown; }
        public void Fail() { State = EngineState.Failed; }

        /// <summary>Advances the engine. Returns thrust in newtons.</summary>
        public float Step(float dt, float throttle, float maxThrust, float density, float mach,
                          float idleSpool, float spoolUp, float spoolDown, float abFactor, float abThreshold, float thrustAtMachOne)
        {
            throttle = Mathf.Clamp01(throttle);
            float target;
            switch (State)
            {
                case EngineState.Starting:
                    startTimer += dt;
                    target = idleSpool;
                    if (startTimer >= StartSeconds && Spool >= idleSpool * 0.95f) State = EngineState.Running;
                    break;
                case EngineState.Running:
                    target = Mathf.Lerp(idleSpool, 1f, Mathf.Clamp01(throttle / abThreshold)) * Mathf.Lerp(0.7f, 1f, Condition);
                    break;
                default: // Off, ShuttingDown, Failed: windmill down
                    target = 0f;
                    if (State == EngineState.ShuttingDown && Spool < 0.01f) State = EngineState.Off;
                    break;
            }
            float tau = target > Spool ? spoolUp : spoolDown;
            if (State == EngineState.Starting) tau = StartSeconds / 3f;
            Spool += (target - Spool) * (1f - Mathf.Exp(-dt / Mathf.Max(tau, 0.01f)));

            Afterburner = State == EngineState.Running && throttle > abThreshold && Spool > 0.95f * Mathf.Lerp(0.7f, 1f, Condition) && Condition > 0.4f && !NozzleLost;   // a damaged core spins slower but still lights
            float producing = State == EngineState.Running ? Mathf.InverseLerp(idleSpool * 0.5f, 1f, Spool) : 0f;
            float lapse = Mathf.Lerp(1f, thrustAtMachOne, Mathf.Clamp(mach, 0f, 1.6f));
            float ab = Afterburner ? Mathf.Lerp(1f, abFactor, Mathf.InverseLerp(abThreshold, 1f, throttle)) : 1f;
            ThrustNewtons = maxThrust * producing * (density / Atmosphere.SeaLevelDensity) * lapse * ab * Mathf.Lerp(0.4f, 1f, Condition);
            return ThrustNewtons;
        }
    }
}
