using System.Collections;
using System.Collections.Generic;
using AeroSimVR.Flight;
using UnityEngine;

namespace AeroSimVR.Mission
{
    /// <summary>A hangar where a parked jet can be rearmed, repaired or exchanged (2026-12-27). It moves with the world like every other object.</summary>
    public sealed class ServicePoint : MonoBehaviour
    {
        [Min(5)] public float radius = 60f;
        [Tooltip("Inside of the hangar around this point (half width, half depth in m); its forward axis points out of the doors.")] public Vector2 inside;
        [Tooltip("Where jets stand in the hangar, in the axes of this point.")] public Vector3[] stands = System.Array.Empty<Vector3>();
        static readonly List<ServicePoint> all = new();

        void OnEnable() { if (!all.Contains(this)) all.Add(this); }
        void OnDisable() => all.Remove(this);

        public static ServicePoint Put(Transform parent, Vector3 at, float radius)
        {
            var p = new GameObject("Service Point").AddComponent<ServicePoint>(); p.transform.SetParent(parent, true); p.transform.position = at; p.radius = radius;
            if (!all.Contains(p)) all.Add(p);       // OnEnable does not run in edit mode
            return p;
        }

        /// <summary>Which way the doors are, how large the hangar is and where its jets stand (world positions).</summary>
        public ServicePoint Hangar(Quaternion outward, Vector2 halfInside, params Vector3[] at)
        {
            transform.rotation = outward; inside = halfInside; stands = System.Array.ConvertAll(at, transform.InverseTransformPoint);
            return this;
        }

        /// <summary>True if a jet standing here is at a hangar.</summary>
        public static bool Near(Vector3 at) => At(at) != null;

        static ServicePoint At(Vector3 at)
        {
            ServicePoint best = null; float nearest = float.MaxValue;
            foreach (var p in all)
            {
                if (p == null) continue;
                float d = Vector2.Distance(new Vector2(p.transform.position.x, p.transform.position.z), new Vector2(at.x, at.z));
                if (d < p.radius && d < nearest) { nearest = d; best = p; }
            }
            return best;
        }

        /// <summary>
        /// The ground crew turns a jet that was taxied into a hangar nose first (2026-12-28; it cannot roll backwards): it then stands on
        /// a stand of the hangar with the nose to the doors. In front of the doors it is turned on the spot, if there is room. Called while
        /// the picture is dark, as the pilot climbs out. True if the jet was moved.
        /// </summary>
        public static bool TurnOut(GameObject jet)
        {
            Transform t = jet.transform; ServicePoint p = At(t.position); if (p == null || p.stands.Length == 0) return false;
            Vector3 nose = Vector3.ProjectOnPlane(t.forward, Vector3.up); float turn = Vector3.SignedAngle(nose, p.transform.forward, Vector3.up);
            Vector3 local = p.transform.InverseTransformPoint(t.position), to = t.position;
            bool within = Mathf.Abs(local.x) < p.inside.x && Mathf.Abs(local.z) < p.inside.y + 8f;            // half in the doors counts
            if (Mathf.Abs(turn) < (within ? 50f : 120f)) return false;                                       // it can roll out by itself
            Quaternion heading = Quaternion.AngleAxis(turn, Vector3.up) * t.rotation;
            if (within)
            {
                float best = float.MaxValue;
                foreach (var s in p.stands) { Vector3 at = p.transform.TransformPoint(s); float d = (at - t.position).sqrMagnitude; if (d < best) { best = d; to = new Vector3(at.x, t.position.y, at.z); } }
            }
            else
                foreach (var c in Physics.OverlapBox(to + Vector3.up * 0.6f, new Vector3(7.5f, 1.2f, 10f), Quaternion.LookRotation(p.transform.forward), ~0, QueryTriggerInteraction.Ignore))
                    if (!c.transform.IsChildOf(t)) return false;
            if (Application.isPlaying && jet.TryGetComponent(out AircraftDamage damage) && damage.enabled) p.StartCoroutine(Rest(damage));
            t.SetPositionAndRotation(to, heading);
            if (jet.TryGetComponent(out Rigidbody body)) { body.position = to; body.rotation = heading; if (!body.isKinematic) body.linearVelocity = body.angularVelocity = Vector3.zero; }
            Physics.SyncTransforms();
            Debug.Log($"[AeroSim] {jet.name} turned to the doors of {p.name}.");
            return true;
        }

        /// <summary>A jet that is carried somewhere else would count that as hundreds of g.</summary>
        static IEnumerator Rest(AircraftDamage damage)
        {
            damage.enabled = false; yield return new WaitForSeconds(0.25f);
            if (damage != null) damage.enabled = true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => all.Clear();
    }
}
