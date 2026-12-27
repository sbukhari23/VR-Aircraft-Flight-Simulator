using System.Linq;
using AeroSimVR.EditorTools;
using AeroSimVR.Flight;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AeroSimVR.Tests
{
    /// <summary>Both jets as clean flying models: complete, no stores, both paints, crash effects without help from a scene.</summary>
    [TestFixture("FA18Inspired"), TestFixture("F22Inspired")]
    public sealed class FlyingOnlyTests
    {
        readonly string id; GameObject jet;
        public FlyingOnlyTests(string id) => this.id = id;
        [SetUp] public void Spawn() => jet = Object.Instantiate(AeroSimJetTools.FindJetPrefab(id));
        [TearDown] public void Clean() => Object.DestroyImmediate(jet);

        [Test]
        public void NothingIsMissingAndNothingHangsUnderTheWings()
        {
            Assert.That(jet.GetComponentsInChildren<Transform>(true).Sum(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject)), Is.Zero);
            Assert.That(jet.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Store_")).Select(t => t.name), Is.Empty);
            var fx = jet.GetComponentInChildren<CrashEffects>(true); Assert.That(fx.glowMaterial, Is.Not.Null); Assert.That(fx.smokeMaterial, Is.Not.Null); Assert.That(fx.explosionNear, Is.Not.Null); Assert.That(fx.explosionFar, Is.Not.Null);
        }

        [Test]
        public void EveryPaintChangesTheWholeJetAndBack()
        {
            var livery = jet.GetComponent<AircraftLivery>(); Assert.That(livery.paints.Length, Is.EqualTo(2));
            Material[] Worn() => jet.GetComponentsInChildren<MeshRenderer>(true).SelectMany(r => r.sharedMaterials).Where(m => livery.paints.Any(p => p.material == m)).ToArray();
            int parts = Worn().Length; Assert.That(parts, Is.GreaterThan(10)); Assert.That(Worn().Distinct().Single(), Is.EqualTo(livery.paints[0].material));
            livery.Selected = 1; Assert.That(Worn().Length, Is.EqualTo(parts)); Assert.That(Worn().Distinct().Single(), Is.EqualTo(livery.paints[1].material));
            Assert.That(livery.paints[1].material.GetTexture("_BaseMap"), Is.Not.Null.And.Not.EqualTo(livery.paints[0].material.GetTexture("_BaseMap")));
            livery.Selected = 0; Assert.That(Worn().Distinct().Single(), Is.EqualTo(livery.paints[0].material));
        }
    }
}
