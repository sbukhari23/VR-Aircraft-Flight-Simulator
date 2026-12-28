using AeroSimVR.Flight;
using UnityEngine;
using UnityEngine.Audio;

namespace AeroSimVR.Audio
{
    /// <summary>
    /// Environment layer: airport ambience that fades out with height above ground and is muffled while the canopy
    /// is closed, plus tower radio chatter at random intervals while the battery is on and the jet is near the
    /// airfield. Reads only; no edits to flight code.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnvironmentAudio : MonoBehaviour
    {
        [Header("Clips")]
        public AudioClip ambienceLoop;
        [Tooltip("One or more radio calls; a random one plays each time.")]
        public AudioClip[] towerRadio = new AudioClip[0];

        [Header("Mix")]
        public AudioMixerGroup output;
        [Range(0, 1)] public float ambienceVolume = 0.5f;
        [Range(0, 1)] public float radioVolume = 0.55f;

        [Header("Ambience fade by height above ground (m)")]
        public float fullBelow = 30f;
        public float silentAbove = 600f;
        [Tooltip("Low-pass cutoff (Hz) for outside sound with the canopy closed / open.")]
        public float closedCanopyCutoff = 1400f;
        public float openCanopyCutoff = 22000f;
        public LayerMask groundMask = ~0;

        [Header("Tower radio")]
        public Vector2 radioInterval = new Vector2(15f, 40f);
        [Tooltip("No radio calls above this height above ground (m).")]
        public float radioMaxHeight = 1500f;
        [Tooltip("Cockpit radio speaker position (aircraft local); near the pilot's right ear.")]
        public Vector3 radioLocal = new Vector3(0.25f, 0.95f, 4.0f);

        FlightModel flight;
        AircraftSystems systems;
        AudioSource ambience, radio;
        AudioLowPassFilter muffle;
        float heightAgl, nextRay, nextRadio;
        readonly RaycastHit[] hits = new RaycastHit[16];

        void Awake()
        {
            flight = GetComponent<FlightModel>();
            systems = GetComponent<AircraftSystems>();
            if (flight == null) { Debug.LogWarning("[AeroSim] EnvironmentAudio needs a FlightModel on the same object."); enabled = false; return; }

            ambience = MakeSource("Audio_Env_Ambience", new Vector3(0f, 1f, 4.1f), ambienceLoop, true, 0.2f); // mostly all around
            muffle = ambience.gameObject.AddComponent<AudioLowPassFilter>();
            muffle.cutoffFrequency = closedCanopyCutoff;
            radio = MakeSource("Audio_Env_Radio", radioLocal, null, false, 0.7f);
            ScheduleRadio();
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
            s.volume = 0f;
            s.spatialBlend = blend;
            s.spatialize = blend > 0.5f;
            s.dopplerLevel = 0f;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.minDistance = 0.5f;
            s.maxDistance = 50f;
            s.outputAudioMixerGroup = output;
            return s;
        }

        void ScheduleRadio() => nextRadio = Time.time + Random.Range(radioInterval.x, radioInterval.y);

        void Update()
        {
            UpdateHeight();
            float k = 1f - Mathf.Exp(-Time.deltaTime / 0.5f);

            // Ambience: fades with height, muffled when the canopy is closed.
            float near = 1f - Mathf.Clamp01(Mathf.InverseLerp(fullBelow, silentAbove, heightAgl));
            bool canopyOpen = systems != null && systems.CabinOpen;
            if (ambience.clip != null)
            {
                ambience.volume = Mathf.Lerp(ambience.volume, near * ambienceVolume * CabinAcoustics.Outside, k);
                if (ambience.volume > 0.002f) { if (!ambience.isPlaying) ambience.Play(); }
                else if (ambience.isPlaying && near <= 0f) ambience.Stop();
            }
            muffle.cutoffFrequency = Mathf.Lerp(muffle.cutoffFrequency, canopyOpen ? openCanopyCutoff : closedCanopyCutoff, k);

            // Tower radio: random calls while powered and near the airfield.
            // Only where nothing better is on the air: FlightRadio brings real calls and other traffic.
            bool radioPowered = (systems == null || systems.BatteryOn) && Mission.RadioChannel.Instance == null;
            if (Time.time >= nextRadio)
            {
                if (radioPowered && heightAgl < radioMaxHeight && towerRadio.Length > 0 && !radio.isPlaying)
                {
                    var clip = towerRadio[Random.Range(0, towerRadio.Length)];
                    if (clip != null)
                    {
                        radio.pitch = Random.Range(0.96f, 1.04f);
                        radio.volume = 1f;
                        radio.PlayOneShot(clip, radioVolume);
                    }
                }
                ScheduleRadio();
            }
            if (!radioPowered && radio.isPlaying) radio.Stop();
        }

        void UpdateHeight()
        {
            if (Time.time < nextRay) return;
            nextRay = Time.time + 0.25f;
            Vector3 origin = transform.position + Vector3.up * 2f;
            int n = Physics.RaycastNonAlloc(origin, Vector3.down, hits, 5000f, groundMask, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < n; i++)
                if (!hits[i].transform.IsChildOf(transform) && hits[i].distance < best) best = hits[i].distance;
            heightAgl = best < float.MaxValue ? Mathf.Max(0f, best - 2f) : Mathf.Max(0f, flight.State.altitude - flight.seaLevelY);
        }
    }
}
