using System.Collections.Generic;
using FlightSim.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace FlightSim.Environments
{
    /// <summary>
    /// Hides cockpit parts that are too small to see from where the player stands: switches, lamps and labels beyond 6 m,
    /// levers and panels beyond 20 m. They cast no shadows. Consoles, stick, throttle and pedals lie below the cockpit's edge
    /// and cannot be seen from the ground at all, so they go beyond 6 m whatever their size. The F/A-18 in the Cockpit scene has this saved
    /// (Flight Sim > Environment > Set Up Cockpit Detail Levels); a jet spawned by AircraftSelector gets it here.
    /// </summary>
    public static class CockpitDetail
    {
        public const string RootName = "CockpitDetailLOD";
        public const float QuestLodBias = 0.7f;      // Android quality level
        public const float TanHalfEye = 1.1106f;     // 96 degree eye

        /// <summary>
        /// Height (m, in the jet's space) below which nothing in the cockpit shows from the ground. Counted in pixels for both
        /// jets, 6.5 to 14 m away all around and without the canopy: the highest hidden part ends at 0.55, the lowest visible at 0.57.
        /// </summary>
        public const float EdgeHeight = 0.56f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register()
        {
            AircraftSelector.AircraftSpawned -= OnSpawned;
            AircraftSelector.AircraftSpawned += OnSpawned;
        }

        static void OnSpawned(GameObject jet) => Apply(jet);

        /// <summary>Adds the two detail levels to a jet and returns the parts they control. Does nothing if it has them.</summary>
        public static List<Renderer> Apply(GameObject jet)
        {
            var small = new List<Renderer>();
            var medium = new List<Renderer>();
            Transform cockpit = jet.transform.Find("Cockpit");
            if (cockpit == null || jet.transform.Find(RootName) != null) return small;

            foreach (Renderer r in cockpit.GetComponentsInChildren<Renderer>(true))
            {
                float size = r.GetComponent<TMP_Text>() != null ? 0f : r.bounds.size.magnitude;
                bool belowEdge = jet.transform.InverseTransformPoint(r.bounds.max).y < EdgeHeight;
                if (size >= 0.6f && !belowEdge) continue;
                (size < 0.15f || belowEdge ? small : medium).Add(r);
                if (size >= 0.6f) continue;   // big parts keep their shadow for the pilot
                r.shadowCastingMode = ShadowCastingMode.Off;   // a shadow-map pixel covers 1.5 cm: only a smudge, but one draw each
            }

            var root = new GameObject(RootName).transform;
            root.SetParent(jet.transform, false);
            root.localPosition = new Vector3(0f, 0.5f, 4.24f);   // middle of the cockpit
            HideBeyond(root, "Small", 6f, small);
            HideBeyond(root, "Medium", 20f, medium);
            small.AddRange(medium);
            return small;
        }

        static void HideBeyond(Transform root, string name, float distance, List<Renderer> parts)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            HideBeyond(go, distance, parts.ToArray());
        }

        /// <summary>One LOD level that disappears at about this distance on the Quest.</summary>
        public static void HideBeyond(GameObject go, float distance, Renderer[] renderers)
        {
            LODGroup group = go.GetComponent<LODGroup>();
            if (group == null) group = go.AddComponent<LODGroup>();
            const float size = 2f;
            group.SetLODs(new[] { new LOD(size * QuestLodBias / (2f * distance * TanHalfEye), renderers) });
            group.localReferencePoint = Vector3.zero;
            group.size = size;
        }
    }
}
