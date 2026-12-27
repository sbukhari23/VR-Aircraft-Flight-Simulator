using AeroSimVR.Flight;
using UnityEngine;
using UnityEngine.Audio;

namespace AeroSimVR.Audio
{
    /// <summary>
    /// Cabin pressurization hiss: a quiet steady hiss from the air vents while bleed air is available
    /// (APU or an engine running) and the canopy is closed, swelling while the cabin pressure changes during
    /// climbs and descents. Silent with the canopy open. Reads only; no edits to flight code.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PressurizationAudio : MonoBehaviour
    {
        public AudioClip hissLoop;
        public AudioMixerGroup output;

        [Range(0, 1)] public float baseVolume = 0.05f;
        [Range(0, 1)] public float maxVolume = 0.16f;
        [Tooltip("Vertical speed (m/s) at which the hiss reaches max volume.")]
        public float fullAtVerticalSpeed = 60f;
        public Vector2 pitchRange = new Vector2(0.95f, 1.2f);
        public float smoothing = 0.6f;
        [Tooltip("Vent position (aircraft local), near the pilot's feet/sides.")]
        public Vector3 ventLocal = new Vector3(0f, 0.55f, 4.3f);

        FlightModel flight;
        AircraftSystems systems;
        AudioSource source;

        void Awake()
        {
            flight = GetComponent<FlightModel>();
            systems = GetComponent<AircraftSystems>();
            if (flight == null || systems == null) { Debug.LogWarning("[AeroSim] PressurizationAudio needs FlightModel and AircraftSystems."); enabled = false; return; }

            var go = new GameObject("Audio_Pressurization");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = ventLocal;
            source = go.AddComponent<AudioSource>();
            source.clip = hissLoop;
            source.loop = true;
            source.playOnAwake = false;
            source.volume = 0f;
            source.spatialBlend = 0.6f;
            source.spatialize = true;
            source.dopplerLevel = 0f;
            source.minDistance = 0.5f;
            source.maxDistance = 10f;
            source.outputAudioMixerGroup = output;
        }

        void Update()
        {
            if (source == null || source.clip == null) return;
            bool canopyClosed = systems.Get(SwitchFunction.Canopy) == 0;
            bool pressurized = systems.BleedAirAvailable && canopyClosed;

            float change = Mathf.Clamp01(Mathf.Abs(flight.State.verticalSpeed) / Mathf.Max(fullAtVerticalSpeed, 1f));
            float target = pressurized ? Mathf.Lerp(baseVolume, maxVolume, change) * CabinAcoustics.Helmet : 0f;
            float pitch = Mathf.Lerp(pitchRange.x, pitchRange.y, change);

            float k = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(smoothing, 0.01f));
            source.volume = Mathf.Lerp(source.volume, target, k);
            source.pitch = Mathf.Lerp(source.pitch, pitch, k);

            if (source.volume > 0.002f) { if (!source.isPlaying) source.Play(); }
            else if (source.isPlaying && target <= 0f) source.Stop();
        }
    }
}
