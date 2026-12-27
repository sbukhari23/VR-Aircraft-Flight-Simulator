using UnityEngine;

namespace AeroSimVR.World
{
    /// <summary>How dark it is, for everything that glows or needs light: 0 = day, 1 = night. Set
    /// <see cref="Night"/> from the scene that knows the time of day.</summary>
    public static class DayNight
    {
        static float night;
        public static float Night { get => night; set => night = Mathf.Clamp01(value); }
        public static bool IsNight => night > 0.5f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => night = 0f;
    }
}
