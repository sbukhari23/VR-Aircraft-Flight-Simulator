using System.Linq;
using System.Text;
using AeroSimVR.Combat;
using AeroSimVR.Flight;
using AeroSimVR.Mission;
using AeroSimVR.World;
using AeroSimVR.XR;
using UnityEditor;
using UnityEngine;

namespace AeroSimVR.Editor
{
    /// <summary>
    /// Test pilot for play mode: flies the current sortie through the same command buffer and weapon calls the player
    /// uses (canyon route, strike, fighters) and keeps a log. It finds problems a unit test cannot see.
    /// </summary>
    public static class SortieAutopilot
    {
        public static readonly StringBuilder Log = new();
        static SortieManager manager; static FlightModel f; static AircraftCommandBuffer c; static WeaponSystem w; static MissionDirector d;
        static float lastLog, lastShot, lastFlare; static MissionDirector.Phase phase;

        public static void Engage()
        {
            manager = Object.FindAnyObjectByType<SortieManager>(); var a = manager.Aircraft; f = a.GetComponent<FlightModel>(); c = f.commands; w = a.GetComponent<WeaponSystem>(); d = manager.director; a.GetComponent<AircraftSystems>().SetSwitch(SwitchFunction.MasterArm, 1);
            foreach (var i in a.GetComponentsInChildren<ControllerFlightInput>()) i.enabled = false;
            foreach (var i in a.GetComponentsInChildren<ContextControls>()) i.enabled = false;
            Log.Clear(); lastLog = lastShot = lastFlare = -99f; phase = MissionDirector.Phase.Idle;
            w.Fired += k => Log.AppendLine($"{Time.time:0} FIRED {k} at {(w.Target != null ? w.Target.displayName : "-")}");
            CombatTarget.AnyDestroyed -= Destroyed; CombatTarget.AnyDestroyed += Destroyed;
            EditorApplication.update -= Tick; EditorApplication.update += Tick;
        }

        static void Destroyed(CombatTarget v, CombatTarget by) => Log.AppendLine($"{Time.time:0} DESTROYED {v.displayName} by {(by != null ? by.displayName : "-")}");

        static void Tick()
        {
            if (!Application.isPlaying || f == null) { EditorApplication.update -= Tick; return; }
            var s = f.State; Vector3 pos = f.transform.position, v = f.Body.linearVelocity; float speed = Mathf.Max(v.magnitude, 1f), want = 210f; Vector3 aim = pos + v;
            if (d.Current != phase) { phase = d.Current; Log.AppendLine($"{Time.time:0} PHASE {phase} at {pos}"); }
            if (Time.time - lastLog > 10f) { lastLog = Time.time; Log.AppendLine($"{Time.time:0} {phase} pos {pos:0} V{s.airspeed:0} agl{pos.y - WorldTerrain.HeightAt(pos):0} aoa{s.angleOfAttack:0.0} g{s.loadFactor:0.0} roll{s.rollDegrees:0} {w.Selected} rounds {w.Rounds(w.Selected)} lock {w.LockProgress:0.0} wing {(d.Wingman != null ? Vector3.Distance(d.Wingman.transform.position, pos) : -1):0} m bandits {d.Bandits.Count} hp {d.Player.Health:0} SAM {d.SamLaunches}"); }
            var r = d.terrain.canyonRoute; bool low = false;
            switch (phase)
            {
                case MissionDirector.Phase.Transit: aim = r[0] + Vector3.up * 200f; break;
                case MissionDirector.Phase.Canyon:
                    int best = 0; float bd = float.MaxValue; for (int i = 0; i < r.Length; i++) { float q = (new Vector2(r[i].x, r[i].z) - new Vector2(pos.x, pos.z)).sqrMagnitude; if (q < bd) { bd = q; best = i; } }
                    aim = r[Mathf.Min(best + 9, r.Length - 1)] + Vector3.up * 130f; low = true; want = 190f; break;
                case MissionDirector.Phase.Attack:
                    var g = w.Target != null ? w.Target : d.strikeTargets.FirstOrDefault(t => t != null && t.Alive);
                    if (g != null) { aim = g.Position + Vector3.up * 500f; if (Vector3.Distance(g.Position, pos) < 1800f) aim = pos + Vector3.ProjectOnPlane(v, Vector3.up).normalized * 4000f + Vector3.up * 400f; }
                    bool loaded = w.strikeMissiles + w.guidedBombs + w.smallBombs > 0; w.SetMode(MasterMode.Ground); if (w.Selected is Weapon.Gun or Weapon.Bomb && loaded) w.Select(w.strikeMissiles > 0 ? Weapon.Strike : w.guidedBombs > 0 ? Weapon.GuidedBomb : Weapon.SmallBomb);
                    if (!loaded) aim = d.terrain.lakeCentre + Quaternion.Euler(0, Mathf.Atan2(pos.x - d.terrain.lakeCentre.x, pos.z - d.terrain.lakeCentre.z) * Mathf.Rad2Deg + 25f, 0) * Vector3.forward * 5000f + Vector3.up * 1100f;   // circle while the wingman finishes
                    break;
                case MissionDirector.Phase.Fighters:
                    var b = d.Bandits.Where(x => x != null && x.Self.Alive).OrderBy(x => Vector3.Distance(x.Self.Position, pos)).FirstOrDefault(); want = 240f;
                    if (b != null)
                    {
                        float dist = Vector3.Distance(b.Self.Position, pos); var pick = dist > 3500f && w.Rounds(Weapon.Radar) > 0 ? Weapon.Radar : w.Rounds(Weapon.HeatSeeker) > 0 ? Weapon.HeatSeeker : w.Rounds(Weapon.Radar) > 0 ? Weapon.Radar : Weapon.Gun;
                        if (w.Selected != pick) w.Select(pick);
                        aim = pick == Weapon.Gun ? GunFire.LeadPoint(pos, v, b.Self.Position, b.Self.Velocity) : b.Self.Position;
                        w.Trigger(pick == Weapon.Gun && dist < 900f && Vector3.Angle(f.transform.forward, aim - pos) < 1.5f);
                    }
                    else aim = pos + Vector3.ProjectOnPlane(v, Vector3.up).normalized * 3000f + Vector3.up * (1800f - pos.y) * 0.5f;
                    break;
                default: aim = new Vector3(0, 700, -3000); break;
            }
            if (w.Selected != Weapon.Gun && w.Locked && w.InRange && Time.time - lastShot > 5f && w.FireMissile()) lastShot = Time.time;
            if (w.Incoming != null && w.IncomingRange < 2500f && Time.time - lastFlare > 1.2f) { w.DropFlares(); lastFlare = Time.time; }
            Vector3 dir = v / speed, to = (aim - pos).normalized, err = to - dir * Vector3.Dot(to, dir); if (Vector3.Dot(to, dir) < 0f) err = err.normalized;
            if (!low) for (float t = 1f; t <= 6f; t += 1f) if (pos.y + v.y * t < WorldTerrain.HeightAt(pos + v * t) + 160f) { err += Vector3.up * 0.8f; break; }
            Vector3 acc = err * speed * 1.1f; acc = Vector3.ClampMagnitude(acc, 55f); if (pos.y - WorldTerrain.HeightAt(pos) < 1500f || v.y < -60f) acc.y = Mathf.Max(acc.y, -7f); acc += Vector3.up * 9.81f; acc -= dir * Vector3.Dot(acc, dir);
            float roll = Vector3.SignedAngle(Vector3.ProjectOnPlane(f.transform.up, dir), acc, dir), n = acc.magnitude / 9.81f, gn = Vector3.Dot(f.transform.up, Vector3.up);
            c.roll = Mathf.Clamp(-roll / 45f, -1f, 1f); c.pitch = Mathf.Abs(roll) > 60f ? 0f : Mathf.Clamp((n - gn) / 7.5f, -0.4f, 1f); c.yaw = 0f; c.Throttle = Mathf.Clamp01(0.55f + (want - speed) * 0.02f);
        }
    }
}
