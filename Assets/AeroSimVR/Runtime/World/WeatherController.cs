using System;
using AeroSimVR.Combat;
using AeroSimVR.Flight;
using UnityEngine;

namespace AeroSimVR.World
{
    public enum WeatherKind { Clear, GoldenHour, Overcast, Storm, Snow }

    /// <summary>
    /// Sky, light, fog, rain or snow, turbulence and lightning for one weather setting. Everything visual is pushed to
    /// shader globals and RenderSettings, so changing the weather needs no rebuild. Thunder follows a flash after the
    /// time sound needs to cover the distance.
    /// </summary>
    public sealed class WeatherController : MonoBehaviour
    {
        [Serializable]
        public struct Preset
        {
            public Color skyTop, skyHorizon, sun, ambientSky, ambientGround, cloudLight, cloudDark;
            public Vector3 sunAngles;
            public float sunIntensity, fogStart, fogEnd, cloudCover, cloudSoftness;
            public float rain, snow, groundSnow, wetness, turbulence, lightningPerMinute;
        }

        public WeatherKind weather = WeatherKind.Clear;
        public bool night;
        public Light sun;
        [Tooltip("Real lights that only burn at night (briefing area).")] public Light[] nightLights = Array.Empty<Light>();
        public Material precipitationMaterial;
        public Mesh precipitationMesh;
        public Material boltMaterial;
        public AudioClip rainLoop, windLoop;
        public AudioClip[] thunder = Array.Empty<AudioClip>();
        [Tooltip("Aircraft shaken by turbulence and used for the wind-relative rain direction.")]
        public FlightModel aircraft;

        public Preset Current { get; private set; }
        public float Flash { get; private set; }
        public int Strikes { get; private set; }

        MeshRenderer precip; AudioSource rainVoice, windVoice; LineRenderer bolt;
        Vector3 fallen; float nextStrike, boltTimer, flicker; Vector3 seed;

        static readonly int IdTop = Shader.PropertyToID("_AeroSkyTop"), IdHorizon = Shader.PropertyToID("_AeroSkyHorizon"), IdSun = Shader.PropertyToID("_AeroSunColour"),
            IdSunDir = Shader.PropertyToID("_AeroSunDir"), IdCloud = Shader.PropertyToID("_AeroCloud"), IdLight = Shader.PropertyToID("_AeroCloudLight"), IdDark = Shader.PropertyToID("_AeroCloudDark"),
            IdGround = Shader.PropertyToID("_AeroGround"), IdAmbient = Shader.PropertyToID("_AeroAmbient"),
            IdOffset = Shader.PropertyToID("_AeroPrecipOffset"), IdStreak = Shader.PropertyToID("_AeroPrecipStreak"), IdPrecip = Shader.PropertyToID("_AeroPrecipColour");

        static Color C(float r, float g, float b) => new(r, g, b, 1f);

        public static Preset PresetOf(WeatherKind k)
        {
            var p = new Preset
            {
                skyTop = C(0.12f, 0.29f, 0.58f), skyHorizon = C(0.60f, 0.73f, 0.84f), sun = C(1f, 0.95f, 0.86f), ambientSky = C(0.50f, 0.60f, 0.74f), ambientGround = C(0.24f, 0.25f, 0.22f),
                cloudLight = C(1f, 0.99f, 0.97f), cloudDark = C(0.62f, 0.68f, 0.76f), sunAngles = new Vector3(42f, -35f, 0f), sunIntensity = 1.45f,
                fogStart = 18000f, fogEnd = 95000f, cloudCover = 0.42f, cloudSoftness = 0.16f, turbulence = 0.02f,
            };
            switch (k)
            {
                case WeatherKind.GoldenHour:
                    p.skyTop = C(0.17f, 0.24f, 0.46f); p.skyHorizon = C(0.93f, 0.62f, 0.40f); p.sun = C(1f, 0.66f, 0.36f); p.sunAngles = new Vector3(9f, 62f, 0f); p.sunIntensity = 1.5f;
                    p.ambientSky = C(0.42f, 0.42f, 0.56f); p.ambientGround = C(0.26f, 0.21f, 0.19f); p.cloudLight = C(1f, 0.74f, 0.52f); p.cloudDark = C(0.48f, 0.38f, 0.46f);
                    p.fogStart = 12000f; p.fogEnd = 75000f; p.cloudCover = 0.5f; break;
                case WeatherKind.Overcast:
                    p.skyTop = C(0.46f, 0.52f, 0.59f); p.skyHorizon = C(0.68f, 0.72f, 0.76f); p.sunIntensity = 0.55f; p.sun = C(0.92f, 0.95f, 1f); p.ambientSky = C(0.62f, 0.67f, 0.73f); p.ambientGround = C(0.30f, 0.31f, 0.31f);
                    p.cloudLight = C(0.80f, 0.83f, 0.87f); p.cloudDark = C(0.50f, 0.55f, 0.61f); p.cloudCover = 0.86f; p.cloudSoftness = 0.34f; p.fogStart = 2500f; p.fogEnd = 22000f; p.turbulence = 0.12f; break;
                case WeatherKind.Storm:
                    p.skyTop = C(0.15f, 0.18f, 0.22f); p.skyHorizon = C(0.34f, 0.38f, 0.42f); p.sunIntensity = 0.22f; p.sun = C(0.75f, 0.84f, 1f); p.ambientSky = C(0.34f, 0.39f, 0.45f); p.ambientGround = C(0.17f, 0.18f, 0.19f);
                    p.cloudLight = C(0.42f, 0.46f, 0.51f); p.cloudDark = C(0.15f, 0.17f, 0.21f); p.cloudCover = 0.92f; p.cloudSoftness = 0.30f; p.fogStart = 500f; p.fogEnd = 11000f;
                    p.rain = 1f; p.wetness = 1f; p.turbulence = 0.42f; p.lightningPerMinute = 9f; break;
                case WeatherKind.Snow:
                    p.skyTop = C(0.50f, 0.55f, 0.61f); p.skyHorizon = C(0.73f, 0.77f, 0.81f); p.sunIntensity = 0.45f; p.sun = C(0.9f, 0.95f, 1f); p.ambientSky = C(0.62f, 0.68f, 0.76f); p.ambientGround = C(0.42f, 0.44f, 0.47f);
                    p.cloudLight = C(0.84f, 0.87f, 0.90f); p.cloudDark = C(0.58f, 0.63f, 0.69f); p.cloudCover = 0.9f; p.cloudSoftness = 0.34f; p.fogStart = 600f; p.fogEnd = 13000f;
                    p.snow = 1f; p.groundSnow = 1f; p.turbulence = 0.2f; break;
            }
            return p;
        }

        /// <summary>The same weather after dark: moonlight, a deep blue sky, dim clouds. Rain, wind, snow and lightning stay.</summary>
        public static Preset AtNight(Preset p)
        {
            float open = Mathf.InverseLerp(0.95f, 0.45f, p.cloudCover);      // moonlight getting through the clouds
            p.skyTop = Color.Lerp(C(0.035f, 0.042f, 0.055f), C(0.035f, 0.058f, 0.125f), open); p.skyHorizon = Color.Lerp(C(0.075f, 0.088f, 0.108f), C(0.085f, 0.125f, 0.195f), open);
            p.sun = C(0.62f, 0.74f, 1f); p.sunAngles = new Vector3(34f, 24f, 0f); p.sunIntensity = Mathf.Lerp(0.05f, 0.24f, open);
            p.ambientSky = Color.Lerp(C(0.17f, 0.20f, 0.25f), C(0.19f, 0.25f, 0.37f), open); p.ambientGround = C(0.10f, 0.12f, 0.15f);
            p.cloudLight = Color.Lerp(C(0.11f, 0.125f, 0.15f), C(0.19f, 0.235f, 0.32f), open); p.cloudDark = Color.Lerp(C(0.045f, 0.05f, 0.065f), C(0.07f, 0.09f, 0.14f), open);
            return p;
        }

        void OnDisable() { DayNight.Night = 0f; Shader.SetGlobalVector(IdCloud, new Vector4(Current.cloudCover, Current.cloudSoftness, 0f, 0f)); RenderSettings.reflectionIntensity = 1f; }

        void Start()
        {
            seed = new Vector3(UnityEngine.Random.value, UnityEngine.Random.value, UnityEngine.Random.value) * 100f;
            if (precipitationMesh != null && precipitationMaterial != null)
            {
                var go = new GameObject("Precipitation"); go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = precipitationMesh;
                precip = go.AddComponent<MeshRenderer>(); precip.sharedMaterial = precipitationMaterial;
                precip.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; precip.receiveShadows = false;
            }
            if (boltMaterial != null)
            {
                var go = new GameObject("Lightning Bolt"); go.transform.SetParent(transform, false);
                bolt = go.AddComponent<LineRenderer>(); bolt.sharedMaterial = boltMaterial; bolt.useWorldSpace = true; bolt.enabled = false;
                bolt.widthMultiplier = 26f; bolt.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            rainVoice = Voice(rainLoop); windVoice = Voice(windLoop);
            Apply(weather, night);
        }

        AudioSource Voice(AudioClip c)
        {
            var a = gameObject.AddComponent<AudioSource>(); a.clip = c; a.loop = true; a.playOnAwake = false; a.spatialBlend = 0f; a.volume = 0f;
            return a;
        }

        /// <summary>Applies a weather setting at once (also usable in edit mode for previews).</summary>
        public void Apply(WeatherKind k, bool atNight = false)
        {
            weather = k; night = atNight; Current = atNight ? AtNight(PresetOf(k)) : PresetOf(k); var p = Current;
            foreach (var l in nightLights) if (l != null) l.enabled = atNight;
            DayNight.Night = atNight ? 1f : 0f; RenderSettings.reflectionIntensity = atNight ? 0.06f : 1f;      // baked reflections show the day sky
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear; RenderSettings.fogColor = p.skyHorizon;
            RenderSettings.fogStartDistance = p.fogStart; RenderSettings.fogEndDistance = p.fogEnd;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = p.ambientSky; RenderSettings.ambientEquatorColor = Color.Lerp(p.ambientSky, p.ambientGround, 0.5f); RenderSettings.ambientGroundColor = p.ambientGround;
            if (sun != null)
            {
                sun.color = p.sun; sun.intensity = p.sunIntensity; sun.transform.rotation = Quaternion.Euler(p.sunAngles);
                Shader.SetGlobalVector(IdSunDir, -sun.transform.forward);
            }
            Color Shown(Color c) => atNight ? c.linear : c;      // the day colours were tuned on the unconverted values
            Shader.SetGlobalColor(IdTop, Shown(p.skyTop)); Shader.SetGlobalColor(IdHorizon, Shown(p.skyHorizon)); Shader.SetGlobalColor(IdSun, p.sun * Mathf.Clamp01(atNight ? p.sunIntensity * 1.2f : p.sunIntensity));
            Shader.SetGlobalColor(IdLight, Shown(p.cloudLight)); Shader.SetGlobalColor(IdDark, Shown(p.cloudDark));
            Shader.SetGlobalVector(IdCloud, new Vector4(p.cloudCover, p.cloudSoftness, atNight ? 1f : 0f, 0f));
            Shader.SetGlobalVector(IdGround, new Vector4(p.groundSnow, p.wetness, 0f, 0f));
            Shader.SetGlobalColor(IdAmbient, Color.Lerp(p.ambientSky, atNight ? p.ambientSky : p.sun, 0.4f) * Mathf.Lerp(0.75f, 1.25f, Mathf.Clamp01(p.sunIntensity)));
            bool falling = p.rain > 0f || p.snow > 0f;
            if (precip != null) precip.enabled = falling;
            Color drops = p.snow > 0f ? new Color(0.95f, 0.97f, 1f, 0.75f) : new Color(0.70f, 0.76f, 0.82f, 0.34f);
            if (atNight) drops = new Color(drops.r * 0.3f, drops.g * 0.3f, drops.b * 0.34f, drops.a);
            Shader.SetGlobalColor(IdPrecip, drops);
            nextStrike = p.lightningPerMinute > 0f ? 5f : float.MaxValue;
            foreach (var (v, on) in new[] { (rainVoice, p.rain > 0f), (windVoice, p.turbulence > 0.1f) })
                if (v != null && v.clip != null) { if (on && !v.isPlaying) v.Play(); else if (!on) v.Stop(); }
        }

        void Update()
        {
            float dt = Time.deltaTime; var p = Current; var cam = Camera.main;
            if (precip != null && precip.enabled && cam != null)
            {
                Vector3 v = aircraft != null && aircraft.Body != null ? aircraft.Body.linearVelocity : Vector3.zero;
                bool snow = p.snow > 0f;
                Vector3 fall = (snow ? new Vector3(1.4f, -1.8f, 0.6f) : new Vector3(1.2f, -9f, 0.5f));
                fallen += fall * dt;
                fallen = new Vector3(Mathf.Repeat(fallen.x, 4400f), Mathf.Repeat(fallen.y, 4400f), Mathf.Repeat(fallen.z, 4400f));
                Vector3 streak = Vector3.ClampMagnitude((fall - v) * (snow ? 0.010f : 0.016f), 3.2f);
                if (streak.magnitude < 0.05f) streak = Vector3.down * 0.05f;
                precip.transform.position = cam.transform.position;
                Shader.SetGlobalVector(IdOffset, fallen);
                Shader.SetGlobalVector(IdStreak, new Vector4(streak.x, streak.y, streak.z, snow ? 0.022f : 0.007f));
            }
            Lightning(dt, cam);
            float speed = aircraft != null ? aircraft.State.airspeed : 0f; bool low = aircraft == null || aircraft.State.airspeed < 60f;
            if (rainVoice != null) rainVoice.volume = Mathf.MoveTowards(rainVoice.volume, p.rain * (low ? 0.35f : 0.5f) * Mathf.Min(1f, 1.5f * Audio.CabinAcoustics.Outside), dt);
            if (windVoice != null) windVoice.volume = Mathf.MoveTowards(windVoice.volume, low ? Mathf.Clamp01(p.turbulence) * 0.5f : Mathf.Clamp01(speed / 400f) * p.turbulence * 0.4f * Mathf.Min(1f, 1.5f * Audio.CabinAcoustics.Outside), dt);
        }

        void Lightning(float dt, Camera cam)
        {
            nextStrike -= dt; boltTimer -= dt;
            if (nextStrike <= 0f && cam != null) Strike(cam.transform.position);
            if (Flash > 0f)
            {
                flicker += dt * 40f;
                Flash = Mathf.MoveTowards(Flash, 0f, dt * 2.6f);
                float shown = Flash * (0.65f + 0.35f * Mathf.Sin(flicker));
                Shader.SetGlobalVector(IdGround, new Vector4(Current.groundSnow, Current.wetness, shown, 0f));
            }
            if (bolt != null && bolt.enabled && boltTimer <= 0f) bolt.enabled = false;
        }

        /// <summary>One lightning strike 1.5 to 7 km from a point.</summary>
        public void Strike(Vector3 around)
        {
            Strikes++;
            nextStrike = Current.lightningPerMinute > 0f ? 60f / Current.lightningPerMinute * UnityEngine.Random.Range(0.35f, 1.8f) : float.MaxValue;
            float bearing = UnityEngine.Random.value * Mathf.PI * 2f, range = Mathf.Lerp(1500f, 7000f, UnityEngine.Random.value);
            Vector3 ground = around + new Vector3(Mathf.Cos(bearing), 0f, Mathf.Sin(bearing)) * range;
            ground.y = WorldTerrain.HeightAt(ground);
            Flash = Mathf.Lerp(0.9f, 0.3f, (range - 1500f) / 5500f);
            if (bolt != null)
            {
                Vector3 top = ground + new Vector3(UnityEngine.Random.Range(-500f, 500f), 2600f, UnityEngine.Random.Range(-500f, 500f)); const int n = 18;
                bolt.positionCount = n;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (n - 1f);
                    Vector3 j = i == 0 || i == n - 1 ? Vector3.zero : UnityEngine.Random.insideUnitSphere * 130f;
                    bolt.SetPosition(i, Vector3.Lerp(top, ground, t) + j);
                }
                bolt.widthMultiplier = 8f + range * 0.004f; bolt.enabled = true; boltTimer = 0.22f;
            }
            if (thunder.Length > 0) CombatEffects.Sound(thunder[range < 3500f ? 0 : thunder.Length - 1], ground + Vector3.up * 300f, Mathf.Lerp(1f, 0.55f, range / 7000f));
        }

        void FixedUpdate()
        {
            if (aircraft == null || aircraft.Body == null || Current.turbulence <= 0f || aircraft.State.onGround) return;
            // Smooth gusts: slow vertical and lateral bumps plus a small roll and pitch disturbance, growing with airspeed.
            float t = Time.time, k = Current.turbulence * Mathf.Clamp01(aircraft.State.airspeed / 160f);
            float N(float rate, float s) => (Mathf.PerlinNoise(seed.x + t * rate, seed.y + s) - 0.5f) * 2f;
            var b = aircraft.Body;
            b.AddRelativeForce(new Vector3(N(0.9f, 1f) * 2f, N(1.3f, 7f) * 7f + N(3.1f, 13f) * 3f, 0f) * k, ForceMode.Acceleration);
            b.AddRelativeTorque(new Vector3(N(1.1f, 21f) * 0.10f, N(0.8f, 27f) * 0.05f, N(1.6f, 33f) * 0.7f) * k, ForceMode.Acceleration);
        }
    }
}
