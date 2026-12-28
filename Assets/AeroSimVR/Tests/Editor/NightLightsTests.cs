using System.Linq;
using AeroSimVR.Flight;
using AeroSimVR.World;
using AeroSimVR.XR;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AeroSimVR.Tests
{
    /// <summary>Exterior and cockpit lights, their switches, and the night setting (2026-12-22e).</summary>
    [TestFixture("FA18Inspired")]
    [TestFixture("F22Inspired")]
    public sealed class NightLightsTests
    {
        readonly string id; GameObject jet; AircraftSystems sys; AircraftLights lights;
        public NightLightsTests(string id) { this.id = id; }

        [SetUp]
        public void Spawn()
        {
            jet = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AeroSimVR/Prefabs/Aircraft/" + id + ".prefab"));
            sys = jet.GetComponent<AircraftSystems>(); sys.hotStart = false; jet.GetComponent<FlightModel>().Initialise(); sys.Initialise();
            lights = jet.GetComponent<AircraftLights>();
        }

        [TearDown] public void Clean() { DayNight.Night = 0f; Object.DestroyImmediate(jet); }

        [Test]
        public void EveryLampIsFittedAndOffAtFirst()
        {
            Assert.That(lights.exterior.Length, Is.EqualTo(10), "2 navigation, 2 tail, 2 flashers, 4 formation strips"); Assert.That(lights.exterior, Has.None.Null);
            Assert.That(lights.landingLamp != null && lights.landingBeam != null && lights.landingGlare != null && lights.flood != null);
            Assert.That(lights.legends.Length, Is.GreaterThan(10));
            lights.Apply(); Assert.That(lights.exterior.Any(r => r.enabled) || lights.landingLamp.enabled || lights.landingBeam.enabled || lights.flood.enabled, Is.False);
            // red on the left wing tip, green on the right
            Vector3 P(string n) => jet.transform.InverseTransformPoint(lights.exterior.First(r => r.name.Contains(n)).transform.position);
            Assert.That(P("NavRed").x, Is.LessThan(-6.3f)); Assert.That(P("NavGreen").x, Is.GreaterThan(6.3f));
        }

        [Test]
        public void ExteriorLightsNeedTheBattery()
        {
            sys.SetSwitch(SwitchFunction.ExteriorLights, 1); lights.Apply(); Assert.That(lights.ExteriorOn, Is.False);
            sys.SetSwitch(SwitchFunction.Battery, 1); lights.Apply(); Assert.That(lights.exterior.All(r => r.enabled));
            sys.SetSwitch(SwitchFunction.ExteriorLights, 0); lights.Apply(); Assert.That(lights.exterior.Any(r => r.enabled), Is.False);
        }

        [Test]
        public void LampsAreSeenByDayAndLightTheAirport()
        {
            // 2026-12-28: they worked, but nobody could see it by day, and the airport's ground ignored the landing light
            foreach (var r in lights.exterior.Where(r => r.name.Contains("Nav") || r.name.Contains("Beacon")).Append(lights.landingGlare)) Assert.That(r.sharedMaterial.GetFloat("_DayLevel"), Is.GreaterThan(0.7f), r.name);
            foreach (var m in new[] { "Asphalt", "Concrete", "Grass", "PaintWhite", "PaintYellow" })
                Assert.That(AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Environments/Airport/Materials/Airport_" + m + ".mat").shader.name, Is.EqualTo("Flight Sim/Far Lit"), m + " must show the landing light");
        }

        [Test]
        public void LandingLightOnlyShinesWithTheGearDown()
        {
            sys.SetSwitch(SwitchFunction.Battery, 1); sys.SetSwitch(SwitchFunction.LandingLight, 1); lights.Apply();
            Assert.That(lights.landingLamp.enabled && lights.landingBeam.enabled && lights.landingGlare.enabled);
            Assert.That(Vector3.Angle(lights.landingLamp.transform.forward, jet.transform.forward), Is.LessThan(8f));
            sys.StartAirborne(); lights.Apply(); Assert.That(lights.LandingOn, Is.False, "gear up"); Assert.That(lights.landingGlare.enabled, Is.False);
        }

        [Test]
        public void CockpitLightsWorkOnAColdJetAndLegendsNeedPower()
        {
            DayNight.Night = 1f; sys.SetSwitch(SwitchFunction.CockpitLights, 1); lights.Apply();
            Assert.That(lights.flood.enabled, "the floodlight has its own battery"); float dim = lights.flood.intensity, dark = lights.LegendColour.g;
            sys.SetSwitch(SwitchFunction.Battery, 1); lights.Apply(); float low = lights.LegendColour.g; Assert.That(low, Is.GreaterThan(dark * 3f));
            sys.Cycle(SwitchFunction.CockpitLights); lights.Apply(); Assert.That(lights.flood.intensity, Is.GreaterThan(dim)); Assert.That(lights.LegendColour.g, Is.GreaterThan(low));
            sys.Cycle(SwitchFunction.CockpitLights); lights.Apply(); Assert.That(sys.Get(SwitchFunction.CockpitLights), Is.Zero); Assert.That(lights.flood.enabled, Is.False);
            if (id == "FA18Inspired") Assert.That(lights.screens, Is.Not.Empty, "the F-22 displays are black already"); Assert.That(lights.screens.All(r => r.HasPropertyBlock()), "displays dimmed at night");
            DayNight.Night = 0f; lights.Apply(); Assert.That(lights.screens.Any(r => r.HasPropertyBlock()), Is.False); Assert.That(lights.LegendColour, Is.EqualTo(Color.white), "printed legends by day");
        }

        [Test]
        public void LampsLeaveWithABrokenWing()
        {
            sys.SetSwitch(SwitchFunction.Battery, 1); sys.SetSwitch(SwitchFunction.ExteriorLights, 1); lights.Apply();
            var red = lights.exterior.First(r => r.name.Contains("NavRed")); red.GetComponentInParent<BreakablePart>().transform.SetParent(null, true);
            try { lights.Apply(); Assert.That(red.enabled, Is.False); Assert.That(lights.exterior.Count(r => r.enabled), Is.EqualTo(9)); }
            finally { Object.DestroyImmediate(red.transform.root.gameObject); }
        }

        [Test]
        public void SwitchesAreWithinReachAndDoNotOverlap()
        {
            var sw = jet.GetComponentsInChildren<CockpitToggleSwitch>(true).Where(s => s.function is SwitchFunction.ExteriorLights or SwitchFunction.LandingLight or SwitchFunction.CockpitLights).ToArray();
            Assert.That(sw.Length, Is.EqualTo(3)); Vector3 eye = jet.GetComponent<SeatAdjuster>().eyeAnchor.position;
            foreach (var a in sw)
            {
                Assert.That(Vector3.Distance(a.PressCentre, eye), Is.LessThan(0.9f));
                Assert.That(a.positionValues.Length, Is.EqualTo(AircraftSystems.PositionCount(a.function)));
                foreach (var b in jet.GetComponentsInChildren<CockpitPokeControl>(true)) if (a != b) Assert.That(Vector3.Distance(a.PressCentre, b.PressCentre), Is.GreaterThan(0.033f), a.function + " / " + b.name);
            }
        }

        [Test]
        public void NightIsDarkAndKeepsTheWeather()
        {
            foreach (WeatherKind k in System.Enum.GetValues(typeof(WeatherKind)))
            {
                var d = WeatherController.PresetOf(k); var n = WeatherController.AtNight(d);
                Assert.That(n.skyTop.maxColorComponent, Is.LessThan(0.15f)); Assert.That(n.sunIntensity, Is.LessThan(0.3f)); Assert.That(n.ambientSky.maxColorComponent, Is.LessThan(d.ambientSky.maxColorComponent));
                Assert.That((n.rain, n.snow, n.turbulence, n.lightningPerMinute, n.fogEnd), Is.EqualTo((d.rain, d.snow, d.turbulence, d.lightningPerMinute, d.fogEnd)));
            }
        }
    }
}
