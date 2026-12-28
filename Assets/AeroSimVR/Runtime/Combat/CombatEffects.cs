using System.Collections.Generic;
using UnityEngine;

namespace AeroSimVR.Combat
{
    /// <summary>
    /// Shared visual and sound effects for the whole scene: explosions, smoke, sparks, flares, tracers and distant
    /// sounds. Four world-space particle systems serve every effect (Emit with parameters), so a busy fight costs a
    /// handful of draw calls and no allocations. Explosion sounds arrive late, at the speed of sound.
    /// All calls are safe without an instance (edit-mode tests, scenes without combat).
    /// </summary>
    public sealed class CombatEffects : MonoBehaviour
    {
        public Material glowMaterial;    // additive soft sprite
        public Material smokeMaterial;   // alpha-blended puff
        public AudioClip explosionNear, explosionFar, missileLaunch, thunder;
        [Min(1)] public float speedOfSound = 343f;

        public static CombatEffects Instance { get; private set; }

        ParticleSystem fire, smoke, sparks, tracers;
        AudioSource[] voices;
        int nextVoice;
        struct Pending { public float time; public AudioClip clip; public Vector3 position; public float volume; }
        readonly List<Pending> pending = new();

        void Awake()
        {
            Instance = this;
            fire = Make("FX_Fire", glowMaterial, 600, ParticleSystemRenderMode.Billboard, 0f, 0.4f);
            smoke = Make("FX_Smoke", smokeMaterial, 900, ParticleSystemRenderMode.Billboard, -0.03f, 0.8f);
            sparks = Make("FX_Sparks", glowMaterial, 500, ParticleSystemRenderMode.Stretch, 0.6f, 0f);
            tracers = Make("FX_Tracers", glowMaterial, 400, ParticleSystemRenderMode.Stretch, 0.1f, 0f);
            var tr = tracers.GetComponent<ParticleSystemRenderer>(); tr.velocityScale = 0.022f; tr.lengthScale = 1f;
            voices = new AudioSource[6];
            for (int i = 0; i < voices.Length; i++)
            {
                var go = new GameObject("FX_Voice" + i); go.transform.SetParent(transform, false);
                var a = voices[i] = go.AddComponent<AudioSource>();
                a.playOnAwake = false; a.spatialBlend = 0.85f; a.dopplerLevel = 0f; a.rolloffMode = AudioRolloffMode.Logarithmic;
                a.minDistance = 250f; a.maxDistance = 12000f;
            }
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        static ParticleSystem.Particle[] moved;
        /// <summary>The world has been moved (WorldOrigin): particles and waiting sounds go with it.</summary>
        public static void Shift(Vector3 by)
        {
            var fx = Instance; if (fx == null || fx.fire == null) return;
            moved ??= new ParticleSystem.Particle[1000];
            foreach (var ps in new[] { fx.fire, fx.smoke, fx.sparks, fx.tracers })
            {
                int n = ps.GetParticles(moved);
                for (int i = 0; i < n; i++) moved[i].position += by;
                ps.SetParticles(moved, n);
            }
            for (int i = 0; i < fx.pending.Count; i++) { var p = fx.pending[i]; p.position += by; fx.pending[i] = p; }
        }

        ParticleSystem Make(string name, Material m, int max, ParticleSystemRenderMode mode, float gravity, float grow)
        {
            var go = new GameObject(name); go.transform.SetParent(transform, false);
            go.SetActive(false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = true; main.loop = true; main.maxParticles = max; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity; main.startSpeed = 0f;
            var emission = ps.emission; emission.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.75f, 0.35f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            if (grow > 0f)
            {
                var size = ps.sizeOverLifetime; size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f - grow), new Keyframe(0.25f, 0.85f), new Keyframe(1f, 1f)));
            }
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = m; r.renderMode = mode; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            r.maxParticleSize = 3f;
            if (mode == ParticleSystemRenderMode.Stretch) { r.velocityScale = 0.05f; r.lengthScale = 1.5f; }
            go.SetActive(true); ps.Play();
            return ps;
        }

        static void Emit(ParticleSystem ps, Vector3 p, Vector3 v, float size, float life, Color c, float rotation = 0f)
        {
            var e = new ParticleSystem.EmitParams { position = p, velocity = v, startSize = size, startLifetime = life, startColor = c, rotation = rotation };
            ps.Emit(e, 1);
        }

        public static void Explosion(Vector3 p, float size, Vector3 drift)
        {
            var fx = Instance; if (fx == null) return;
            Emit(fx.fire, p, drift, size * 3.2f, 0.18f, new Color(1f, 0.95f, 0.8f, 1f));                 // flash
            for (int i = 0; i < 12; i++)
            {
                Vector3 d = Random.insideUnitSphere;
                Emit(fx.fire, p + d * size * 0.25f, drift + d * size * 1.1f, size * Random.Range(0.5f, 1.1f), Random.Range(0.5f, 1.3f),
                     Color.Lerp(new Color(1f, 0.55f, 0.15f), new Color(1f, 0.85f, 0.45f), Random.value), Random.Range(0f, 360f));
            }
            for (int i = 0; i < 14; i++)
            {
                Vector3 d = Random.insideUnitSphere;
                float shade = Random.Range(0.08f, 0.22f);
                Emit(fx.smoke, p + d * size * 0.4f, drift * 0.6f + d * size * 0.45f + Vector3.up * size * 0.12f, size * Random.Range(1f, 2.2f), Random.Range(4f, 9f),
                     new Color(shade, shade, shade, 0.85f), Random.Range(0f, 360f));
            }
            for (int i = 0; i < 22; i++)
                Emit(fx.sparks, p, drift + Random.onUnitSphere * size * Random.Range(2f, 6f), size * 0.05f, Random.Range(0.6f, 1.8f), new Color(1f, 0.75f, 0.35f, 1f));
            Sound(size > 15f ? fx.explosionFar : fx.explosionNear, p, Mathf.Clamp01(size / 25f) * 0.9f + 0.1f);
        }

        public static void Smoke(Vector3 p, Vector3 v, float size, float life, Color c)
        { if (Instance != null) Emit(Instance.smoke, p, v, size, life, c, Random.Range(0f, 360f)); }

        public static void Glow(Vector3 p, Vector3 v, float size, float life, Color c)
        { if (Instance != null) Emit(Instance.fire, p, v, size, life, c); }

        public static void Tracer(Vector3 p, Vector3 v, float life, bool friendly)
        { if (Instance != null) Emit(Instance.tracers, p, v, 0.35f, life, friendly ? new Color(1f, 0.8f, 0.35f, 1f) : new Color(0.5f, 1f, 0.45f, 1f)); }

        public static void Impact(Vector3 p, Vector3 normal)
        {
            var fx = Instance; if (fx == null) return;
            for (int i = 0; i < 4; i++) Emit(fx.sparks, p, (normal + Random.insideUnitSphere) * 18f, 0.4f, 0.4f, new Color(1f, 0.8f, 0.4f, 1f));
            Emit(fx.smoke, p, normal * 3f, 3f, 1.2f, new Color(0.35f, 0.33f, 0.3f, 0.6f));
        }

        /// <summary>Metal sparks and torn skin flying off something that moves with drift.</summary>
        public static void Sparks(Vector3 p, Vector3 drift, int count)
        {
            var fx = Instance; if (fx == null) return;
            for (int i = 0; i < count; i++) Emit(fx.sparks, p, drift + Random.insideUnitSphere * 14f, Random.Range(0.12f, 0.35f), Random.Range(0.3f, 0.9f), new Color(1f, 0.72f, 0.35f, 1f));
        }

        public static void Launch(Vector3 p) { if (Instance != null) Sound(Instance.missileLaunch, p, 0.9f, true); }

        /// <summary>Plays a world sound after the time it needs to reach the listener.</summary>
        public static void Sound(AudioClip clip, Vector3 p, float volume, bool immediate = false)
        {
            var fx = Instance; if (fx == null || clip == null || fx.pending.Count > 24) return;
            float d = Camera.main != null ? Vector3.Distance(Camera.main.transform.position, p) : 0f;
            fx.pending.Add(new Pending { time = Time.time + (immediate ? 0f : SoundDelay(d, fx.speedOfSound)), clip = clip, position = p, volume = volume });
        }

        public static float SoundDelay(float distance, float speedOfSound) => distance / Mathf.Max(speedOfSound, 1f);

        void Update()
        {
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                if (Time.time < pending[i].time) continue;
                var a = voices[nextVoice]; nextVoice = (nextVoice + 1) % voices.Length;
                a.transform.position = pending[i].position; a.pitch = Random.Range(0.92f, 1.08f);
                a.volume = Mathf.Min(1f, 1.4f * Audio.CabinAcoustics.Outside); a.PlayOneShot(pending[i].clip, pending[i].volume);
                pending.RemoveAt(i);
            }
        }
    }
}
