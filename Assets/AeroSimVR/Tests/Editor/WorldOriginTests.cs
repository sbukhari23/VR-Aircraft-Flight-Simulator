using System.Collections.Generic;
using System.Linq;
using AeroSimVR.Combat;
using AeroSimVR.Mission;
using AeroSimVR.World;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AeroSimVR.Tests
{
    /// <summary>The world shift that keeps the cockpit steady far from base, and the start on foot in the hangar.</summary>
    public class WorldOriginTests
    {
        readonly List<GameObject> made = new();
        GameObject Make(string name, Vector3 p) { var g = new GameObject(name); g.transform.position = p; made.Add(g); return g; }

        [SetUp] public void Empty() { EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); WorldOrigin.Clear(); }
        [TearDown] public void Clean() { foreach (var g in made) if (g != null) Object.DestroyImmediate(g); made.Clear(); WorldOrigin.Clear(); CombatTarget.All.Clear(); Missile.All.Clear(); }

        [Test]
        public void HazeIsMeasuredByTrueDistance()
        {
            // Unity's own haze depends on the direction of view: far land came and went in a square with every turn of the head
            foreach (var f in System.IO.Directory.GetFiles("Assets/AeroSimVR/Shaders", "*.shader"))
            {
                string code = System.IO.File.ReadAllText(f); if (!code.Contains("MixFog") && !code.Contains("AeroClear")) continue;
                StringAssert.Contains("AeroFogFactor", code, f); StringAssert.DoesNotContain("ComputeFogFactor(", code, f);
            }
        }

        [Test]
        public void EverythingMovesTogetherAndTheTruePositionStays()
        {
            var jet = Make("Jet", new Vector3(20000, 1400, -9000)); var hill = Make("Hill", new Vector3(21000, 300, -9500));
            jet.AddComponent<Rigidbody>().interpolation = RigidbodyInterpolation.Interpolate;
            Vector3 apart = hill.transform.position - jet.transform.position, before = jet.transform.position, told = default;
            void Hear(Vector3 by) => told += by;
            WorldOrigin.Shifted += Hear;
            try
            {
                var by = new Vector3(-20 * WorldOrigin.Step, 0, 9 * WorldOrigin.Step);
                WorldOrigin.Move(by);
                Assert.That(told, Is.EqualTo(by));
                Assert.That(jet.transform.position, Is.EqualTo(before + by));
                Assert.That(hill.transform.position - jet.transform.position, Is.EqualTo(apart));
                Assert.That(WorldOrigin.True(jet.transform.position), Is.EqualTo(before));
                Assert.That(jet.transform.position.y, Is.EqualTo(1400f), "height is never shifted");
                Assert.That(jet.GetComponent<Rigidbody>().interpolation, Is.EqualTo(RigidbodyInterpolation.Interpolate));
                Assert.That((Vector3)Shader.GetGlobalVector("_AeroOrigin"), Is.EqualTo(WorldOrigin.Offset));
                WorldOrigin.Restore();
                Assert.That(jet.transform.position, Is.EqualTo(before)); Assert.That(WorldOrigin.Offset, Is.EqualTo(Vector3.zero));
            }
            finally { WorldOrigin.Shifted -= Hear; }
        }

        [Test]
        public void FlaresMoveWithTheWorld()
        {
            var f = Countermeasures.Drop(new Vector3(9000, 500, 0), Vector3.zero, Team.Friendly);
            WorldOrigin.Move(new Vector3(-8192, 0, 0));
            Assert.That(f.position, Is.EqualTo(new Vector3(808, 500, 0)));
            Countermeasures.Step(100f);
        }

        // Batched meshes are baked in place: one static object would stay behind when the island moves.
        [Test]
        public void NothingOnTheIslandIsStaticallyBatched()
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/AeroSimVR/Scenes/Sortie.unity");
            try
            {
                var fixedOnes = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).Where(t => (GameObjectUtility.GetStaticEditorFlags(t.gameObject) & StaticEditorFlags.BatchingStatic) != 0).Select(t => t.name).ToArray();
                Assert.That(fixedOnes, Is.Empty);
                var m = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<SortieManager>(true)).Single();
                Assert.That(m.hangarStands.Length, Is.EqualTo(m.aircraftPrefabs.Length)); Assert.That(m.walkStart, Is.Not.Null); Assert.That(m.ladder, Is.Not.Null);
                Assert.That(Vector3.Distance(m.hangarStands[0].position, m.hangarStands[1].position), Is.GreaterThan(18f), "wing tips must not touch");
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test]
        public void PilotWalksToAJetAndBoardsIt()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube); made.Add(floor); floor.transform.localScale = new Vector3(200, 1, 200); floor.transform.position = Vector3.down * .5f;
            var rigGo = Make("Rig", new Vector3(0, .5f, -30)); var rig = rigGo.AddComponent<XROrigin>();
            var cam = Make("Head", default); cam.transform.SetParent(rigGo.transform, false); cam.transform.localPosition = Vector3.up * 1.2f; rig.Camera = cam.AddComponent<Camera>();
            Physics.SyncTransforms();
            GameObject P(string id) => AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/AeroSimVR/Prefabs/Aircraft/{id}.prefab");
            var stands = new[] { "F22Inspired", "FA18Inspired" }.Select((id, i) => new HangarWalk.Stand { prefab = P(id), position = new Vector3(i * 22f, 1.76f, 0), rotation = Quaternion.Euler(0, 180, 0) }).ToArray();
            string boarded = null;
            var walk = HangarWalk.Begin(rig, rigGo.transform.position, Quaternion.identity, stands, null, null, s => boarded = s.prefab.name); made.Add(walk.gameObject);
            Physics.SyncTransforms();
            walk.Look(); Assert.That(walk.Near, Is.EqualTo(-1)); Assert.That(walk.Board(), Is.False);

            for (int i = 0; i < 400; i++) walk.Walk(Vector2.up, true, .02f);               // straight at the first jet
            walk.Look();
            Assert.That(walk.Near, Is.EqualTo(0)); Assert.That(rigGo.transform.position.y, Is.EqualTo(.5f).Within(.02f));
            Vector3 feet = cam.transform.position; feet.y = 0f;                            // slides along the nose, never into the jet
            Assert.That(Physics.CheckCapsule(feet + Vector3.up * .7f, feet + Vector3.up * 1.5f, .25f), Is.False);

            Vector3 eye = cam.transform.position; walk.Turn(90f);
            Assert.That(Vector3.Distance(eye, cam.transform.position), Is.LessThan(.001f), "turning must not move the head");
            for (int i = 0; i < 180; i++) walk.Walk(Vector2.up, true, .02f);               // and over to the second one
            walk.Look(); Assert.That(walk.Near, Is.EqualTo(1));
            Assert.That(walk.Board()); Assert.That(boarded, Is.EqualTo("FA18Inspired")); Assert.That(walk.Board(), Is.False, "once only");
        }
    }
}
