using UnityEngine;

namespace FlightSim.Environments
{
    /// <summary>One time of day: sun, sky, ambient light, haze and reflections. Shared by the Airport and Terrain scenes.</summary>
    [CreateAssetMenu(menuName = "Flight Sim/Lighting Look")]
    public sealed class LightingLook : ScriptableObject
    {
        [Header("Sun")]
        public Vector3 sunAngles = new Vector3(50f, 330f, 0f);
        public Color sunColor = Color.white;
        public float sunIntensity = 1f;

        [Header("Sky and ambient")]
        public Material sky;
        public Color ambientSky = Color.grey, ambientEquator = Color.grey, ambientGround = Color.grey;
        [Tooltip("Pre-rendered picture of this sky, so nothing has to be captured on the headset.")]
        public Texture reflection;

        [Header("Haze")]
        public Color fogColor = Color.grey;
        public float fogStart = 20000f;
        public float fogEnd = 100000f;

        [Header("Buildings")]
        public bool litWindows;
    }
}
