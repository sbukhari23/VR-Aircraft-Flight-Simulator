using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;

namespace FlightSim.Environments
{
    /// <summary>
    /// Sets how much the headset may blur the edges of the view to save GPU time. Unity's default level is 0 (off), even
    /// with the Foveated Rendering feature enabled. Dynamic foveation is on, so this is a maximum used only under load.
    /// </summary>
    static class QuestFoveation
    {
        const float Level = 0.5f;   // "Medium" on Quest: instrument text near the edges stays readable

        static readonly List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Start()
        {
            Apply();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;   // again later, in case the headset was not ready at start-up
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Apply();

        static void Apply()
        {
            SubsystemManager.GetSubsystems(displays);
            foreach (XRDisplaySubsystem display in displays) display.foveatedRenderingLevel = Level;
        }
    }
}
