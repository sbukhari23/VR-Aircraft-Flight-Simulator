using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using AeroSimVR.Mission;
using NUnit.Framework;
using UnityEngine;

namespace AeroSimVR.Tests
{
    public sealed class RadioTests
    {
        static RadioKit Kit => Resources.Load<RadioKit>("RadioKit");

        [Test]
        public void EveryLineHasASpeakerATextAndASound()
        {
            Assert.That(Kit, Is.Not.Null); Assert.That(Kit.textMaterial, Is.Not.Null); Assert.That(Kit.lines.Select(l => l.id), Is.Unique);
            foreach (var l in Kit.lines) { Assert.That(l.clip, Is.Not.Null, l.id); Assert.That(l.text, Is.Not.Empty, l.id); Assert.That(l.speaker, Is.Not.Empty, l.id); Assert.That(l.clip.length, Is.InRange(0.2f, 10f), l.id); }
        }

        [Test]
        public void EveryLineTheCodeAsksForExists()
        {
            var said = new[] { "FlightRadio", "MissionDirector", "RadioChannel" }.SelectMany(f => Regex.Matches(File.ReadAllText($"Assets/AeroSimVR/Runtime/Mission/{f}.cs"), "\"((?:lead|tower|wing|lh|range|s)_[a-z0-9_]+)\"").Select(m => m.Groups[1].Value)).Distinct().ToList();
            Assert.That(said.Count, Is.GreaterThan(45));
            foreach (var id in said.Except(new[] { "wing_sam", "wing_radar", "wing_heat", "lead_splash" })) Assert.That(Kit.IndexOf(id), Is.GreaterThanOrEqualTo(0), id);
            foreach (var id in new[] { "wing_sam", "wing_radar", "wing_heat" }.SelectMany(s => new[] { s + "_l", s + "_r" }).Concat(Enumerable.Range(1, 6).Select(i => "lead_splash" + i)).Concat(Enumerable.Range(1, 8).Select(i => "amb_" + i))) Assert.That(Kit.IndexOf(id), Is.GreaterThanOrEqualTo(0), id);
        }

        [Test]
        public void ControllerCallsPositionAndAspect()
        {
            Vector3 me = new(500f, 3000f, 500f);
            Assert.That(RadioChannel.Braa("lh_group", me, me + new Vector3(0f, 3096f, 22224f), new Vector3(0f, 0f, -200f)), Is.EqualTo(new[] { "lh_group", "b360", "r12", "a20", "s_hot" }));
            Assert.That(RadioChannel.Braa("lh_new", me, me + new Vector3(-9260f, 0f, 0f), new Vector3(0f, 0f, 200f)), Is.EqualTo(new[] { "lh_new", "b270", "r05", "a10", "s_beaming" }));
            Assert.That(RadioChannel.Braa("lh_group", me, me + new Vector3(0f, 0f, -20000f), new Vector3(0f, 0f, -200f))[4], Is.EqualTo("s_cold"));
        }

        [Test]
        public void EveryCallForAPositionHasItsPieces()
        {
            var random = new System.Random(4);
            for (int i = 0; i < 3000; i++)
            {
                Vector3 R(float s) => new((float)(random.NextDouble() - .5) * s, (float)random.NextDouble() * 15000f, (float)(random.NextDouble() - .5) * s);
                foreach (var id in RadioChannel.Braa("lh_group", R(9000f), R(200000f), R(400f))) Assert.That(Kit.IndexOf(id), Is.GreaterThanOrEqualTo(0), id);
            }
        }

        [TestCase("ENG 1 FAILED", "lead_engine")] [TestCase("ENG 2 FIRE", "lead_fire")] [TestCase("HYD A FAILED", "lead_hyd")] [TestCase("GEN FAILED", "lead_elec")]
        [TestCase("L aileron JAMMED", "lead_jam")] [TestCase("L tyres burst at landing", null)] [TestCase("GUN FAILED", null)]
        public void FailuresHaveTheirEmergencyCall(string what, string id) => Assert.That(FlightRadio.EmergencyCall(what), Is.EqualTo(id));

        [Test]
        public void AirfieldMeasuresAlongItsRunway()
        {
            var a = new FlightRadio.Airfield { start = new Vector3(300f, 0f, 0f), heading = 90f, length = 3000f }; var p = a.Local(new Vector3(1300f, 50f, -20f));
            Assert.That(p.z, Is.EqualTo(1000f).Within(.01f)); Assert.That(p.x, Is.EqualTo(20f).Within(.01f)); Assert.That(p.y, Is.EqualTo(50f).Within(.01f));
        }
    }
}
