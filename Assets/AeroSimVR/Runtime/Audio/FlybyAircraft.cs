using UnityEngine;
using UnityEngine.Audio;

namespace AeroSimVR.Audio
{
    /// <summary>
    /// A simple AI aircraft that flies a straight pass between two points, waits, and repeats.
    /// Its engine loop uses Unity's Doppler effect, so the pitch drops as it passes the listener.
    /// Movement is kinematic (no physics) so it never interferes with the player's jet.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FlybyAircraft : MonoBehaviour
    {
        [Header("Path (world space)")]
        public Vector3 startPoint = new Vector3(60f, 40f, -1500f);
        public Vector3 endPoint = new Vector3(60f, 40f, 1500f);
        [Tooltip("Metres per second.")]
        public float speed = 150f;
        [Tooltip("Seconds to wait (hidden, silent) between passes.")]
        public Vector2 waitBetweenPasses = new Vector2(20f, 35f);
        [Tooltip("Fly back the other way on alternate passes.")]
        public bool alternateDirection = true;
        public float firstPassDelay = 5f;

        [Header("Audio")]
        public AudioClip engineLoop;
        public AudioMixerGroup output;
        [Range(0, 1)] public float volume = 1f;
        [Tooltip("Unity Doppler strength (1 = physically scaled, higher = more dramatic).")]
        [Range(0, 5)] public float dopplerLevel = 1f;
        public float enginePitch = 1.2f;
        public float minDistance = 15f;
        public float maxDistance = 2500f;

        [Header("Visual")]
        [Tooltip("Optional model shown during a pass (child object).")]
        public GameObject visual;

        AudioSource source;
        float waitTimer;
        bool flying, reverse;
        Vector3 from, to;
        float progress, length;

        void Awake()
        {
            source = gameObject.GetComponent<AudioSource>();
            if (source == null) source = gameObject.AddComponent<AudioSource>();
            source.clip = engineLoop;
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.spatialize = true;
            source.dopplerLevel = dopplerLevel;
            source.pitch = enginePitch;
            source.volume = volume;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.minDistance = minDistance;
            source.maxDistance = maxDistance;
            source.outputAudioMixerGroup = output;
            waitTimer = firstPassDelay;
            SetVisible(false);
        }

        void Update()
        {
            if (!flying)
            {
                waitTimer -= Time.deltaTime;
                if (waitTimer <= 0f) BeginPass();
                return;
            }

            progress += speed * Time.deltaTime;
            float t = length > 0f ? progress / length : 1f;
            transform.position = Vector3.Lerp(from, to, t);
            if (t >= 1f) EndPass();
        }

        void BeginPass()
        {
            from = reverse ? endPoint : startPoint;
            to = reverse ? startPoint : endPoint;
            length = Vector3.Distance(from, to);
            progress = 0f;
            transform.position = from;
            Vector3 dir = to - from;
            if (dir.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            flying = true;
            SetVisible(true);
            if (source.clip != null)
            {
                source.time = Random.Range(0f, source.clip.length * 0.9f);
                source.Play();
            }
        }

        void EndPass()
        {
            flying = false;
            source.Stop();
            SetVisible(false);
            if (alternateDirection) reverse = !reverse;
            waitTimer = Random.Range(waitBetweenPasses.x, waitBetweenPasses.y);
        }

        void SetVisible(bool on) { if (visual != null) visual.SetActive(on); }

        /// <summary>Starts a pass immediately (for testing or scripted events).</summary>
        public void TriggerPass() { if (!flying) BeginPass(); }

        public bool IsFlying => flying;
    }
}
