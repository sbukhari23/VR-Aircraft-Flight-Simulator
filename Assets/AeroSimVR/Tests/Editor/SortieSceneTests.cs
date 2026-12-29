using System.Linq;
using AeroSimVR.Combat;
using AeroSimVR.Flight;
using AeroSimVR.Mission;
using AeroSimVR.World;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AeroSimVR.Tests
{
    /// <summary>The generated sortie scene is complete, and regressions found while play-testing it stay fixed.</summary>
    public class SortieSceneTests
    {
        const string ScenePath = "Assets/AeroSimVR/Scenes/Sortie.unity";

        [Test]
        public void SceneIsCompleteAndInTheBuild()
        {
            Assert.That(EditorBuildSettings.scenes.Any(s => s.path == ScenePath && s.enabled), "returning to the menu reloads the scene by name");
            var scene = EditorSceneManager.OpenPreviewScene(ScenePath);
            try
            {
                var roots = scene.GetRootGameObjects(); T One<T>() where T : Component => roots.SelectMany(r => r.GetComponentsInChildren<T>(true)).Single();
                Assert.That(roots.SelectMany(r => r.GetComponentsInChildren<Component>(true)).Count(c => c == null), Is.Zero, "missing scripts");
                var m = One<SortieManager>(); Assert.That(m.aircraftPrefabs.Select(p => p.name), Is.EquivalentTo(new[] { "F22Inspired", "FA18Inspired" }));
                Assert.That(m.weather, Is.Not.Null); Assert.That(m.director, Is.Not.Null); Assert.That(m.menu, Is.Not.Null); Assert.That(m.origin, Is.Not.Null); Assert.That(m.previewSpot, Is.Not.Null);
                Assert.That(m.director.radio, Is.Not.Null); Assert.That(m.director.wingmanPrefab, Is.Not.Null); Assert.That(m.director.banditPrefab, Is.Not.Null);
                Assert.That(m.director.strikeTargets.Length, Is.GreaterThanOrEqualTo(5)); Assert.That(m.director.samSites.Length, Is.GreaterThanOrEqualTo(2));
                Assert.That(One<WorldTerrain>().canyonRoute.Length, Is.GreaterThan(200));
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test]
        public void ParkedPreviewJetHasNoScripts()      // its scripts used to seat the player in the parked jet
        {
            foreach (var id in new[] { "F22Inspired", "FA18Inspired" })
            {
                var t = SortieManager.VisualCopy(AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/AeroSimVR/Prefabs/Aircraft/{id}.prefab").transform, null);
                try { Assert.That(t.GetComponentsInChildren<MonoBehaviour>(true), Is.Empty); Assert.That(t.GetComponentsInChildren<Rigidbody>(true), Is.Empty); Assert.That(t.GetComponentsInChildren<MeshRenderer>(true).Length, Is.GreaterThan(20)); }
                finally { Object.DestroyImmediate(t.gameObject); }
            }
        }

        [Test]
        public void GuidedWeaponsMoveOnToATargetNobodyIsShootingAt()
        {
            CombatTarget.All.Clear(); Missile.All.Clear(); var made = new System.Collections.Generic.List<GameObject>();
            try
            {
                CombatTarget Ground(Vector3 p) { var g = new GameObject("G"); made.Add(g); g.transform.position = p; var t = g.AddComponent<CombatTarget>(); t.team = Team.Hostile; t.airborne = false; t.Initialise(); return t; }
                var jet = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AeroSimVR/Prefabs/Aircraft/F22Inspired.prefab"), new Vector3(0, 3000, 0), Quaternion.identity); made.Add(jet);
                var sys = jet.GetComponent<AircraftSystems>(); sys.hotStart = true; var f = jet.GetComponent<FlightModel>(); f.Initialise(); sys.StartAirborne(); f.Step(0.02f);
                jet.GetComponent<CombatTarget>().Initialise(); var w = jet.GetComponent<WeaponSystem>(); w.Initialise(); w.Select(Weapon.SmallBomb);
                var a = Ground(new Vector3(0, 0, 6000)); var b = Ground(new Vector3(500, 0, 6000)); int start = w.smallBombs; Assert.That(start, Is.EqualTo(8), "GBU-39 of the mixed load");
                void Run(float s) { for (float t = 0; t < s; t += 0.02f) w.Step(0.02f); }
                Run(5f); Assert.That(w.Locked); Assert.That(w.Target, Is.EqualTo(a)); Assert.That(w.InBasket, "a bomb only leaves with the diamond in the middle circle"); Assert.That(w.FireMissile()); Run(1f);
                Assert.That(w.smallBombs, Is.EqualTo(start - 1)); Assert.That(w.Target, Is.EqualTo(b));
            }
            finally { foreach (var m in Missile.All.ToArray()) if (m != null) Object.DestroyImmediate(m.gameObject); foreach (var g in made) Object.DestroyImmediate(g); CombatTarget.All.Clear(); Missile.All.Clear(); }
        }
    }
}
