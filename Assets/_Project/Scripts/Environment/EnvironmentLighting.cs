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
        }

        void OnActiveSceneChanged(Scene from, Scene to) { if (to == gameObject.scene) Apply(); }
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

            if (SceneManager.GetActiveScene() != gameObject.scene) return;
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
