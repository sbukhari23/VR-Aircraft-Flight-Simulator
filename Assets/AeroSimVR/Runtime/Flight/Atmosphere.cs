using UnityEngine;

namespace AeroSimVR.Flight
{
    /// <summary>International Standard Atmosphere (troposphere, 0–11 km), SI units.</summary>
    public static class Atmosphere
    {
        public const float SeaLevelDensity = 1.225f;      // kg/m^3
        public const float SeaLevelTemperature = 288.15f; // K
        public const float LapseRate = 0.0065f;           // K/m
        public const float Gravity = 9.80665f;

        public static float Temperature(float altitude) =>
            SeaLevelTemperature - LapseRate * Mathf.Clamp(altitude, -500f, 11000f);

        public static float Density(float altitude)
        {
            float ratio = Temperature(altitude) / SeaLevelTemperature;
            return SeaLevelDensity * Mathf.Pow(ratio, 4.2559f);
        }

        /// <summary>Speed of sound, m/s.</summary>
        public static float SpeedOfSound(float altitude) => Mathf.Sqrt(1.4f * 287.05f * Temperature(altitude));
    }
}
