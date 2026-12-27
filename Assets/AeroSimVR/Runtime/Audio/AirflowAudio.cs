using AeroSimVR.Flight;
using UnityEngine;
using UnityEngine.Audio;

namespace AeroSimVR.Audio
{
    /// <summary>
    /// Airflow layer: wind over the canopy. Volume and pitch rise with true airspeed (FlightModel.State.airspeed),
    /// louder with the speed brake out or the canopy open. Reads only; no edits to flight code.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AirflowAudio : MonoBehaviour
    {
        public AudioClip airflowLoop;
        public AudioMixerGroup output;

        [Header("Airspeed mapping (m/s)")]
        [Tooltip("Below this the airflow is silent.")]
        public float silentBelow = 12f;
        [Tooltip("At this airspeed the airflow reaches full volume and pitch.")]
        public float fullAt = 250f;
        [Range(0, 1)] public float maxVolume = 0.75f;
        public Vector2 pitchRange = new Vector2(0.7f, 1.45f);

        [Header("Extras")]
        [Tooltip("Added volume (fraction of max) with the speed brake fully out.")]
        [Range(0, 1)] public float speedBrakeBoost = 0.25f;
        [Tooltip("Volume multiplier while the canopy is open.")]
        public float canopyOpenMultiplier = 1.8f;
        public float smoothing = 0.25f;

        [Header("Placement (aircraft local space; above and in front of the pilot's head)")]
        public Vector3 sourceLocal = new Vector3(0f, 1.25f, 4.5f);

        FlightModel flight;
        AircraftSystems systems;
        AudioSource source;

        void Awake()
        {
            flight = GetComponent<FlightModel>();
            systems = GetComponent<AircraftSystems>();
            if (flight == null) { Debug.LogWarning("[AeroSim] AirflowAudio needs a FlightModel on the same object."); enabled = false; return; }

            var go = new GameObject("Audio_Airflow");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = sourceLocal;
            source = go.AddComponent<AudioSource>();
            source.clip = airflowLoop;
            source.loop = true;
            source.playOnAwake = false;
            source.volume = 0f;
            source.spatialBlend = 1f;
            source.spatialize = true;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.minDistance = 1f;
            source.maxDistance = 200f;
            source.outputAudioMixerGroup = output;
            CabinAcoustics.Muffle(source);
        }

        void Update()
        {
            if (source == null || source.clip == null) return;
            float speed = flight.State.airspeed;
            float t = Mathf.Clamp01(Mathf.InverseLerp(silentBelow, fullAt, speed));
            float curve = t * t * (3f - 2f * t);                 // ease in/out

            float volume = curve * maxVolume;
            volume += flight.SpeedBrakePosition * speedBrakeBoost * maxVolume * Mathf.Clamp01(speed / 60f);
            if (systems != null && systems.CabinOpen) volume *= canopyOpenMultiplier;
            volume = Mathf.Clamp01(volume) * CabinAcoustics.Outside;
            float pitch = Mathf.Lerp(pitchRange.x, pitchRange.y, curve);

            float k = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(smoothing, 0.01f));
            source.volume = Mathf.Lerp(source.volume, volume, k);
            source.pitch = Mathf.Lerp(source.pitch, pitch, k);

            if (source.volume > 0.002f) { if (!source.isPlaying) source.Play(); }
            else if (source.isPlaying && volume <= 0f) source.Stop();
        }
    }
}
