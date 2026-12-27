using UnityEngine;

namespace FlightSim.Environments
{
    /// <summary>
    /// All painted outside parts of one jet as a single mesh, made by Flight Sim > Environment > Build Jet Skins.
    /// Every part is one bone, so flaps, rudders and the rest still move, but the jet needs one draw call instead of forty.
    /// </summary>
    public sealed class JetSkin : ScriptableObject
    {
        public Mesh mesh;
        [Tooltip("Where each part (bone) is, below the jet's root.")] public string[] paths;
        [Tooltip("The mesh each part had when the skin was built. If the model changed, the skin is not used.")] public Mesh[] sources;
        public int[] sourceVertices;
        [Tooltip("Size of the whole jet, with room for moving surfaces.")] public Bounds bounds;
    }
}
