using System.Collections.Generic;
using UnityEngine;

namespace AeroSimVR.Mission
{
    /// <summary>A hangar where a parked jet can be rearmed, repaired or exchanged (2026-12-27). It moves with the world like every other object.</summary>
    public sealed class ServicePoint : MonoBehaviour
    {
        [Min(5)] public float radius = 60f;
        static readonly List<ServicePoint> all = new();

        void OnEnable() { if (!all.Contains(this)) all.Add(this); }
        void OnDisable() => all.Remove(this);

        public static ServicePoint Put(Transform parent, Vector3 at, float radius)
        {
            var p = new GameObject("Service Point").AddComponent<ServicePoint>(); p.transform.SetParent(parent, true); p.transform.position = at; p.radius = radius;
            return p;
        }

        /// <summary>True if a jet standing here is at a hangar.</summary>
        public static bool Near(Vector3 at)
        {
            foreach (var p in all) if (p != null && Vector2.Distance(new Vector2(p.transform.position.x, p.transform.position.z), new Vector2(at.x, at.z)) < p.radius) return true;
            return false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => all.Clear();
    }
}
