using System;
using UnityEngine;

namespace AeroSimVR.Flight
{
    /// <summary>Who currently provides the continuous stick/throttle commands.</summary>
    public enum CommandSource { None, Thumbstick, VirtualStick, VirtualThrottle, Keyboard, Script }

    /// <summary>
    /// Latest pilot commands, written by input components in the render loop and read by the flight model in the
    /// fixed step. Semantic signs: pitch +1 nose up, roll +1 right wing down, yaw +1 nose right.
    /// Discrete requests (flaps, gear, engine start) are counters so the physics step consumes each edge once.
    /// </summary>
    public sealed class AircraftCommandBuffer : MonoBehaviour
    {
        [Range(-1, 1)] public float pitch;
        [Range(-1, 1)] public float roll;
        [Range(-1, 1)] public float yaw;
        [Range(0, 1)] public float throttleLeft;
        [Range(0, 1)] public float throttleRight;
        [Range(0, 1)] public float brake;
        [Range(0, 1)] public float flaps;
        [Tooltip("Speed brake command, 0 = in, 1 = out (works in the air and on the ground).")]
        [Range(0, 1)] public float speedBrake;
        [Range(-1, 1)] public float pitchTrim;
        public bool canopyOpen;
        public bool parkingBrake;
        [Tooltip("Nose-wheel steering engaged (yaw command steers the nose wheel on the ground).")]
        public bool nwsEngaged = true;

        /// <summary>Set while a VR stick holds the axis lease; other sources must not overwrite pitch/roll.</summary>
        public CommandSource StickOwner { get; private set; } = CommandSource.None;
        public CommandSource ThrottleOwner { get; private set; } = CommandSource.None;
        public int EngineStartRequests { get; private set; }
        public int EngineStopRequests { get; private set; }

        public float Throttle { set { throttleLeft = throttleRight = Mathf.Clamp01(value); } get => 0.5f * (throttleLeft + throttleRight); }

        public bool TryAcquireStick(CommandSource source)
        {
            if (StickOwner != CommandSource.None && StickOwner != source) return false;
            StickOwner = source; return true;
        }
        public void ReleaseStick(CommandSource source) { if (StickOwner == source) StickOwner = CommandSource.None; }
        public bool TryAcquireThrottle(CommandSource source)
        {
            if (ThrottleOwner != CommandSource.None && ThrottleOwner != source) return false;
            ThrottleOwner = source; return true;
        }
        public void ReleaseThrottle(CommandSource source) { if (ThrottleOwner == source) ThrottleOwner = CommandSource.None; }

        public bool StickFree(CommandSource source) => StickOwner == CommandSource.None || StickOwner == source;
        public bool ThrottleFree(CommandSource source) => ThrottleOwner == CommandSource.None || ThrottleOwner == source;

        public void RequestEngineStart() => EngineStartRequests++;
        public void RequestEngineStop() => EngineStopRequests++;
    }

    /// <summary>Read-only flight data published each fixed step (SI units).</summary>
    [Serializable]
    public struct AircraftState
    {
        public float time;
        public float airspeed;          // m/s true airspeed
        public float groundSpeed;       // m/s
        public float altitude;          // m above sea level (world y)
        public float verticalSpeed;     // m/s
        public float angleOfAttack;     // deg
        public float sideslip;          // deg
        public float loadFactor;        // g (body up)
        public float mach;
        public float headingDegrees;
        public float pitchDegrees;
        public float rollDegrees;
        public float throttle;
        public float thrustNewtons;
        public float flaps;
        public float speedBrake;         // 0..1 actual position
        public bool onGround;
        public bool stallWarning;
        public bool afterburner;
        public float structureHealth;   // 0..1
        public Vector3 bodyRatesDegPerSec; // x pitch, y yaw, z roll
    }
}
