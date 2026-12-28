using System.Collections.Generic;
using System.Linq;
using AeroSimVR.Combat;
using AeroSimVR.World;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AeroSimVR.Tests
{
    /// <summary>Guidance, countermeasures, gunnery, AI flying, terrain masking, sounds and the generated island.</summary>
    public class CombatTests
    {
        const float Dt = 0.02f;
        readonly List<GameObject> made = new();

        [SetUp] public void SetUp() { CombatTarget.All.Clear(); Missile.All.Clear(); Random.InitState(7); }
        [TearDown] public void TearDown()
        {
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g); made.Clear();
            foreach (var m in Missile.All.ToArray()) if (m != null) Object.DestroyImmediate(m.gameObject);
            Missile.All.Clear(); CombatTarget.All.Clear(); Countermeasures.Step(100f); GunFire.Step(100f, false);
        }

        CombatTarget Make(Vector3 p, Vector3 v, Team team)
        {
            var g = new GameObject("T"); made.Add(g); g.transform.position = p; if (v.sqrMagnitude > 0f) g.transform.rotation = Quaternion.LookRotation(v);
            var t = g.AddComponent<CombatTarget>(); t.team = team; t.Initialise(); t.SetVelocity(v); return t;
        }

        static float Fly(Missile m, CombatTarget t, System.Func<float, Vector3> velocity, float seconds, bool flares = false)
        {
            float best = float.MaxValue;
            for (float s = 0; s < seconds && m != null && m.Live; s += Dt)
            {
                Vector3 v = velocity(s); t.transform.position += v * Dt; t.SetVelocity(v);
                if (flares && Vector3.Distance(m.transform.position, t.Position) < 2400f && Random.value < 0.08f) Countermeasures.Drop(t.Position, v * 0.6f + Vector3.down * 20f, t.team);
                Countermeasures.Step(Dt); m.Step(Dt); if (m != null) best = Mathf.Min(best, Vector3.Distance(m.transform.position, t.Position));
            }
            return best;
        }

        [Test]
        public void HeatSeekerHitsACrossingTarget()
        {
            var me = Make(new Vector3(0, 2000, 0), Vector3.forward * 220f, Team.Friendly); var t = Make(new Vector3(400, 2300, 3000), Vector3.right * 230f, Team.Hostile);
            var m = Missile.Launch(MissileKind.HeatSeeker, me.Position, Vector3.forward, Vector3.forward * 220f, me, t, null, null);
            Fly(m, t, _ => Vector3.right * 230f, 14f); Assert.That(t.Health, Is.LessThan(t.maxHealth));
        }

        [Test]
        public void RadarMissileHitsAManoeuvringTargetAtRange()
        {
            var me = Make(new Vector3(0, 3000, 0), Vector3.forward * 250f, Team.Friendly); var t = Make(new Vector3(0, 3500, 11000), Vector3.back * 240f, Team.Hostile);
            var m = Missile.Launch(MissileKind.Radar, me.Position, Vector3.forward, Vector3.forward * 250f, me, t, null, null);
            Fly(m, t, s => Quaternion.AngleAxis(Mathf.Sin(s * 0.5f) * 50f, Vector3.up) * Vector3.back * 240f, 30f); Assert.That(t.Health, Is.LessThan(t.maxHealth));
        }

        [Test]
        public void StrikeMissileHitsAGroundTarget()
        {
            var me = Make(new Vector3(0, 700, 0), Vector3.forward * 220f, Team.Friendly); var t = Make(new Vector3(300, 2, 6500), Vector3.zero, Team.Hostile); t.airborne = false;
            var m = Missile.Launch(MissileKind.Strike, me.Position, Vector3.forward, Vector3.forward * 220f, me, t, null, null);
            float best = Fly(m, t, _ => Vector3.zero, 45f); Assert.That(t.Health, Is.LessThan(t.maxHealth), $"closest {best:0} m");
        }

        [Test]
        public void FlaresUsuallyDefeatAHeatSeeker()
        {
            int hits = 0, plain = 0; const int n = 20;
            for (int k = 0; k < n * 2; k++)
            {
                bool flares = k >= n; var a = Make(new Vector3(0, 2000, 0), Vector3.forward * 250f, Team.Hostile); var t = Make(new Vector3(0, 2000, 2800), Vector3.forward * 230f, Team.Friendly);
                var m = Missile.Launch(MissileKind.HeatSeeker, a.Position, Vector3.forward, Vector3.forward * 250f, a, t, null, null);
                Fly(m, t, s => Quaternion.AngleAxis(s * 14f, Vector3.up) * Vector3.forward * 230f, 14f, flares);
                if (t.Health < t.maxHealth) { if (flares) hits++; else plain++; }
                Countermeasures.Step(100f); foreach (var x in Missile.All.ToArray()) Object.DestroyImmediate(x.gameObject); CombatTarget.All.Clear(); Missile.All.Clear();
            }
            TestContext.WriteLine($"hits without flares {plain}/{n}, with flares {hits}/{n}"); Assert.That(plain, Is.GreaterThan(n * 0.7f)); Assert.That(hits, Is.LessThan(n * 0.45f));
        }

        [Test]
        public void GunLeadPointMeetsTheTarget()
        {
            var me = Make(new Vector3(0, 1000, 0), Vector3.forward * 200f, Team.Friendly); var t = Make(new Vector3(200, 1050, 800), new Vector3(150, 0, 90), Team.Hostile);
            Vector3 aim = GunFire.LeadPoint(me.Position, me.Velocity, t.Position, t.Velocity) - me.Position; for (int i = 0; i < 5; i++) GunFire.Fire(me.Position, aim, me.Velocity, me, false);
            for (float s = 0; s < 2f; s += Dt) { GunFire.Step(Dt, false); t.transform.position += t.Velocity * Dt; t.SetVelocity(t.Velocity); }
            Assert.That(t.Health, Is.LessThanOrEqualTo(t.maxHealth - 5 * GunFire.RoundDamage + 0.01f), "all five rounds hit");
        }

        [Test]
        public void WingmanJoinsAndHoldsFormation()
        {
            var lead = Make(new Vector3(0, 1500, 0), Vector3.forward * 210f, Team.Friendly); var w = Make(new Vector3(500, 1900, -1800), Vector3.forward * 210f, Team.Friendly);
            var ai = w.gameObject.AddComponent<AiJet>(); ai.Initialise(); ai.mode = AiJet.Mode.Formation; ai.leader = lead; Vector3 v = Vector3.forward * 210f;
            for (float s = 0; s < 70f; s += Dt) { if (s > 45f) v = Quaternion.AngleAxis(8f * Dt, Vector3.up) * v; lead.transform.rotation = Quaternion.LookRotation(v); lead.transform.position += v * Dt; lead.SetVelocity(v); ai.Step(Dt); }
            float d = Vector3.Distance(w.Position, lead.Position); TestContext.WriteLine($"distance {d:0} m"); Assert.That(d, Is.InRange(15f, 90f));
        }

        [Test]
        public void BanditTurnsOntoAnEvasiveTargetAndShoots()
        {
            var t = Make(new Vector3(0, 2000, 0), Vector3.forward * 200f, Team.Friendly); t.maxHealth = 1e6f; t.Initialise(); var b = Make(new Vector3(0, 2300, 6000), Vector3.back * 220f, Team.Hostile);
            var ai = b.gameObject.AddComponent<AiJet>(); ai.Initialise(); ai.mode = AiJet.Mode.Attack; ai.target = t; Vector3 v = Vector3.forward * 200f;
            for (float s = 0; s < 90f; s += Dt) { v = Quaternion.AngleAxis(6f * Dt, Vector3.up) * v; t.transform.rotation = Quaternion.LookRotation(v); t.transform.position += v * Dt; t.SetVelocity(v); ai.Step(Dt); GunFire.Step(Dt, false); foreach (var m in Missile.All.ToArray()) m.Step(Dt); }
            Assert.That(ai.missiles < 2 || t.Health < t.maxHealth); Assert.That(b.Position.y, Is.GreaterThan(100f)); Assert.That(float.IsNaN(b.Position.x), Is.False);
        }

        [Test]
        public void ComputerJetsObeyThrustDragAndTheGround()
        {
            // flat out from 150 m/s in level flight: fighter-like, no rocket, and never beyond its top speed
            var b = Make(new Vector3(0, 3000, 0), Vector3.forward * 150f, Team.Hostile); var ai = b.gameObject.AddComponent<AiJet>(); ai.cruiseSpeed = 150f; ai.Initialise(); ai.cruiseSpeed = 400f; ai.route = new[] { new Vector3(0, 3000, 1e6f) };
            float at200 = 0f, top = 0f; for (float s = 0; s < 90f; s += Dt) { ai.Step(Dt); float v = ai.Velocity.magnitude; if (at200 == 0f && v >= 200f) at200 = s; top = Mathf.Max(top, v); }
            TestContext.WriteLine($"150 to 200 m/s in {at200:0.0} s, top {top:0} m/s"); Assert.That(at200, Is.InRange(7f, 16f)); Assert.That(top, Is.InRange(260f, 301f));
            // a hard turn costs speed, and takes a roll first
            ai.route = new[] { new Vector3(-1e6f, 3000, b.Position.z) }; Vector3 before = ai.Velocity.normalized; float v0 = ai.Velocity.magnitude; for (float s = 0; s < 0.3f; s += Dt) ai.Step(Dt); Assert.That(Vector3.Angle(before, ai.Velocity), Is.LessThan(2f), "no instant turn");
            for (float s = 0; s < 8f; s += Dt) ai.Step(Dt); TestContext.WriteLine($"after a hard turn {ai.Velocity.magnitude:0} m/s"); Assert.That(ai.Velocity.magnitude, Is.LessThan(v0 - 20f));
            // it pulls out of a dive in time, but hits the ground when it is too late
            var c = Make(new Vector3(0, 2500, 0), Vector3.zero, Team.Hostile); c.transform.rotation = Quaternion.Euler(50, 0, 0); var pull = c.gameObject.AddComponent<AiJet>(); pull.Initialise(); pull.route = new[] { new Vector3(0, -500, 9000) }; float low = 1e9f;
            for (float s = 0; s < 30f; s += Dt) { pull.Step(Dt); low = Mathf.Min(low, c.Position.y); } TestContext.WriteLine($"lowest point {low:0} m"); Assert.That(c.Alive); Assert.That(low, Is.GreaterThan(20f));
            var d = Make(new Vector3(0, 250, 0), Vector3.zero, Team.Hostile); d.transform.rotation = Quaternion.Euler(75, 0, 0); var late = d.gameObject.AddComponent<AiJet>(); late.Initialise(); for (float s = 0; s < 5f && d.gameObject.activeSelf; s += Dt) late.Step(Dt);
            Assert.That(d.Alive, Is.False, "flown into the ground"); Assert.That(d.gameObject.activeSelf, Is.False);
            Assert.That(WeaponSystem.Label(Weapon.HeatSeeker), Is.EqualTo("AIM-9X")); Assert.That(WeaponSystem.Label(Weapon.Radar), Is.EqualTo("AIM-120"));
        }

        [Test]
        public void IslandHeightsMatchTheRunwayCanyonAndLineOfSight()
        {
            var g = new GameObject("World"); made.Add(g); g.SetActive(false); var w = g.AddComponent<WorldTerrain>(); w.heights = AssetDatabase.LoadAssetAtPath<TerrainData>("Assets/AeroSimVR/Art/World/Island_Heights.asset"); Assert.That(w.heights, Is.Not.Null); w.origin = new Vector3(-24000, -80, -10000);
            for (float z = -100; z <= 2900; z += 100) Assert.That(w.Height(0, z), Is.InRange(-0.2f, 0.0f), "ground just under the runway slab");
            typeof(WorldTerrain).GetProperty("Current").SetValue(null, w);
            try
            {
                var json = JsonUtility.FromJson<Pts>(System.IO.File.ReadAllText("Assets/AeroSimVR/Art/World/island.json")); int n = json.canyon.Length / 3; int hidden = 0, open = 0;
                for (int i = 20; i < n - 40; i += 10)
                {
                    var p = new Vector3(json.canyon[i * 3], json.canyon[i * 3 + 1] + 120, json.canyon[i * 3 + 2]); Assert.That(WorldTerrain.HeightAt(p), Is.LessThan(p.y - 60), "room to fly in the canyon");
                    var site = new Vector3(json.@base[0], json.@base[2] + 10, json.@base[1]); if (!WorldTerrain.LineOfSight(site, p)) hidden++; if (WorldTerrain.LineOfSight(site, p + Vector3.up * 3500f)) open++;
                }
                int total = (n - 60 + 9) / 10; TestContext.WriteLine($"hidden low {hidden}/{total}, visible high {open}/{total}"); Assert.That(hidden, Is.GreaterThan(total * 0.8f)); Assert.That(open, Is.GreaterThan(total * 0.8f));
            }
            finally { typeof(WorldTerrain).GetProperty("Current").SetValue(null, null); }
        }
        [System.Serializable] class Pts { public float[] canyon, @base; }

        [Test]
        public void EveryRadioLineTheMissionUsesExists()
        {
            string code = System.IO.File.ReadAllText("Assets/AeroSimVR/Runtime/Mission/MissionDirector.cs"), json = System.IO.File.ReadAllText("Assets/AeroSimVR/Audio/Radio/radio_lines.json");
            var ids = System.Text.RegularExpressions.Regex.Matches(code, "\"((?:tower|wing|lh)_[a-z_]+)\"").Select(m => m.Groups[1].Value).Distinct().ToArray(); Assert.That(ids.Length, Is.GreaterThan(15));
            foreach (var id in ids.SelectMany(i => i is "wing_sam" or "wing_heat" or "wing_radar" ? new[] { i + "_l", i + "_r" } : new[] { i }))      // the code adds the side
            { Assert.That(json, Does.Contain("\"" + id + "\"")); Assert.That(AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/AeroSimVR/Audio/Radio/{id}.wav"), Is.Not.Null, id); }
        }

        [Test] public void DistantExplosionsAreHeardLate() => Assert.That(CombatEffects.SoundDelay(3430f, 343f), Is.EqualTo(10f).Within(0.01f));
    }
}
