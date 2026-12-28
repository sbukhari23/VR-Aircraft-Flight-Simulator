using AeroSimVR.World;
using TMPro;
using UnityEngine;

namespace AeroSimVR.Flight
{
    /// <summary>
    /// Exterior and cockpit lights. Three switches: EXTERIOR (navigation lights, red anti-collision flashers, formation
    /// strips), LANDING (nose-gear lamp, only with the gear down and locked) and COCKPIT (off / dim / bright: floodlight and
    /// lit panel legends). Exterior lights and legends need battery power; the floodlight has its own small battery, so a cold,
    /// dark cockpit can be started at night. Lamps on a part that has broken off go out. Without an
    /// <see cref="AircraftSystems"/> (computer-flown jets) the exterior lights simply come on at night.
    /// </summary>
    public sealed class AircraftLights : MonoBehaviour
    {
        /// <summary>Name prefix of lamp glows: they are light, not structure, so size, centre and gear code skips them.</summary>
        public const string LampPrefix = "Lamp_";
        public static bool IsLamp(Component c) => c.name.StartsWith(LampPrefix, System.StringComparison.Ordinal);

        public AircraftSystems systems;
        [Tooltip("Navigation lights, flashers and formation strips.")] public Renderer[] exterior = System.Array.Empty<Renderer>();
        [Tooltip("Lamp glare on the nose gear.")] public Renderer landingGlare;
        [Tooltip("Lights the project's own terrain, scenery and runway.")] public SceneLamp landingLamp;
        [Tooltip("Lights ordinary URP materials (other aircraft, other projects' ground).")] public Light landingBeam;
        public Light flood;
        [Tooltip("Floodlight intensity at DIM and BRIGHT.")] public Vector2 floodLevels = new(0.05f, 0.16f);
        [Tooltip("Panel legends; they glow at night when the cockpit lights are on.")] public TMP_Text[] legends = System.Array.Empty<TMP_Text>();
        [Tooltip("Self-lit display backgrounds, dimmed at night.")] public Renderer[] screens = System.Array.Empty<Renderer>();
        [Range(0f, 1f)] public float screenNightLevel = 0.12f;
        public Color legendGlow = new(0.72f, 1f, 0.82f);

        public bool ExteriorOn { get; private set; }
        public bool LandingOn { get; private set; }
        /// <summary>0 off, 1 dim, 2 bright.</summary>
        public int CockpitLevel { get; private set; }
        /// <summary>Colour the panel legends are drawn with.</summary>
        public Color LegendColour { get; private set; } = Color.white;

        Material legendMaterial; int shown = -1; float nextCheck;
        MaterialPropertyBlock block;
        static readonly int FaceColour = Shader.PropertyToID("_FaceColor"), Emission = Shader.PropertyToID("_EmissionColor");
        public const string ScreenMaterial = "Cockpit_Screen";

        void Start()
        {
            if (legends.Length > 0 && legends[0] != null)
            {
                legendMaterial = new Material(legends[0].fontSharedMaterial) { name = "Panel Legends (lit)" };   // one shared copy: the legends still batch
                foreach (var t in legends) if (t != null) t.fontSharedMaterial = legendMaterial;
            }
            Apply();
        }

        void OnDestroy() { if (legendMaterial != null) Destroy(legendMaterial); }

        void Update()
        {
            int key = Evaluate();
            if (key == shown && Time.time < nextCheck) return;      // twice a second anyway: parts can break off
            Apply();
        }

        int Evaluate()
        {
            bool power = systems != null && systems.BatteryOn, night = DayNight.IsNight;
            ExteriorOn = systems != null ? power && systems.Get(SwitchFunction.ExteriorLights) == 1 : night;
            LandingOn = power && systems.Get(SwitchFunction.LandingLight) == 1 && systems.WheelsLoaded && !systems.LegFailed(0);
            CockpitLevel = systems != null ? systems.Get(SwitchFunction.CockpitLights) : 0;
            float glow = power ? CockpitLevel == 2 ? 1f : CockpitLevel == 1 ? 0.55f : 0.07f : 0.07f;
            LegendColour = Color.Lerp(Color.white, new Color(legendGlow.r * glow, legendGlow.g * glow, legendGlow.b * glow, 1f), DayNight.Night);
            return (ExteriorOn ? 1 : 0) | (LandingOn ? 2 : 0) | CockpitLevel << 2 | (power ? 16 : 0) | Mathf.RoundToInt(DayNight.Night * 8f) << 5;
        }

        /// <summary>Puts every lamp in the state the switches ask for (public for tests).</summary>
        public void Apply()
        {
            shown = Evaluate(); nextCheck = Time.time + 0.5f;
            foreach (var r in exterior) if (r != null) r.enabled = ExteriorOn && r.transform.IsChildOf(transform);
            if (landingGlare != null) landingGlare.enabled = LandingOn && landingGlare.transform.IsChildOf(transform);
            if (landingLamp != null) landingLamp.enabled = LandingOn;
            if (landingBeam != null) landingBeam.enabled = LandingOn;
            if (flood != null) { flood.enabled = CockpitLevel > 0; flood.intensity = CockpitLevel == 2 ? floodLevels.y : floodLevels.x; }
            if (legendMaterial != null) legendMaterial.SetColor(FaceColour, LegendColour);
            foreach (var r in screens)
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || !mats[i].name.StartsWith(ScreenMaterial, System.StringComparison.Ordinal)) continue;
                    if (DayNight.Night <= 0f) { r.SetPropertyBlock(null, i); continue; }
                    block ??= new MaterialPropertyBlock(); block.SetColor(Emission, mats[i].GetColor(Emission) * Mathf.Lerp(1f, screenNightLevel, DayNight.Night)); r.SetPropertyBlock(block, i);
                }
            }
        }

        /// <summary>Sensible switch positions for a sortie that starts at night.</summary>
        public void SetForNight(bool powered)
        {
            if (systems == null) return;
            systems.SetSwitch(SwitchFunction.CockpitLights, 1);
            if (powered) { systems.SetSwitch(SwitchFunction.ExteriorLights, 1); systems.SetSwitch(SwitchFunction.LandingLight, 1); }
        }
    }
}
