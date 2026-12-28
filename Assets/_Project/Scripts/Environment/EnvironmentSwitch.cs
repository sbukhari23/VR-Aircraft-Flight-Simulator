using AeroSimVR.Combat;
using AeroSimVR.Flight;
using AeroSimVR.Mission;
using AeroSimVR.World;
using FlightSim.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FlightSim.Environments
{
    /// <summary>
    /// Lives in the Cockpit scene with the jet and joins the Airport and Terrain scenes into one world. SceneFlow loads both behind
    /// the first fade, so nothing is loaded and nothing fades once the jet flies. Around the airport its detailed version is
    /// drawn; farther than <see cref="detailDistance"/> the simple copy of it in the Terrain scene (same pavement, buildings and
    /// trees at the same places). The detailed airport is baked and batched and cannot be moved, so the world is only shifted
    /// back towards zero (WorldOrigin) while it is not drawn. After a crash the jet starts again at the airport.
    /// </summary>
    public sealed class EnvironmentSwitch : MonoBehaviour
    {
        public FlightModel flight;
        public AircraftDamage damage;
        [Tooltip("Distance from the airport (m) up to which its detailed version is drawn.")]
        [Min(1000)] public float detailDistance = 3200f;

        /// <summary>The jet has left the surroundings of the airport.</summary>
        public static event System.Action AirportLeft;
        /// <summary>The detailed airport is drawn and stands where it was built.</summary>
        public bool AtAirport { get; private set; } = true;

        const float Margin = 400f;
        static readonly Rect Airfield = Rect.MinMaxRect(-200f, -150f, 330f, 3250f);

        bool holding, resetPending, joined;
        Renderer[] detailed = System.Array.Empty<Renderer>(), distant = System.Array.Empty<Renderer>();
        LightProbes probes;
        WorldOrigin origin;
        Camera[] cameras = new Camera[8];
        readonly System.Collections.Generic.List<Camera> noOcclusion = new System.Collections.Generic.List<Camera>();

        void OnEnable()
        {
            SceneManager.activeSceneChanged += OnActiveSceneChanged;
            if (damage != null) damage.CrashReset += OnCrashReset;
            Hold(SceneManager.GetActiveScene() == gameObject.scene);
            if (origin == null)
            {
                origin = gameObject.AddComponent<WorldOrigin>();
                origin.allowed = () => joined && !AtAirport && !SceneFlow.Busy;
            }
            origin.focus = flight != null ? flight.transform : null;
        }

        void OnDisable()
        {
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            if (damage != null) damage.CrashReset -= OnCrashReset;
            Hold(false);
        }

        // The Cockpit is the active scene only while no world is loaded.
        void OnActiveSceneChanged(Scene from, Scene to)
        {
            Hold(to == gameObject.scene);
            if (to != gameObject.scene) Join();
        }

        /// <summary>Stops time while there is no ground under the jet, so it neither falls nor drifts during the load.</summary>
        void Hold(bool hold)
        {
            if (hold == holding) return;
            holding = hold;
            Time.timeScale = hold ? 0f : 1f;
        }

        /// <summary>Makes one world of the two scenes: one sun, one sky, one layer of clouds, one set of ground colliders.</summary>
        void Join()
        {
            Scene airport = SceneManager.GetSceneByName(SceneFlow.Airport), terrain = SceneManager.GetSceneByName(SceneFlow.Terrain);
            if (joined || !airport.isLoaded || !terrain.isLoaded) return;
            joined = true;

            Transform copy = null;
            foreach (GameObject root in terrain.GetRootGameObjects())
            {
                if (root.GetComponent<EnvironmentLighting>() != null) root.SetActive(false);
                foreach (CloudLayer clouds in root.GetComponentsInChildren<CloudLayer>()) clouds.gameObject.SetActive(false);
                Transform found = root.transform.Find("World/Airport_Distant");
                if (found != null) copy = found;
            }
            var far = new System.Collections.Generic.List<Renderer>();
            if (copy != null)
            {
                foreach (Collider c in copy.GetComponentsInChildren<Collider>()) c.enabled = c.name == "Airfield_Grass";     // wheels roll on the detailed airport's pavement
                foreach (Renderer r in copy.GetComponentsInChildren<Renderer>()) if (r.name != "Airfield_Grass") far.Add(r);
            }
            distant = far.ToArray();

            var near = new System.Collections.Generic.List<Renderer>();
            foreach (GameObject root in airport.GetRootGameObjects())
            {
                Transform lawn = root.transform.Find("Layout/Grass");       // an endless flat lawn, from before there was a landscape around it
                if (lawn != null) lawn.gameObject.SetActive(false);
                foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true)) if (!r.TryGetComponent(out CloudLayer _)) near.Add(r);
            }
            detailed = near.ToArray();
            Draw(true);
            CombatKit.Equip(transform);
            FlightRadio.Home = new FlightRadio.Airfield { start = new Vector3(300f, 0f, 0f), heading = 0f, length = 3200f };      // AirportLayoutBuilder: RunwayX, RunwayStart, RunwayLength
            AirportHangars.Mark();
        }

        void Draw(bool airport)
        {
            AtAirport = airport;
            foreach (Renderer r in detailed) if (r != null) r.forceRenderingOff = !airport;
            foreach (Renderer r in distant) if (r != null) r.forceRenderingOff = airport;
            // The light probes and the occlusion data belong to places at the airport, which are elsewhere once the world is shifted.
            if (!airport) { probes = LightmapSettings.lightProbes; LightmapSettings.lightProbes = null; }
            else if (probes != null) { LightmapSettings.lightProbes = probes; probes = null; }
            if (airport) { foreach (Camera c in noOcclusion) if (c != null) c.useOcclusionCulling = true; noOcclusion.Clear(); }
        }

        void OnCrashReset() => resetPending = true;

        // Before physics, where transforms hold the physics pose: Restore moves everything.
        void FixedUpdate()
        {
            if (!joined || flight == null || SceneFlow.Busy) return;
            Vector3 p = WorldOrigin.True(flight.transform.position);
            float dx = Mathf.Max(Airfield.xMin - p.x, p.x - Airfield.xMax, 0f), dz = Mathf.Max(Airfield.yMin - p.z, p.z - Airfield.yMax, 0f);
            float away = Mathf.Sqrt(dx * dx + dz * dz);
            if (AtAirport && away > detailDistance) { Draw(false); AirportLeft?.Invoke(); }
            else if (!AtAirport && away < detailDistance - Margin) { WorldOrigin.Restore(); Draw(true); }
        }

        void Update()
        {
            SceneFlow flow = SceneFlow.Instance;
            if (flow == null || SceneFlow.Busy) return;
            if (resetPending)
            {
                resetPending = false;
                flow.RestartEnvironment(SceneFlow.Airport);
                return;
            }
            if (AtAirport) return;
            if (Camera.allCamerasCount > cameras.Length) cameras = new Camera[Camera.allCamerasCount];
            int n = Camera.GetAllCameras(cameras);
            for (int i = 0; i < n; i++) if (cameras[i].useOcclusionCulling) { cameras[i].useOcclusionCulling = false; noOcclusion.Add(cameras[i]); }
        }

        void OnDestroy() { if (probes != null) LightmapSettings.lightProbes = probes; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => AirportLeft = null;
    }
}
