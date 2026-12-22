using UnityEngine;
using UnityEngine.Rendering;

namespace FlightSim.Environments
{
    /// <summary>
    /// The baked light of one scene at one time of day. Every bake of a scene shares the same lightmap layout, so
    /// changing the time of day only swaps textures and probe values. Written by the Bake Airport Lighting menu item.
    /// </summary>
    public sealed class BakedLighting : ScriptableObject
    {
        public Texture2D[] lightmaps = new Texture2D[0];
        [Tooltip("Surroundings seen in the canopy at the parking spot.")]
        public Texture canopyReflection;
        [SerializeField, HideInInspector] float[] probes = new float[0];   // 27 numbers per light probe

        public int ProbeCount => probes.Length / 27;

        public void StoreProbes(SphericalHarmonicsL2[] source)
        {
            probes = new float[source.Length * 27];
            for (int i = 0; i < probes.Length; i++) probes[i] = source[i / 27][i % 27 / 9, i % 9];
        }

        public SphericalHarmonicsL2[] LoadProbes()
        {
            var result = new SphericalHarmonicsL2[ProbeCount];
            for (int i = 0; i < probes.Length; i++) result[i / 27][i % 27 / 9, i % 9] = probes[i];
            return result;
        }
    }
}
