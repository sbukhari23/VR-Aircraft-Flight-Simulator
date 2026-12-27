using UnityEngine;

namespace FlightSim.Walkthrough
{
    /// <summary>
    /// "Go here / use this" marker: a bobbing downward arrow above the target and a pulsing ring around it.
    /// Motion is slow and small (it draws the eye without being distracting or causing discomfort).
    /// </summary>
    public sealed class WalkthroughBeacon : MonoBehaviour
    {
        Transform arrow, ring;
        Transform target;
        float arrowHeight, ringSize;
        Material material;

        public static WalkthroughBeacon Create(Transform parent, Material mat)
        {
            var go = new GameObject("WalkthroughBeacon");
            go.transform.SetParent(parent, false);
            var b = go.AddComponent<WalkthroughBeacon>();
            b.material = mat;
            b.Build();
            go.SetActive(false);
            return b;
        }

        void Build()
        {
            // Arrow: a cone made from a flattened, rotated cube pair would be heavy; a simple downward pyramid mesh is enough.
            arrow = new GameObject("Arrow").transform;
            arrow.SetParent(transform, false);
            var mf = arrow.gameObject.AddComponent<MeshFilter>();
            mf.sharedMesh = PyramidDown();
            Setup(arrow.gameObject.AddComponent<MeshRenderer>());

            ring = new GameObject("Ring").transform;
            ring.SetParent(transform, false);
            var rf = ring.gameObject.AddComponent<MeshFilter>();
            rf.sharedMesh = Ring(48, 0.42f, 0.5f);
            Setup(ring.gameObject.AddComponent<MeshRenderer>());
        }

        void Setup(MeshRenderer r)
        {
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        /// <summary>Points at a target. arrowAbove = height of the arrow above it (m); size = ring diameter (m).</summary>
        public void Show(Transform newTarget, float arrowAbove, float size, bool showRing = true)
        {
            target = newTarget;
            arrowHeight = arrowAbove;
            ringSize = size;
            ring.gameObject.SetActive(showRing);
            float s = Mathf.Clamp(size, 0.05f, 2f);
            arrow.localScale = Vector3.one * Mathf.Clamp(s * 0.5f, 0.03f, 0.35f); // small next to a switch, large over a pad
            gameObject.SetActive(target != null);
            LateUpdate();
        }

        public void Hide() { target = null; gameObject.SetActive(false); }

        void LateUpdate()
        {
            if (target == null) return;
            float t = Time.time;
            transform.position = target.position;
            arrow.position = target.position + Vector3.up * (arrowHeight + 0.05f * Mathf.Sin(t * 3f) * Mathf.Max(ringSize, 0.4f));
            arrow.rotation = Quaternion.Euler(0f, t * 60f, 0f);
            ring.position = target.position + Vector3.up * 0.03f;
            float pulse = 1f + 0.12f * Mathf.Sin(t * 4f);
            ring.localScale = new Vector3(ringSize * pulse, 1f, ringSize * pulse);
        }

        static Mesh PyramidDown()
        {
            var m = new Mesh { name = "BeaconArrow" };
            var v = new[] { new Vector3(0, 0, 0), new Vector3(-0.5f, 1, -0.5f), new Vector3(0.5f, 1, -0.5f), new Vector3(0.5f, 1, 0.5f), new Vector3(-0.5f, 1, 0.5f) };
            m.vertices = v;
            m.triangles = new[] { 0, 2, 1, 0, 3, 2, 0, 4, 3, 0, 1, 4, 1, 2, 3, 1, 3, 4 };
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        static Mesh Ring(int segments, float inner, float outer)
        {
            var m = new Mesh { name = "BeaconRing" };
            var v = new Vector3[segments * 2]; var tri = new int[segments * 12]; // both faces
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                v[i * 2] = d * inner; v[i * 2 + 1] = d * outer;
                int n = (i + 1) % segments, k = i * 6;
                tri[k] = i * 2; tri[k + 1] = n * 2; tri[k + 2] = i * 2 + 1;
                tri[k + 3] = i * 2 + 1; tri[k + 4] = n * 2; tri[k + 5] = n * 2 + 1;
                int b = segments * 6 + k; // back face (same triangles, reversed winding)
                tri[b] = tri[k]; tri[b + 1] = tri[k + 2]; tri[b + 2] = tri[k + 1];
                tri[b + 3] = tri[k + 3]; tri[b + 4] = tri[k + 5]; tri[b + 5] = tri[k + 4];
            }
            m.vertices = v; m.triangles = tri; m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }
    }
}
