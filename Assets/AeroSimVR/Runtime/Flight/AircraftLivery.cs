using System;
using UnityEngine;

namespace AeroSimVR.Flight
{
    /// <summary>Paint schemes of the jet. Choose one in the Inspector, or set <see cref="Selected"/> from a menu. Every renderer that wears
    /// one of the listed materials gets the chosen one, so parts that break off keep their paint.</summary>
    [ExecuteAlways]
    public sealed class AircraftLivery : MonoBehaviour
    {
        [Serializable] public sealed class Paint { public string name = ""; public Material material; }
        public Paint[] paints = Array.Empty<Paint>();
        [SerializeField] int selected;

        public int Selected { get => selected; set { selected = value; Apply(); } }

        void OnEnable() => Apply();
#if UNITY_EDITOR
        void OnValidate() { if (isActiveAndEnabled && gameObject.scene.IsValid()) Apply(); }
#endif

        public void Apply()
        {
            if (paints.Length == 0) return;
            selected = Mathf.Clamp(selected, 0, paints.Length - 1); var to = paints[selected].material; if (to == null) return;
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                var m = r.sharedMaterials; bool changed = false;
                for (int i = 0; i < m.Length; i++) if (m[i] != null && m[i] != to && Array.Exists(paints, p => p.material == m[i])) { m[i] = to; changed = true; }
                if (changed) r.sharedMaterials = m;
            }
        }
    }
}
