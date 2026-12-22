#if UNITY_EDITOR
using FlightSim.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FlightSim.Environments
{
    /// <summary>
    /// Editor only: the jet and player live in the Cockpit scene, so pressing Play with Airport, Terrain or Cockpit open
    /// enters the simulation through SceneFlow, as the menus do.
    /// </summary>
    static class PlayFromEnvironment
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Enter()
        {
            string scene = SceneManager.GetActiveScene().name;
            if (SceneFlow.Instance == null || SceneManager.sceneCount > 1) return;
            if (scene == SceneFlow.Cockpit) scene = SceneFlow.Airport;
            if (scene == SceneFlow.Airport || scene == SceneFlow.Terrain) SceneFlow.Instance.EnterEnvironment(scene);
        }
    }
}
#endif
