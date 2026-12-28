using UnityEngine;

namespace AeroSimVR.Audio
{
    /// <summary>
    /// How much of the outside world reaches the pilot's ears. The closed canopy and the helmet cut engines, wind, gun and
    /// explosions down and take their treble away; an open canopy lets most of it in; the outside camera hears everything.
    /// Own-cockpit sounds (switches, warnings, radio) are not affected.
    /// </summary>
    public static class CabinAcoustics
    {
        public const float ClosedLevel = 0.36f, OpenLevel = 0.75f, OutsideLevel = 0.85f;
        const float ClosedCutoff = 1500f, OpenCutoff = 12000f;

        /// <summary>Set by the outside camera.</summary>
        public static bool External;
        /// <summary>Volume factor for everything that sounds outside the cabin.</summary>
        public static float Outside { get; private set; } = 1f;
        public static float Cutoff { get; private set; } = 22000f;
        /// <summary>Factor for sounds that are only heard with the helmet on: warnings, tones, cabin hiss.</summary>
        public static float Helmet => External ? 0.25f : 1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Reset() { External = false; Outside = 1f; Cutoff = 22000f; }

        public static void Step(bool canopyOpen, float dt)
        {
            float level = External ? OutsideLevel : canopyOpen ? OpenLevel : ClosedLevel, cut = External ? 22000f : canopyOpen ? OpenCutoff : ClosedCutoff;
            float k = 1f - Mathf.Exp(-dt * 5f);
            Outside = Mathf.Lerp(Outside, level, k); Cutoff = Mathf.Exp(Mathf.Lerp(Mathf.Log(Cutoff), Mathf.Log(cut), k));
        }

        /// <summary>Gives an outside sound the canopy filter.</summary>
        public static void Muffle(AudioSource s) { if (s.GetComponent<MuffledSource>() == null) s.gameObject.AddComponent<MuffledSource>(); }
    }

    /// <summary>Low-pass filter that follows the cabin state.</summary>
    [RequireComponent(typeof(AudioSource)), DisallowMultipleComponent]
    public sealed class MuffledSource : MonoBehaviour
    {
        AudioLowPassFilter filter; AudioSource source;
        void Awake() { source = GetComponent<AudioSource>(); filter = gameObject.AddComponent<AudioLowPassFilter>(); filter.cutoffFrequency = CabinAcoustics.Cutoff; }
        void Update() { if (source.isPlaying) filter.cutoffFrequency = CabinAcoustics.Cutoff; }
    }
}
