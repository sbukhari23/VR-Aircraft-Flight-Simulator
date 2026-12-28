using AeroSimVR.World;
using UnityEngine;

namespace AeroSimVR.Combat
{
    /// <summary>
    /// Everything weapons need besides the jet: what draws and sounds the explosions, what moves the gun rounds, flares and
    /// chaff, and a practice range with something to shoot at. The island scene has these built in; flights from the airport
    /// get them from here (2026-12-27; before that the weapons counted down there without anything to see).
    /// </summary>
    public sealed class CombatKit : ScriptableObject
    {
        public Material glow, smoke;
        public AudioClip explosionNear, explosionFar, missileLaunch, thunder;
        [Tooltip("Targets near the airport.")]
        public GameObject range;

        /// <summary>Adds what the loaded scenes do not have yet. Call when the world is there.</summary>
        public static void Equip(Transform parent)
        {
            var kit = Resources.Load<CombatKit>("CombatKit");
            if (kit == null) return;
            if (CombatEffects.Instance == null)
            {
                var g = new GameObject("Combat"); g.SetActive(false); g.transform.SetParent(parent, false);
                var fx = g.AddComponent<CombatEffects>();
                fx.glowMaterial = kit.glow; fx.smokeMaterial = kit.smoke; fx.explosionNear = kit.explosionNear; fx.explosionFar = kit.explosionFar; fx.missileLaunch = kit.missileLaunch; fx.thunder = kit.thunder;
                g.AddComponent<GunFire>(); g.AddComponent<Countermeasures>();
                g.SetActive(true);
            }
            if (kit.range != null && WorldTerrain.Current != null && FindAnyObjectByType<PracticeRange>() == null) Instantiate(kit.range, -WorldOrigin.Offset, Quaternion.identity).name = kit.range.name;
        }
    }
}
