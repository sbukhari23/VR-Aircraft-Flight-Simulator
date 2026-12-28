using UnityEngine;

namespace AeroSimVR.World
{
    /// <summary>How dark it is, for everything that glows or needs light: 0 = day, 1 = night. Set by the weather controller;
    /// a project with its own sky can set <see cref="Night"/> itself.</summary>
    public static class DayNight
    {
        static float night;
        public static float Night { get => night; set => night = Mathf.Clamp01(value); }
        public static bool IsNight => night > 0.5f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => night = 0f;
    }
}
