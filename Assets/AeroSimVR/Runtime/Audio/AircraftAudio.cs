using AeroSimVR.Flight;
using UnityEngine;
using UnityEngine.Audio;

namespace AeroSimVR.Audio
{
    /// <summary>
    /// Engine and APU audio layer. Reads FlightModel / AircraftSystems only (no edits to flight code).
    /// Each engine gets a start one-shot, an idle loop and an optional high-power loop placed behind the seat;
    /// volume and pitch follow the engine spool (RPM). The APU loop follows ApuSpool.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AircraftAudio : MonoBehaviour
    {
        [Header("Clips")]
        public AudioClip apuLoop;
        public AudioClip engineStart;
        [Tooltip("Seconds of the start clip to use before it fades out (0 = whole clip).")]
        public float engineStartMaxSeconds = 22f;
        public AudioClip engineIdleLoop;
        [Tooltip("Optional full-power loop; crossfades with idle as RPM rises.")]
        public AudioClip engineHighLoop;
        [Tooltip("Optional afterburner loop.")]
        public AudioClip afterburnerLoop;
        [Tooltip("Optional one-shot on shutdown or failure.")]
        public AudioClip engineShutdown;

        [Header("Mix")]
        public AudioMixerGroup output;
        [Range(0, 1)] public float apuVolume = 0.5f;
        [Range(0, 1)] public float engineVolume = 0.8f;
        [Range(0, 1)] public float afterburnerVolume = 0.7f;
        [Tooltip("Pitch at zero spool, at idle and at full power (used when no high loop is assigned).")]
        public Vector3 enginePitch = new Vector3(0.55f, 1f, 1.6f);
        [Tooltip("Volume/pitch smoothing time, seconds.")]
        public float smoothing = 0.15f;

        [Header("Placement (aircraft local space; pilot eye is about (0, 0.95, 4.1))")]
        public Vector3 leftEngineLocal = new Vector3(-0.6f, 0.4f, 1.6f);
        public Vector3 rightEngineLocal = new Vector3(0.6f, 0.4f, 1.6f);
        public Vector3 apuLocal = new Vector3(0f, 0.1f, 2.4f);
        public float minDistance = 1.5f;
        public float maxDistance = 600f;

        FlightModel flight;
        AircraftSystems systems;
        AudioSource apu;
        EngineVoice[] voices = new EngineVoice[0];

        sealed class EngineVoice
        {
            public AudioSource start, idle, high, ab, oneShot;
            public EngineState last = EngineState.Off;
            public float startTimer = -1f, startLevel;
        }

        void Awake()
        {
            flight = GetComponent<FlightModel>();
            systems = GetComponent<AircraftSystems>();
            if (flight == null) { Debug.LogWarning("[AeroSim] AircraftAudio needs a FlightModel on the same object."); enabled = false; return; }

            apu = MakeSource("Audio_APU", apuLocal, apuLoop, true);
            int n = flight.engines.Length;
            voices = new EngineVoice[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 p = n == 1 ? 0.5f * (leftEngineLocal + rightEngineLocal) : (i == 0 ? leftEngineLocal : rightEngineLocal);
                string tag = "Audio_Engine" + (i + 1);
                voices[i] = new EngineVoice
                {
                    start = MakeSource(tag + "_Start", p, engineStart, false),
                    idle = MakeSource(tag + "_Idle", p, engineIdleLoop, true),
                    high = MakeSource(tag + "_High", p, engineHighLoop, true),
                    ab = MakeSource(tag + "_AB", p + new Vector3(0, 0, -1f), afterburnerLoop, true),
                    oneShot = MakeSource(tag + "_OneShot", p, null, false),
                    last = flight.engines[i].State
                };
            }
        }

        AudioSource MakeSource(string name, Vector3 local, AudioClip clip, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = local;
            var s = go.AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = loop;
            s.playOnAwake = false;
            s.volume = 0f;
            s.spatialBlend = 1f;
            s.spatialize = true;          // HRTF when a spatializer plugin (Meta XR Audio) is selected
            s.dopplerLevel = 0f;          // own aircraft moves with the listener
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.minDistance = minDistance;
            s.maxDistance = maxDistance;
            s.outputAudioMixerGroup = output;
            CabinAcoustics.Muffle(s);
            if (loop && clip != null) s.time = Random.Range(0f, clip.length * 0.9f); // de-phase the two engines
            return s;
        }

        void Update()
        {
            float k = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(smoothing, 0.01f));
            CabinAcoustics.Step(systems != null && systems.CabinOpen, Time.deltaTime);
            float idleSpool = flight.config != null ? flight.config.idleSpool : 0.12f;
            UpdateApu(k);
            for (int i = 0; i < voices.Length; i++) UpdateEngine(voices[i], flight.engines[i], idleSpool, k);
        }

        void UpdateApu(float k)
        {
            float spool = systems != null ? systems.ApuSpool : 0f;
            Drive(apu, spool * apuVolume * CabinAcoustics.Outside, Mathf.Lerp(0.5f, 1f, spool), k);
        }

        void UpdateEngine(EngineVoice v, EngineModel e, float idleSpool, float k)
        {
            var state = e.State;
            if (state != v.last)
            {
                if (state == EngineState.Starting && engineStart != null)
                {
                    v.start.time = 0f; v.startLevel = 1f; v.start.pitch = 1f; v.start.Play();
                    v.startTimer = 0f;
                }
                if ((state == EngineState.ShuttingDown || state == EngineState.Failed) && v.last != EngineState.Off)
                {
                    FadeStart(v);
                    if (engineShutdown != null) { v.oneShot.volume = CabinAcoustics.Outside; v.oneShot.PlayOneShot(engineShutdown, engineVolume); }
                }
                v.last = state;
            }

            // Start clip: fade out once the engine runs or the max length is reached.
            if (v.startTimer >= 0f && v.start.isPlaying)
            {
                v.startTimer += Time.deltaTime;
                bool done = engineStartMaxSeconds > 0f && v.startTimer > engineStartMaxSeconds;
                bool running = state == EngineState.Running && v.startTimer > 2f;
                if (done || running) v.startLevel = Mathf.MoveTowards(v.startLevel, 0f, Time.deltaTime / 1.5f);
                v.start.volume = v.startLevel * engineVolume * CabinAcoustics.Outside;
                if (v.startLevel <= 0.001f) FadeStart(v);
            }

            float spool = e.Spool;
            float toIdle = Mathf.Clamp01(spool / Mathf.Max(idleSpool, 1e-3f));          // 0..1 during start
            float power = Mathf.Clamp01((spool - idleSpool) / Mathf.Max(1f - idleSpool, 1e-3f)); // 0..1 idle->full
            // While the start clip is audible keep the idle loop under it.
            float startDuck = (v.start.isPlaying ? 1f - v.startLevel : 1f) * CabinAcoustics.Outside;

            float idleVol, idlePitch;
            if (engineHighLoop != null)
            {
                idleVol = toIdle * (1f - power) * engineVolume;
                idlePitch = Mathf.Lerp(enginePitch.x, enginePitch.y, toIdle) * Mathf.Lerp(1f, 1.15f, power);
                Drive(v.high, power * engineVolume * startDuck, Mathf.Lerp(0.85f, 1.15f, power), k);
            }
            else
            {
                idleVol = toIdle * Mathf.Lerp(0.8f, 1f, power) * engineVolume;
                idlePitch = spool <= idleSpool ? Mathf.Lerp(enginePitch.x, enginePitch.y, toIdle) : Mathf.Lerp(enginePitch.y, enginePitch.z, power);
            }
            Drive(v.idle, idleVol * startDuck, idlePitch, k);
            Drive(v.ab, e.Afterburner ? afterburnerVolume * CabinAcoustics.Outside : 0f, 1f, k);
        }

        static void FadeStart(EngineVoice v) { v.start.Stop(); v.startTimer = -1f; }

        static void Drive(AudioSource s, float volume, float pitch, float k)
        {
            if (s == null || s.clip == null) return;
            s.volume = Mathf.Lerp(s.volume, volume, k);
            s.pitch = Mathf.Lerp(s.pitch, Mathf.Max(0.05f, pitch), k);
            if (s.volume > 0.002f) { if (!s.isPlaying) s.Play(); }
            else if (s.isPlaying && volume <= 0f) s.Stop();
        }
    }
}
