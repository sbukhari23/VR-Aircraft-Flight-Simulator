using System.Collections;
using FlightSim.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FlightSim.Environments
{
    /// <summary>
    /// Applies the day or dusk look chosen in SessionState.Data.timeOfDay to this scene.
    /// SceneFlow loads an environment first and makes it the active scene afterwards. Unity's sky, fog and ambient
    /// settings always go to the active scene, so they are applied at that moment (still behind the fade).
    /// </summary>
    public sealed class EnvironmentLighting : MonoBehaviour
    {
        public Light sun;
        public LightingLook day, dusk;
        [Tooltip("Building material, and the version with lit windows that replaces it in looks with litWindows.")]
        public Material buildings, buildingsLit;

        [Header("Baked light (optional; the Terrain scene has none)")]
        public BakedLighting dayBaked;
        public BakedLighting duskBaked;
        public ReflectionProbe canopyProbe;

        void OnEnable()
        {
            SceneManager.activeSceneChanged += OnActiveSceneChanged;
            SessionState.Loaded += OnSessionLoaded;
            Apply();
        }

        void OnDisable()
        {
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            SessionState.Loaded -= OnSessionLoaded;
            Shader.SetGlobalFloat(Dusk, 0f);
        }
        static readonly int Dusk = Shader.PropertyToID("_AeroDusk");

        /// <summary>Unity keeps swapped lightmaps in memory after the scene is gone, so take ours out of the list.</summary>
        void OnDestroy()
        {
            if (dayBaked == null || duskBaked == null) return;
            LightmapSettings.lightmaps = System.Array.FindAll(LightmapSettings.lightmaps, m =>
                System.Array.IndexOf(dayBaked.lightmaps, m.lightmapColor) < 0 && System.Array.IndexOf(duskBaked.lightmaps, m.lightmapColor) < 0);
        }

        void OnActiveSceneChanged(Scene from, Scene to)
        {
            if (to != gameObject.scene) return;
            Apply();
            StartCoroutine(ApplyNextFrame());
        }

        /// <summary>Unity reloads the scene's own (day) lightmaps just after activeSceneChanged, so apply once more.</summary>
        IEnumerator ApplyNextFrame()
        {
            yield return null;
            Apply();
        }

        void OnSessionLoaded(SessionData data) => Apply(data.timeOfDay == TimeOfDay.Dusk ? dusk : day);

        /// <summary>Applies the session's time of day. Call after changing timeOfDay while the scene is loaded.</summary>
        public void Apply()
        {
            SessionState session = SessionState.Instance;
            Apply(session != null && session.Data.timeOfDay == TimeOfDay.Dusk ? dusk : day);
        }

        public void Apply(LightingLook look)
        {
            if (look == null) return;
            if (sun != null)
            {
                sun.transform.rotation = Quaternion.Euler(look.sunAngles);
                sun.color = look.sunColor;
                sun.intensity = look.sunIntensity;
            }
            SwapBuildings(look.litWindows);
            SwapBaked(look == dusk ? duskBaked : dayBaked, look == dusk ? dayBaked : duskBaked);

            if (SceneManager.GetActiveScene() != gameObject.scene) return;
            Shader.SetGlobalFloat(Dusk, look == dusk ? 1f : 0f);      // runway lamps at full strength
            RenderSettings.sun = sun;
            RenderSettings.skybox = look.sky;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = look.ambientSky;
            RenderSettings.ambientEquatorColor = look.ambientEquator;
            RenderSettings.ambientGroundColor = look.ambientGround;
            RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = look.reflection;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = look.fogColor;
            RenderSettings.fogStartDistance = look.fogStart;
            RenderSettings.fogEndDistance = look.fogEnd;
        }

        void SwapBaked(BakedLighting to, BakedLighting from)
        {
            if (to == null) return;
            if (canopyProbe != null) canopyProbe.customBakedTexture = to.canopyReflection;

            // Replace our own maps only: another loaded scene may have lightmaps in the same list.
            LightmapData[] maps = LightmapSettings.lightmaps;
            bool changed = false;
            for (int i = 0; from != null && i < maps.Length; i++)
            {
                int n = System.Array.IndexOf(from.lightmaps, maps[i].lightmapColor);
                if (n < 0 || n >= to.lightmaps.Length) continue;
                maps[i].lightmapColor = to.lightmaps[n];
                changed = true;
            }
            if (changed) LightmapSettings.lightmaps = maps;

            // Set the values in place: Unity ignores them on a copy, and this object is already a copy of the baked asset.
            LightProbes probes = LightmapSettings.lightProbes;
            if (probes != null && probes.count == to.ProbeCount) probes.bakedProbes = to.LoadProbes();
        }

        void SwapBuildings(bool lit)
        {
            if (buildings == null || buildingsLit == null) return;
            Material from = lit ? buildings : buildingsLit, to = lit ? buildingsLit : buildings;
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
                foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    Material[] materials = r.sharedMaterials;
                    bool changed = false;
                    for (int i = 0; i < materials.Length; i++)
                        if (materials[i] == from) { materials[i] = to; changed = true; }
                    if (changed) r.sharedMaterials = materials;
                }
        }
    }
}
