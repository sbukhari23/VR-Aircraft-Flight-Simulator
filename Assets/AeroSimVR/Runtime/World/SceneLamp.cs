using System.Collections.Generic;
using UnityEngine;

namespace AeroSimVR.World
{
    /// <summary>
    /// A spot lamp for the project's terrain, scenery and runway shaders (Shaders/AeroLamps.hlsl), shining along +Z. The first
    /// four active lamps are published to the shaders each frame; lamps further from the camera than their view distance
    /// leave their place to others.
    /// </summary>
    [ExecuteAlways]
    public sealed class SceneLamp : MonoBehaviour
    {
        public const int Max = 4;
        public Color colour = Color.white;
        [Min(0f)] public float intensity = 4f;
        [Min(1f)] public float range = 300f;
        [Range(1f, 89f)] public float outerAngle = 22f, innerAngle = 6f;
        [Tooltip("Only shines at night (floodlights).")] public bool nightOnly;
        [Min(10f)] public float viewDistance = 3000f;
        [Tooltip("Lamps with a higher priority are published first.")] public int priority;

        static readonly List<SceneLamp> lamps = new();
        static readonly Vector4[] pos = new Vector4[Max], dir = new Vector4[Max], col = new Vector4[Max];
        static readonly int IdPos = Shader.PropertyToID("_AeroLampPos"), IdDir = Shader.PropertyToID("_AeroLampDir"), IdCol = Shader.PropertyToID("_AeroLampCol"), IdCount = Shader.PropertyToID("_AeroLampCount");

        /// <summary>Lamps sent to the shaders in the last update.</summary>
        public static int Published { get; private set; }

        void OnEnable() { lamps.Add(this); lamps.Sort((a, b) => b.priority.CompareTo(a.priority)); }
        void OnDisable() { lamps.Remove(this); if (lamps.Count == 0) Publish(); }
        void LateUpdate() { if (lamps.Count > 0 && lamps[0] == this) Publish(); }

        public static void Publish()
        {
            int n = 0; var cam = Camera.main;
            foreach (var l in lamps)
            {
                if (n == Max) break;
                if (l == null || (l.nightOnly && !DayNight.IsNight)) continue;
                Transform t = l.transform;
                if (cam != null && (cam.transform.position - t.position).sqrMagnitude > l.viewDistance * l.viewDistance) continue;
                Vector3 p = t.position, d = t.forward; Color c = l.colour.linear * l.intensity;
                pos[n] = new Vector4(p.x, p.y, p.z, l.range);
                dir[n] = new Vector4(d.x, d.y, d.z, Mathf.Cos(l.outerAngle * Mathf.Deg2Rad));
                col[n] = new Vector4(c.r, c.g, c.b, Mathf.Cos(Mathf.Min(l.innerAngle, l.outerAngle - 0.5f) * Mathf.Deg2Rad));
                n++;
            }
            Published = n;
            Shader.SetGlobalVectorArray(IdPos, pos); Shader.SetGlobalVectorArray(IdDir, dir); Shader.SetGlobalVectorArray(IdCol, col); Shader.SetGlobalFloat(IdCount, n);
        }
    }
}
