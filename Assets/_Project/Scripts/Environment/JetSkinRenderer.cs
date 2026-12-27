using AeroSimVR.Flight;
using AeroSimVR.XR;
using FlightSim.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FlightSim.Environments
{
    /// <summary>
    /// Draws the outside of a jet as one object (see <see cref="JetSkin"/>). The original parts stay in place and keep working,
    /// they are only not drawn. A damaged or torn-off part leaves the skin and is drawn by its own renderer again, so scorched,
    /// bent and loose parts look as before. The jet prefabs are not changed: jets get this when the Cockpit scene loads.
    /// </summary>
    public sealed class JetSkinRenderer : MonoBehaviour
    {
        public const string ObjectName = "JetSkin";

        Transform[] bones;
        MeshRenderer[] originals;
        BreakablePart[] parts;     // null for parts that cannot break
        bool[] loose;
        SkinnedMeshRenderer skin;
        Transform nowhere;         // a bone of size zero hides a part of the skin

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            AircraftSelector.AircraftSpawned -= OnSpawned;
            AircraftSelector.AircraftSpawned += OnSpawned;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != SceneFlow.Cockpit) return;
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (CockpitPilotRig rig in root.GetComponentsInChildren<CockpitPilotRig>()) Apply(rig.gameObject);
        }

        static void OnSpawned(GameObject jet) => Apply(jet);

        /// <summary>Gives the jet its skin. Returns null, and leaves the jet as it is, if there is none that fits.</summary>
        public static JetSkinRenderer Apply(GameObject jet)
        {
            Transform old = jet.transform.Find(ObjectName);
            if (old != null) return old.GetComponent<JetSkinRenderer>();
            JetSkin data = Resources.Load<JetSkin>("JetSkins/" + jet.name.Replace("(Clone)", ""));
            if (data == null || data.mesh == null) return null;

            int count = data.paths.Length;
            var bones = new Transform[count];
            var originals = new MeshRenderer[count];
            for (int i = 0; i < count; i++)
            {
                bones[i] = jet.transform.Find(data.paths[i]);
                MeshFilter filter = bones[i] != null ? bones[i].GetComponent<MeshFilter>() : null;
                if (filter == null || filter.sharedMesh != data.sources[i] || filter.sharedMesh.vertexCount != data.sourceVertices[i] || !filter.TryGetComponent(out originals[i]))
                {
                    Debug.LogWarning("[JetSkin] " + jet.name + " has changed (" + data.paths[i] + "). Run Flight Sim > Environment > Build Jet Skins. Until then its parts are drawn one by one.");
                    return null;
                }
            }

            var go = new GameObject(ObjectName) { layer = originals[0].gameObject.layer };
            go.transform.SetParent(jet.transform, false);
            var result = go.AddComponent<JetSkinRenderer>();
            result.SetUp(data, bones, originals);
            return result;
        }

        void SetUp(JetSkin data, Transform[] partBones, MeshRenderer[] partRenderers)
        {
            bones = partBones;
            originals = partRenderers;
            parts = new BreakablePart[bones.Length];
            loose = new bool[bones.Length];
            for (int i = 0; i < bones.Length; i++) parts[i] = bones[i].GetComponentInParent<BreakablePart>(true);

            nowhere = new GameObject("Hidden").transform;
            nowhere.SetParent(transform, false);
            nowhere.localScale = Vector3.zero;

            skin = gameObject.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh = data.mesh;
            skin.bones = bones;
            skin.rootBone = transform;
            skin.localBounds = data.bounds;
            skin.quality = SkinQuality.Bone1;
            skin.skinnedMotionVectors = false;
            skin.sharedMaterial = originals[0].sharedMaterial;
            skin.renderingLayerMask = originals[0].renderingLayerMask;
            foreach (MeshRenderer r in originals) r.forceRenderingOff = true;   // "enabled" stays free for the jet's own scripts
        }

        void LateUpdate()
        {
            if (skin == null) return;
            bool changed = false;
            for (int i = 0; i < bones.Length; i++)
            {
                bool now = bones[i] == null || (parts[i] != null && (parts[i].Separated || parts[i].Health < 1f));
                if (now == loose[i]) continue;
                loose[i] = now;
                if (originals[i] != null) originals[i].forceRenderingOff = !now;
                changed = true;
            }
            if (changed)
            {
                var shown = new Transform[bones.Length];
                for (int i = 0; i < bones.Length; i++) shown[i] = loose[i] ? nowhere : bones[i];
                skin.bones = shown;
            }
            // Follow the livery.
            if (originals[0] != null && skin.sharedMaterial != originals[0].sharedMaterial) skin.sharedMaterial = originals[0].sharedMaterial;
        }

        void OnDestroy()
        {
            if (originals == null) return;
            foreach (MeshRenderer r in originals) if (r != null) r.forceRenderingOff = false;
        }
    }
}
