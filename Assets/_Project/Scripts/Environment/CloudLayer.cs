using UnityEngine;

namespace FlightSim.Environments
{
    /// <summary>
    /// Keeps the cloud mesh sorted from far to near, so nearer clouds are drawn over farther ones. All clouds stay one draw
    /// call. Clouds are far away and move little against each other, so sorting twice a second is enough.
    /// </summary>
    [RequireComponent(typeof(MeshFilter))]
    public sealed class CloudLayer : MonoBehaviour
    {
        const float Interval = 0.5f;

        Mesh mesh;
        Vector3[] centres;
        float[] distances;
        int[] order;
        ushort[] indices;
        float next;

        void Start()
        {
            mesh = GetComponent<MeshFilter>().mesh;   // own copy: the asset stays as it is
            mesh.MarkDynamic();
            Vector3[] vertices = mesh.vertices;
            int count = vertices.Length / 4;
            centres = new Vector3[count];
            distances = new float[count];
            order = new int[count];
            indices = new ushort[count * 6];
            for (int i = 0; i < count; i++) centres[i] = vertices[i * 4];
        }

        void OnDestroy() { if (mesh != null) Destroy(mesh); }

        void LateUpdate()
        {
            if (Time.unscaledTime < next) return;
            Camera player = Camera.main;
            if (player == null) return;
            next = Time.unscaledTime + Interval;
            Sort(transform.InverseTransformPoint(player.transform.position));
        }

        void Sort(Vector3 eye)
        {
            for (int i = 0; i < order.Length; i++)
            {
                order[i] = i;
                distances[i] = -(centres[i] - eye).sqrMagnitude;
            }
            System.Array.Sort(distances, order);
            for (int i = 0; i < order.Length; i++)
            {
                int v = order[i] * 4, t = i * 6;
                indices[t] = (ushort)v; indices[t + 1] = (ushort)(v + 1); indices[t + 2] = (ushort)(v + 2);
                indices[t + 3] = (ushort)v; indices[t + 4] = (ushort)(v + 2); indices[t + 5] = (ushort)(v + 3);
            }
            mesh.SetTriangles(indices, 0, false);
        }
    }
}
