using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FlightSim.Core
{
    /// <summary>
    /// Scene transitions (report §2.3). Menus load as single scenes. The simulation keeps the Cockpit scene loaded
    /// additively while Airport or Terrain loads asynchronously behind a fade. If a scene cannot load, the last
    /// good SessionState is restored and the flow returns to the last scene that worked (or the Main Menu).
    /// SessionState saves itself on every active-scene change.
    /// </summary>
    public sealed class SceneFlow : MonoBehaviour
    {
        public const string MainMenu = "MainMenu";
        public const string SelectionMenu = "SelectionMenu";
        public const string Cockpit = "Cockpit";
        public const string Airport = "Airport";
        public const string Terrain = "Terrain";

        public static SceneFlow Instance { get; private set; }
        public static bool Busy => Instance != null && Instance.busy;

        const int SettleFrames = 4;

        [Tooltip("Seconds for each half of the fade.")]
        public float fadeSeconds = 0.4f;

        bool busy;
        string currentEnvironment;   // Airport or Terrain while in the simulation
        ScreenFader fader;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Bootstrap()
        {
            if (Instance != null) return;
            new GameObject("[SceneFlow]").AddComponent<SceneFlow>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            fader = gameObject.AddComponent<ScreenFader>();
        }

        // ---------- Public API ----------

        /// <summary>Loads a menu (or any scene) on its own, replacing everything.</summary>
        public void GoTo(string scene)
        {
            if (!busy) StartCoroutine(LoadSingle(scene));
        }

        /// <summary>Enters or moves within the simulation: Cockpit stays loaded, the environment is swapped.</summary>
        public void EnterEnvironment(string environment)
        {
            if (!busy) StartCoroutine(LoadEnvironment(environment));
        }

        /// <summary>Starts again in this environment with a fresh Cockpit scene (e.g. a new jet after a crash).</summary>
        public void RestartEnvironment(string environment)
        {
            if (!busy) StartCoroutine(LoadEnvironment(environment, true));
        }

        public string CurrentEnvironment => currentEnvironment;

        // ---------- Internals ----------

        IEnumerator LoadSingle(string scene)
        {
            busy = true;
            yield return fader.Fade(1f, fadeSeconds);
            if (!CanLoad(scene)) { yield return Recover(scene); yield break; }

            var op = SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
            if (op == null) { yield return Recover(scene); yield break; }
            while (!op.isDone) yield return null;
            currentEnvironment = null;

            yield return fader.Fade(0f, fadeSeconds);
            busy = false;
        }

        IEnumerator LoadEnvironment(string environment, bool freshCockpit = false)
        {
            busy = true;
            yield return fader.Fade(1f, fadeSeconds);
            if (!CanLoad(environment) || !CanLoad(Cockpit)) { yield return Recover(environment); yield break; }

            // Coming from a menu, or restarting: start fresh with the Cockpit as the base scene.
            if (freshCockpit || !SceneManager.GetSceneByName(Cockpit).isLoaded)
            {
                var c = SceneManager.LoadSceneAsync(Cockpit, LoadSceneMode.Single);
                if (c == null) { yield return Recover(environment); yield break; }
                while (!c.isDone) yield return null;
                currentEnvironment = null;
            }

            // Unload the previous environment (keep the Cockpit).
            if (!string.IsNullOrEmpty(currentEnvironment) && currentEnvironment != environment
                && SceneManager.GetSceneByName(currentEnvironment).isLoaded)
            {
                SceneManager.SetActiveScene(SceneManager.GetSceneByName(Cockpit));
                var u = SceneManager.UnloadSceneAsync(currentEnvironment);
                while (u != null && !u.isDone) yield return null;
            }

            // Load the new environment additively and make it active (lighting/sky come from it).
            var env = SceneManager.GetSceneByName(environment);
            if (!env.isLoaded)
            {
                var op = SceneManager.LoadSceneAsync(environment, LoadSceneMode.Additive);
                if (op == null) { yield return Recover(environment); yield break; }
                while (!op.isDone) yield return null;
                env = SceneManager.GetSceneByName(environment);
            }
            SceneManager.SetActiveScene(env);
            currentEnvironment = environment;

            // The first frames of a new world are slow (terrain, lighting). Stay black until they are over.
            for (int i = 0; i < SettleFrames; i++) yield return null;

            yield return fader.Fade(0f, fadeSeconds);
            busy = false;
        }

        IEnumerator Recover(string failedScene)
        {
            Debug.LogWarning("[SceneFlow] Could not load '" + failedScene + "'. Restoring last good state.");
            string target = MainMenu;
            var session = SessionState.Instance;
            if (session != null && session.RestoreLastGood())
            {
                string last = session.Data.lastScene;
                // Cockpit is only active briefly during an environment swap; it is never a destination on its own.
                if (last == Cockpit) last = !string.IsNullOrEmpty(currentEnvironment) ? currentEnvironment : Airport;
                if (!string.IsNullOrEmpty(last) && last != failedScene && CanLoad(last)) target = last;
            }
            if (target == Airport || target == Terrain)
            {
                yield return LoadEnvironment(target);   // rebuilds Cockpit + environment, fades back in
                yield break;
            }
            if (CanLoad(target) && SceneManager.GetActiveScene().name != target)
            {
                var op = SceneManager.LoadSceneAsync(target, LoadSceneMode.Single);
                while (op != null && !op.isDone) yield return null;
            }
            currentEnvironment = null;
            yield return fader.Fade(0f, fadeSeconds);
            busy = false;
        }

        static bool CanLoad(string scene) => !string.IsNullOrEmpty(scene) && Application.CanStreamedLevelBeLoaded(scene);
    }
}
