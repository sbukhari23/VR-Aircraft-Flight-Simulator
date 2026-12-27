using AeroSimVR.Flight;
using UnityEngine;
using UnityEngine.Audio;

namespace AeroSimVR.Audio
{
    /// <summary>
    /// Warning layer: stall horn (FlightModel.State.stallWarning), master caution while any part is damaged
    /// (AircraftDamage.AnyDamage), and a one-shot crash impact (AircraftDamage.Crashed). Warnings play from the
    /// upfront panel next to the HUD warning cue. Reads only; no edits to flight code.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WarningAudio : MonoBehaviour
    {
        [Header("Clips")]
        public AudioClip stallLoop;
        public AudioClip masterCautionLoop;
        public AudioClip crashImpact;

        [Header("Mix")]
        public AudioMixerGroup output;
        [Range(0, 1)] public float stallVolume = 0.4f;
        [Range(0, 1)] public float cautionVolume = 0.28f;
        [Range(0, 1)] public float crashVolume = 0.8f;
        [Tooltip("Stall horn needs the warning for this long before sounding (avoids chirps on gusts).")]
        public float stallDelay = 0.2f;
        [Tooltip("Ignore warnings for this long after start, while the aircraft settles.")]
        public float startupMute = 1f;

        [Header("Placement")]
        [Tooltip("Child transform the warnings play from; falls back to warningLocal.")]
        public string warningAnchorName = "HUD_Warning";
        public Vector3 warningLocal = new Vector3(0f, 0.85f, 4.8f);

        FlightModel flight;
        AircraftDamage damage;
        AudioSource stall, caution, crash;
        [Tooltip("The caution tone stops after this long; it comes back when more gets damaged.")]
        public float cautionSeconds = 4f;
        float stallTimer, startTime, cautionUntil, lastHealth = 1f;
        bool crashed;

        void Awake()
        {
            flight = GetComponent<FlightModel>();
            damage = GetComponent<AircraftDamage>();
            if (flight == null) { Debug.LogWarning("[AeroSim] WarningAudio needs a FlightModel on the same object."); enabled = false; return; }

            Vector3 pos = warningLocal;
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name == warningAnchorName) { pos = transform.InverseTransformPoint(t.position); break; }

            stall = MakeSource("Audio_Warn_Stall", pos, stallLoop, true, 1f);
            caution = MakeSource("Audio_Warn_Caution", pos + new Vector3(0.08f, 0f, 0f), masterCautionLoop, true, 1f);
            crash = MakeSource("Audio_Warn_Crash", Vector3.zero, null, false, 0.4f); // mostly non-directional
        }

        AudioSource MakeSource(string name, Vector3 local, AudioClip clip, bool loop, float blend)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = local;
            var s = go.AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = loop;
            s.playOnAwake = false;
            s.spatialBlend = blend;
            s.spatialize = blend > 0.5f;
            s.dopplerLevel = 0f;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.minDistance = 0.5f;
            s.maxDistance = 50f;
            s.outputAudioMixerGroup = output;
            return s;
        }

        void OnEnable() { startTime = Time.time; crashed = false; }

        void Update()
        {
            if (Time.time - startTime < startupMute) return;

            // Crash: one-shot, then silence the warnings.
            bool isCrashed = damage != null && damage.Crashed;
            if (isCrashed && !crashed)
            {
                crashed = true;
                if (crashImpact != null) crash.PlayOneShot(crashImpact, crashVolume);
            }
            if (crashed) { Set(stall, false, 0f); Set(caution, false, 0f); return; }

            // Stall horn (short delay to filter momentary flags).
            stallTimer = flight.State.stallWarning ? stallTimer + Time.deltaTime : 0f;
            Set(stall, stallTimer >= stallDelay, stallVolume * CabinAcoustics.Helmet);

            // Master caution for a few seconds whenever something gets damaged.
            float health = 0f; if (damage != null) foreach (var p in damage.parts) if (p != null) health += p.Separated ? -1f : p.Health;
            if (health < lastHealth - 0.05f) cautionUntil = Time.time + cautionSeconds;
            lastHealth = health;
            Set(caution, Time.time < cautionUntil && damage.AnyDamage, cautionVolume * CabinAcoustics.Helmet);
        }

        static void Set(AudioSource s, bool on, float volume)
        {
            if (s == null || s.clip == null) return;
            if (on) { s.volume = volume; if (!s.isPlaying) s.Play(); }
            else if (s.isPlaying) s.Stop();
        }
    }
}
