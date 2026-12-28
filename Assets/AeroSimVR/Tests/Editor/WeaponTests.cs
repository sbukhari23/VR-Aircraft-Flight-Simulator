using System.Collections.Generic;
using System.Linq;
using AeroSimVR.Combat;
using AeroSimVR.Flight;
using AeroSimVR.Mission;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AeroSimVR.Tests
{
    /// <summary>Seekers and what defeats them, launch zones, bombs, loadouts (2026-12-25f).</summary>
    public class WeaponTests
    {
        const float Dt = 0.02f;
        readonly List<GameObject> made = new();
        [SetUp] public void SetUp() { CombatTarget.All.Clear(); Missile.All.Clear(); Random.InitState(11); }
        [TearDown] public void TearDown() { Wipe(); foreach (var g in made) if (g != null) Object.DestroyImmediate(g); made.Clear(); foreach (var n in new[] { "FA18Inspired", "F22Inspired" }) SortieSettings.SetLoadout(n, null); }

        static void Wipe() { foreach (var m in Missile.All.ToArray()) if (m != null) Object.DestroyImmediate(m.gameObject); Missile.All.Clear(); CombatTarget.All.Clear(); Countermeasures.Step(100f); }

        CombatTarget Make(Vector3 p, Vector3 v, Team team, bool air = true)
        {
            var g = new GameObject("T"); made.Add(g); g.transform.position = p; if (v.sqrMagnitude > 0f) g.transform.rotation = Quaternion.LookRotation(v);
            var t = g.AddComponent<CombatTarget>(); t.team = team; t.airborne = air; t.Initialise(); t.SetVelocity(v); return t;
        }

        /// <summary>Share of missiles that hit a jet which flies straight, or beams the missile, with or without decoys.</summary>
        float HitShare(MissileKind kind, float range, bool beam, bool flares, bool chaff, int n = 24)
        {
            int hits = 0;
            for (int k = 0; k < n; k++)
            {
                var a = Make(new Vector3(0, 4000, 0), Vector3.forward * 260f, Team.Hostile); var t = Make(new Vector3(0, 2500, range), Vector3.back * 240f, Team.Friendly);
                var m = Missile.Launch(kind, a.Position, Vector3.forward, Vector3.forward * 260f, a, t, null, null); Vector3 v = t.Velocity; float drop = 0f;
                for (float s = 0; s < 60f && m != null && m.Live && t.Health >= t.maxHealth; s += Dt)
                {
                    Vector3 los = Vector3.ProjectOnPlane(t.Position - m.transform.position, Vector3.up).normalized; float d = Vector3.Distance(t.Position, m.transform.position);
                    if (beam && d < 9000f) { Vector3 side = Vector3.Cross(Vector3.up, los); if (Vector3.Dot(side, v) < 0f) side = -side; v = Vector3.RotateTowards(v, side * 240f, 18f * Mathf.Deg2Rad * Dt, 0f); }
                    t.transform.position += v * Dt; t.transform.rotation = Quaternion.LookRotation(v); t.SetVelocity(v);
                    drop -= Dt;
                    if (d < 3500f && drop <= 0f) { drop = 0.4f; if (flares) Countermeasures.Drop(t.Position, v * 0.8f + Vector3.down * 20f, t.team); if (chaff) Countermeasures.Drop(t.Position, v * 0.8f + Vector3.down * 10f, t.team, true); }
                    Countermeasures.Step(Dt); m.Step(Dt);
                }
                if (t.Health < t.maxHealth) hits++; Wipe();
            }
            return hits / (float)n;
        }

        [Test]
        public void OnlyChaffAndTheNotchDefeatTheAim120()
        {
            float straight = HitShare(MissileKind.Radar, 14000f, false, false, false), flares = HitShare(MissileKind.Radar, 14000f, false, true, false);
            float chaffOnly = HitShare(MissileKind.Radar, 14000f, false, false, true), both = HitShare(MissileKind.Radar, 14000f, true, false, true), beamFlares = HitShare(MissileKind.Radar, 14000f, true, true, false);
            TestContext.WriteLine($"AIM-120 hits: straight {straight:P0}, flares {flares:P0}, chaff flying straight {chaffOnly:P0}, notch without chaff (flares) {beamFlares:P0}, notch + chaff {both:P0}");
            Assert.That(straight, Is.GreaterThan(0.95f)); Assert.That(flares, Is.GreaterThan(0.95f), "flares mean nothing to it"); Assert.That(chaffOnly, Is.GreaterThan(0.5f), "chaff alone rarely helps");
            Assert.That(both, Is.LessThan(0.3f)); Assert.That(both, Is.LessThanOrEqualTo(beamFlares));
        }

        [Test]
        public void OnlyFlaresDefeatTheAim9X()
        {
            float plain = HitShare(MissileKind.HeatSeeker, 5000f, true, false, false), chaff = HitShare(MissileKind.HeatSeeker, 5000f, true, false, true), flares = HitShare(MissileKind.HeatSeeker, 5000f, true, true, false);
            TestContext.WriteLine($"AIM-9X hits: hard turn {plain:P0}, with chaff {chaff:P0}, with flares {flares:P0}");
            Assert.That(plain, Is.GreaterThan(0.9f)); Assert.That(chaff, Is.GreaterThan(0.9f)); Assert.That(flares, Is.LessThan(0.55f));
        }

        [Test]
        public void LaunchZonesFollowTheWeaponAndTheAspect()
        {
            var z = new LaunchZone(); Vector3 me = new(0, 5000, 0), v = Vector3.forward * 260f, there = new(0, 5000, 15000);
            z.Solve(MissileKind.Radar, me, v, there, Vector3.back * 250f); float head = z.Max, sure = z.NoEscape; z.Solve(MissileKind.Radar, me, v, there, Vector3.forward * 250f); float tail = z.Max;
            z.Solve(MissileKind.HeatSeeker, me, v, there, Vector3.back * 250f); float heat = z.Max, heatSure = z.NoEscape; z.Solve(MissileKind.Radar, new Vector3(0, 300, 0), v, new Vector3(0, 300, 15000), Vector3.back * 250f); float low = z.Max;
            z.Solve(MissileKind.Strike, me, v, new Vector3(0, 0, 9000), Vector3.zero); float agm = z.Max; z.Solve(MissileKind.GuidedBomb, me, v, new Vector3(0, 0, 9000), Vector3.zero); float bomb = z.Max; z.Solve(MissileKind.SmallBomb, me, v, new Vector3(0, 0, 9000), Vector3.zero); float small = z.Max;
            TestContext.WriteLine($"AIM-120 head-on {head / 1000:0.0} km (sure {sure / 1000:0.0}), tail {tail / 1000:0.0}, low {low / 1000:0.0}; AIM-9X head-on {heat / 1000:0.0} (sure {heatSure / 1000:0.0}); AGM-65 {agm / 1000:0.0}; GBU-38 {bomb / 1000:0.0}, GBU-39 {small / 1000:0.0} from 5 km");
            Assert.That(head, Is.GreaterThan(heat * 2f)); Assert.That(head, Is.GreaterThan(tail * 1.5f)); Assert.That(sure, Is.LessThan(head)); Assert.That(low, Is.LessThan(head)); Assert.That(heatSure, Is.InRange(1000f, 7000f)); Assert.That(small, Is.GreaterThan(bomb)); Assert.That(agm, Is.GreaterThan(5000f));
        }

        [TestCase(MissileKind.Radar), TestCase(MissileKind.HeatSeeker), TestCase(MissileKind.Strike), TestCase(MissileKind.GuidedBomb), TestCase(MissileKind.SmallBomb)]
        public void AShotInsideTheZoneArrives(MissileKind kind)
        {
            bool air = kind is MissileKind.Radar or MissileKind.HeatSeeker; var z = new LaunchZone(); Vector3 me = new(0, 4000, 0), v = Vector3.forward * 250f, tv = air ? Vector3.back * 230f : Vector3.zero;
            z.Solve(kind, me, v, new Vector3(0, air ? 4000 : 5, 6000), tv); float flat = z.Max * 0.9f; var a = Make(me, v, Team.Friendly); var t = Make(new Vector3(0, air ? 4000 : 5, air || kind != MissileKind.Strike ? flat : Mathf.Sqrt(flat * flat - 4000f * 4000f)), tv, Team.Hostile, air);
            var m = Missile.Launch(kind, me, Vector3.forward, v, a, t, null, null); float best = 1e9f;
            for (float s = 0; s < 190f && m != null && m.Live; s += Dt) { t.transform.position += tv * Dt; m.Step(Dt); if (m != null) best = Mathf.Min(best, Vector3.Distance(m.transform.position, t.Position)); }
            Assert.That(t.Health, Is.LessThan(t.maxHealth), $"{kind} at {flat:0} m: closest {best:0} m");
        }

        [Test]
        public void APlainBombFallsWhereThePipperSaid()
        {
            Vector3 p = new(0, 1500, 0), v = new(0, -60, 210); Assert.That(LaunchZone.Fall(p, v, out var at, out float seconds)); var m = Missile.Launch(MissileKind.Bomb, p, Vector3.forward, v, Make(p, v, Team.Friendly), null, null, null); Vector3 last = p;
            for (float s = 0; s < 60f && m != null && m.Live; s += Dt) { last = m.transform.position; m.Step(Dt); }
            TestContext.WriteLine($"pipper {at}, bomb {last}, {seconds:0.0} s"); Assert.That(Vector2.Distance(new Vector2(at.x, at.z), new Vector2(last.x, last.z)), Is.LessThan(25f));
        }

        [TestCase("FA18Inspired"), TestCase("F22Inspired")]
        public void EveryLoadoutCountsAndHangs(string name)
        {
            var jet = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AeroSimVR/Prefabs/Aircraft/" + name + ".prefab")); made.Add(jet); var w = jet.GetComponent<WeaponSystem>(); bool outside = !w.internalBay;
            for (int s = 0; s < w.stations.Length; s++) for (int o = 0; o < w.stations[s].options.Length; o++)
            {
                var p = LoadoutTotal.Preset(w.stations, LoadoutPreset.Air); p[s] = o; w.ApplyLoadout(p); var t = LoadoutTotal.Of(w.stations, p); int sum = t.heat + t.radar + t.strike + t.guided + t.small + t.bombs;
                Assert.That(w.heatSeekers + w.radarMissiles + w.strikeMissiles + w.guidedBombs + w.smallBombs + w.bombs, Is.EqualTo(sum)); Assert.That(w.Rounds(w.Selected), Is.GreaterThan(0));
                if (outside) Assert.That(w.stations.SelectMany(x => x.left.Concat(x.right)).Count(x => x.gameObject.activeSelf && x.GetComponentInChildren<MeshRenderer>() != null), Is.EqualTo(sum), w.stations[s].options[o].name);
            }
            var air = LoadoutTotal.Of(w.stations, LoadoutTotal.Preset(w.stations, LoadoutPreset.Air)); var strike = LoadoutTotal.Of(w.stations, LoadoutTotal.Preset(w.stations, LoadoutPreset.Strike)); TestContext.WriteLine($"{name}: AIR {air} ({air.mass} kg), STRIKE {strike} ({strike.mass} kg)");
            Assert.That(air.radar, Is.GreaterThanOrEqualTo(6)); Assert.That(strike.strike + strike.guided + strike.small + strike.bombs, Is.GreaterThanOrEqualTo(5), "one for each target of the canyon strike");
        }

        [Test]
        public void TheBriefingArmsTheJet()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AeroSimVR/Prefabs/Aircraft/FA18Inspired.prefab"); var st = prefab.GetComponent<WeaponSystem>().stations; var before = SortieSettings.Mission;
            try
            {
                SortieSettings.Mission = MissionKind.CanyonStrike; Assert.That(SortieSettings.PicksFor(prefab.name, st), Is.EqualTo(LoadoutTotal.Preset(st, LoadoutPreset.Strike)));
                SortieSettings.SetLoadout(prefab.name, new[] { 1, 5, 4, 4, 4 }); var jet = Object.Instantiate(prefab); made.Add(jet); SortieSettings.Arm(jet, prefab.name); var w = jet.GetComponent<WeaponSystem>();
                Assert.That(w.bombs, Is.EqualTo(6)); Assert.That(w.heatSeekers + w.radarMissiles + w.strikeMissiles + w.guidedBombs, Is.Zero);
            }
            finally { SortieSettings.Mission = before; SortieSettings.SetLoadout(prefab.name, null); }
        }

        /// <summary>User, 2026-12-27: whatever mix we want, the AGM on the F-22A too.</summary>
        [Test]
        public void EveryMixIsPossible()
        {
            WeaponSystem Jet(string n) { var j = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AeroSimVR/Prefabs/Aircraft/" + n + ".prefab")); made.Add(j); return j.GetComponent<WeaponSystem>(); }
            int Pick(WeaponSystem w, int s, string part) { int i = System.Array.FindIndex(w.stations[s].options, o => o.name.EndsWith(part)); Assert.That(i, Is.GreaterThanOrEqualTo(0), w.stations[s].name + " " + part); return i; }
            var f22 = Jet("F22Inspired"); f22.ApplyLoadout(new[] { 0, Pick(f22, 1, "GBU-32"), Pick(f22, 2, "GBU-39") });
            Assert.That(f22.guidedBombs, Is.EqualTo(2)); Assert.That(f22.smallBombs, Is.EqualTo(8)); Assert.That(f22.Name(Weapon.GuidedBomb), Is.EqualTo("GBU-32")); Assert.That(f22.Name(Weapon.SmallBomb), Is.EqualTo("GBU-39"));
            Assert.That(f22.KindOf(Weapon.GuidedBomb), Is.EqualTo(MissileKind.GuidedBomb)); Assert.That(f22.KindOf(Weapon.SmallBomb), Is.EqualTo(MissileKind.SmallBomb));
            f22.ApplyLoadout(new[] { 0, Pick(f22, 1, "AGM-65"), Pick(f22, 2, "AGM-65") }); Assert.That(f22.strikeMissiles, Is.EqualTo(4)); f22.SetMode(MasterMode.Ground); Assert.That(f22.Selected, Is.EqualTo(Weapon.Strike));
            var f18 = Jet("FA18Inspired"); f18.ApplyLoadout(new[] { 0, Pick(f18, 1, "AIM-120"), Pick(f18, 2, "AGM-65"), Pick(f18, 3, "GBU-38"), Pick(f18, 4, "MK-82") });
            Assert.That(new[] { f18.heatSeekers, f18.radarMissiles, f18.strikeMissiles, f18.guidedBombs, f18.bombs }, Is.EqualTo(new[] { 2, 2, 2, 2, 2 }));
            f18.ApplyLoadout(LoadoutTotal.Clean(f18.stations)); Assert.That(f18.heatSeekers + f18.radarMissiles + f18.strikeMissiles + f18.guidedBombs + f18.smallBombs + f18.bombs, Is.Zero);
        }

        [TestCase("FA18Inspired"), TestCase("F22Inspired")]
        public void ANormalTakeOffLeavesTheTyresWhole(string name)
        {
            var jet = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AeroSimVR/Prefabs/Aircraft/" + name + ".prefab")); made.Add(jet); var d = jet.GetComponent<AircraftDamage>();
            // late: 40 s from standstill to 145 m/s, slightly banked by a crosswind
            for (float s = 0; s < 40f; s += Dt) d.HeatTyres(true, 145f * s / 40f, -1.5f, Dt); Assert.That(d.AnyDamage, Is.False); Assert.That(d.TyreHeat(1), Is.LessThan(0.9f));
            // a skip on the take-off run is no landing
            d.CheckLanding(true, 0f, new Vector3(0, 0, 175)); for (int i = 0; i < 20; i++) d.CheckLanding(false, 0.2f, new Vector3(0, 0, 175)); d.CheckLanding(true, -0.2f, new Vector3(0, 0, 175));
            Assert.That(d.TyreBurst(1) || d.TyreBurst(2), Is.False);
            // staying on the runway at 190 m/s ends badly, on both sides alike
            for (float s = 0; s < 20f; s += Dt) d.HeatTyres(true, 190f, -1.5f, Dt); Assert.That(d.TyreBurst(1) && d.TyreBurst(2), Is.True);
        }

        /// <summary>Flights from the airport showed no rounds, missiles' smoke or explosions, because only the island had them.</summary>
        [Test]
        public void CombatKitBringsEverythingWeaponsNeed()
        {
            var kit = Resources.Load<CombatKit>("CombatKit");
            Assert.That(kit, Is.Not.Null, "AeroSim VR > Setup > Build Combat Kit and Practice Range");
            Assert.That(kit.glow != null && kit.smoke != null && kit.explosionNear != null && kit.explosionFar != null && kit.missileLaunch != null, "materials and sounds");
            var range = kit.range.GetComponent<PracticeRange>();
            Assert.That(range.ground.Length, Is.GreaterThan(5)); Assert.That(range.ground.All(t => t != null && !t.airborne && t.team == Team.Hostile));
            Assert.That(range.dronePrefab, Is.Not.Null); Assert.That(range.drones.Length, Is.GreaterThan(1));
            foreach (var t in range.ground) Assert.That(t.transform.position.magnitude, Is.GreaterThan(6000f), "well away from the runway");
        }
    }
}
