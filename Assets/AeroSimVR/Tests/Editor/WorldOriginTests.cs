using System.Collections.Generic;
using System.Linq;
using AeroSimVR.World;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AeroSimVR.Tests
{
    /// <summary>The world shift that keeps the cockpit steady far from base.</summary>
    public class WorldOriginTests
    {
        readonly List<GameObject> made = new();
        GameObject Make(string name, Vector3 p) { var g = new GameObject(name); g.transform.position = p; made.Add(g); return g; }

        [SetUp] public void Empty() { EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); WorldOrigin.Clear(); }
        [TearDown] public void Clean() { foreach (var g in made) if (g != null) Object.DestroyImmediate(g); made.Clear(); WorldOrigin.Clear(); }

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

    }
}
