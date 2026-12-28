using System.Collections.Generic;
using System.Linq;
using AeroSimVR.Avionics;
using AeroSimVR.Combat;
using AeroSimVR.Flight;
using AeroSimVR.World;
using UnityEngine;

namespace AeroSimVR.Mission
{
    /// <summary>
    /// Runs one sortie: radio calls, waypoints, wingman, enemy spawns, scoring and the debrief. The canyon strike goes
    /// take-off, join-up, canyon run, attack on the lake site, fighters, return and landing; air superiority is waves of
    /// fighters over the island; free flight only has the tower and the wingman.
    /// </summary>
    public sealed class MissionDirector : MonoBehaviour
    {
        public enum Phase { Idle, Ground, Transit, Canyon, Attack, Fighters, ReturnToBase, Complete }

        public RadioChannel radio;
        public WorldTerrain terrain;
        public GameObject wingmanPrefab, banditPrefab;
        public Vector3 runwayThreshold = new(0f, 0f, 0f);
        [Tooltip("Ground targets of the canyon strike (radar, launchers, depots).")]
        public CombatTarget[] strikeTargets = System.Array.Empty<CombatTarget>();
        public SamSite[] samSites = System.Array.Empty<SamSite>();
        public GameObject strikeRoot;
        [Min(1)] public int fighterWaves = 3;

        public Phase Current { get; private set; } = Phase.Idle;
        public MissionKind Kind { get; private set; }
        public CombatTarget Player { get; private set; }
        public AiJet Wingman { get; private set; }
        public List<AiJet> Bandits { get; } = new();
        public int AirKills { get; private set; }
        public int GroundKills { get; private set; }
        public int WingmanKills { get; private set; }
        public int SamLaunches { get; private set; }
        public int Wave { get; private set; }
        public float Seconds { get; private set; }

        FlightModel flight; AircraftDamage damage; CombatHud hud; WeaponSystem weapons;
        bool flown, saidStart, lost; float phaseTime, wingShot, landedTime, detectTime; int samSeen;

        public void Begin(GameObject aircraft, MissionKind kind)
        {
            Kind = kind; Current = Phase.Ground; phaseTime = Seconds = 0f; Bandits.Clear(); AirKills = GroundKills = WingmanKills = SamLaunches = Wave = samSeen = 0;
            flown = saidStart = lost = false; wingShot = 14f; landedTime = detectTime = 0f;
            Fly(aircraft);
            foreach (var s in samSites) if (s != null) samSeen += s.Launched;      // of an earlier sortie
            bool strike = kind == MissionKind.CanyonStrike;
            if (strikeRoot != null) strikeRoot.SetActive(strike);
            foreach (var s in samSites) if (s != null) s.target = strike ? Player : null;
            CombatTarget.AnyDestroyed -= OnDestroyed; CombatTarget.AnyDestroyed += OnDestroyed;
        }

        void Fly(GameObject aircraft)
        {
            flight = aircraft.GetComponent<FlightModel>(); damage = aircraft.GetComponent<AircraftDamage>(); hud = aircraft.GetComponent<CombatHud>();
            weapons = aircraft.GetComponent<WeaponSystem>(); Player = aircraft.GetComponent<CombatTarget>();
            Player.Hit += (_, _, _) => Say("wing_player_hit", 20f, true);
        }

        /// <summary>The pilot goes on in a fresh jet from the hangar. The mission continues; one that is finished starts again.</summary>
        public void Take(GameObject aircraft)
        {
            if (Current == Phase.Complete)
            {
                if (Wingman != null) Destroy(Wingman.gameObject);
                foreach (var b in Bandits) if (b != null) Destroy(b.gameObject);
                Wingman = null; foreach (var t in strikeTargets) if (t != null) t.Repair();
                Begin(aircraft, Kind); return;
            }
            var before = Player; Fly(aircraft); landedTime = 0f;
            foreach (var s in samSites) if (s != null && s.target == before) s.target = Player;
            if (Wingman != null) Wingman.leader = Player;
            foreach (var b in Bandits) if (b != null && b.target == before) b.target = Player;
        }

        void OnEnable() => WorldOrigin.Shifted += OnShift;
        void OnDisable() { CombatTarget.AnyDestroyed -= OnDestroyed; WorldOrigin.Shifted -= OnShift; }
        void OnShift(Vector3 by) { runwayThreshold += by; if (hud != null && hud.Waypoint.HasValue) hud.Waypoint += by; }

        void Say(string id, float cooldown = 0f, bool urgent = false) { if (radio != null) radio.Say(id, cooldown, urgent); }

        void OnDestroyed(CombatTarget victim, CombatTarget by)
        {
            if (Current == Phase.Idle || victim == null) return;
            bool wing = Wingman != null && by == Wingman.Self;
            if (victim.team == Team.Hostile)
            {
                if (wing) WingmanKills++; else if (victim.airborne) AirKills++; else GroundKills++;
                Say(victim.airborne ? "wing_splash" : "wing_hit_target", 6f);
            }
        }

        void Update() => Step(Time.deltaTime);

        public void Step(float dt)
        {
            if (Current == Phase.Idle || flight == null) return;
            Seconds += dt; phaseTime += dt;
            var s = flight.State;
            if (damage != null && (damage.Crashed || damage.Disabled))
            {
                if (!lost) { lost = true; SortieSettings.Debrief = Report("AIRCRAFT LOST"); }
                return;
            }
            if (!saidStart)
            {
                saidStart = true;
                if (s.onGround) Say(flight.engines.All(e => e.State == EngineState.Running) ? TakeoffLine : "tower_start");
            }
            if (Current == Phase.Ground && s.onGround && phaseTime > 6f && flight.engines.All(e => e.State == EngineState.Running)) Say(TakeoffLine, 9999f);
            if (!flown && !s.onGround && s.airspeed > 80f && s.altitude > 60f) { flown = true; Airborne(); }
            if (Current == Phase.Ground)          // taxi cue: the start of the runway, until the jet stands on it
            {
                bool there = Flat(runwayThreshold) < 120f || !s.onGround;
                Waypoint(there ? null : runwayThreshold + Vector3.up * 3f, there ? "" : "RUNWAY");
            }
            Threats(dt);
            switch (Current)
            {
                case Phase.Transit: Transit(); break;
                case Phase.Canyon: Canyon(); break;
                case Phase.Attack: Attack(dt); break;
                case Phase.Fighters: Fighters(); break;
                case Phase.ReturnToBase: Home(dt); break;
                case Phase.Complete: break;       // the pilot decides: hangar for the next sortie, or the pause board to leave
            }
        }

        string TakeoffLine => Kind == MissionKind.FreeFlight ? "tower_free" : "tower_takeoff";

        void Go(Phase p) { Current = p; phaseTime = 0f; }

        void Waypoint(Vector3? p, string label) { if (hud != null) { hud.Waypoint = p; hud.WaypointLabel = label; } }

        void Airborne()
        {
            Say("wing_airborne");
            Vector3 fwd = Vector3.ProjectOnPlane(Player.transform.forward, Vector3.up).normalized;
            Wingman = Spawn(wingmanPrefab, Player.Position - fwd * 1800f + Vector3.Cross(Vector3.up, fwd) * 500f + Vector3.up * 350f, fwd, Team.Friendly, "KESTREL 2");
            if (Wingman != null) { Wingman.leader = Player; Wingman.mode = AiJet.Mode.Formation; Wingman.missiles = 4; }
            Say("wing_inposition");
            if (Kind == MissionKind.CanyonStrike)
            {
                Go(Phase.Transit); Say("lh_canyon");
                var w = FindAnyObjectByType<WeatherController>();
                if (w != null && w.weather == WeatherKind.Storm) Say("lh_storm");
            }
            else if (Kind == MissionKind.AirSuperiority) { Go(Phase.Fighters); Say("lh_cap"); }
            else Go(Phase.ReturnToBase);
        }

        AiJet Spawn(GameObject prefab, Vector3 p, Vector3 forward, Team team, string label)
        {
            if (prefab == null) return null;
            p.y = Mathf.Max(p.y, WorldTerrain.HeightAt(p) + 300f);
            var go = Instantiate(prefab, p, Quaternion.LookRotation(forward));
            go.name = label;
            var t = go.GetComponent<CombatTarget>(); t.team = team; t.displayName = label;
            var ai = go.GetComponent<AiJet>(); ai.Initialise();
            return ai;
        }

        void Transit()
        {
            Vector3 entry = terrain != null && terrain.canyonRoute.Length > 0 ? terrain.canyonRoute[0] : Vector3.zero;
            Waypoint(entry + Vector3.up * 160f, "CANYON");
            if (Flat(entry) < 2200f || RouteIndex(out float off) > 3 && off < 900f) { Go(Phase.Canyon); Say("lh_canyon_in"); }
        }

        float Flat(Vector3 p) => Vector2.Distance(new Vector2(p.x, p.z), new Vector2(Player.Position.x, Player.Position.z));

        int RouteIndex(out float distance)
        {
            distance = float.MaxValue; int best = 0;
            if (terrain == null) return 0;
            for (int i = 0; i < terrain.canyonRoute.Length; i++) { float d = Flat(terrain.canyonRoute[i]); if (d < distance) { distance = d; best = i; } }
            return best;
        }

        void Canyon()
        {
            var r = terrain.canyonRoute; int i = RouteIndex(out _);
            Waypoint(r[Mathf.Min(i + 28, r.Length - 1)] + Vector3.up * 150f, "RIVER");     // points are 60 m apart
            if (Flat(terrain.lakeCentre) > 7000f && i < r.Length - 60) return;
            Go(Phase.Attack); Say("lh_target");
            if (weapons != null) weapons.SetMode(MasterMode.Ground);
        }

        void Attack(float dt)
        {
            CombatTarget next = null; float best = float.MaxValue;
            foreach (var t in strikeTargets) if (t != null && t.Alive) { float d = Flat(t.Position); if (d < best) { best = d; next = t; } }
            if (next != null)
            {
                Waypoint(next.Position, "TARGET");
                wingShot -= dt;
                if (wingShot <= 0f && Wingman != null && Wingman.Self.Alive && Vector3.Distance(Wingman.Self.Position, next.Position) < 9000f)
                {
                    wingShot = 26f;
                    var far = strikeTargets.Where(t => t != null && t.Alive).OrderByDescending(t => Flat(t.Position)).First();   // leaves the nearest to the leader
                    Missile.Launch(MissileKind.Strike, Wingman.transform.position - Wingman.transform.up * 3f, Wingman.transform.forward, Wingman.Velocity, Wingman.Self, far, Wingman.missileVisual, Wingman.missileTrail);
                }
                return;
            }
            Say("lh_targets_done"); Go(Phase.Fighters); if (weapons != null) weapons.SetMode(MasterMode.Air);
        }

        void Fighters()
        {
            Bandits.RemoveAll(b => b == null || !b.Self.Alive);
            if (Bandits.Count > 0)
            {
                Waypoint(null, "");
                if (Wingman != null && Wingman.Self.Alive && (Wingman.target == null || !Wingman.target.Alive))
                {
                    Wingman.target = Bandits[Bandits.Count - 1].Self; Wingman.mode = AiJet.Mode.Attack; Say("wing_engage", 25f);
                }
                foreach (var b in Bandits)
                {
                    // fighters that run too far come back; nobody leaves the island
                    if (b.target == null || !b.target.Alive) b.target = Player;
                }
                phaseTime = 0f;
                return;
            }
            if (Wingman != null && Wingman.mode == AiJet.Mode.Attack) Wingman.mode = AiJet.Mode.Formation;
            int waves = Kind == MissionKind.CanyonStrike ? 1 : fighterWaves;
            if (Wave >= waves)
            {
                if (phaseTime < 2f) return;
                Say("lh_clear"); Go(Phase.ReturnToBase); return;
            }
            if (phaseTime < (Wave == 0 ? 9f : 14f)) return;
            Wave++; Say(Wave == 1 ? "lh_bandits" : "lh_wave");
            int count = Kind == MissionKind.CanyonStrike ? 2 : Mathf.Min(1 + Wave, 4);
            Vector3 dir = Quaternion.Euler(0f, Random.Range(-35f, 35f), 0f) * Vector3.forward;
            for (int i = 0; i < count; i++)
            {
                Vector3 p = Player.Position + dir * 11000f + Vector3.Cross(Vector3.up, dir) * (i - (count - 1) * 0.5f) * 600f; p.y = Mathf.Max(Player.Position.y, 1200f) + i * 120f;
                var b = Spawn(banditPrefab, p, -dir, Team.Hostile, "BANDIT");
                if (b == null) continue;
                b.mode = AiJet.Mode.Attack; b.target = i == count - 1 && count > 1 && Wingman != null && Wingman.Self.Alive ? Wingman.Self : Player;
                b.missiles = 1; b.radarMissiles = Kind == MissionKind.CanyonStrike || Wave >= 2 ? 1 : 0; b.notchError = 26f - 6f * Wave; b.maxG = 5.5f + 0.5f * Wave; b.aimError = 1.6f - 0.25f * Wave;
                Bandits.Add(b);
            }
        }

        void Threats(float dt)
        {
            int n = 0; bool seen = false;
            foreach (var s in samSites) if (s != null) { n += s.Launched; seen |= s.Tracking > 0.2f; }
            if (n > samSeen) { SamLaunches += n - samSeen; samSeen = n; Say("wing_missile", 8f, true); }
            detectTime = seen ? detectTime + dt : 0f;
            if (detectTime > 0.8f && Current == Phase.Canyon) Say("lh_detected", 25f);
            if (weapons != null && weapons.Incoming != null && weapons.Incoming.Kind is MissileKind.HeatSeeker or MissileKind.Radar) Say("wing_missile", 18f, true);
        }

        void Home(float dt)
        {
            var s = flight.State; bool free = Kind == MissionKind.FreeFlight;
            if (!free || Flat(runwayThreshold) > 9000f) Waypoint(runwayThreshold + Vector3.up * 30f, "BASE"); else Waypoint(null, "");
            if (!s.onGround && Flat(runwayThreshold) < 9000f && phaseTime > 60f) Say("tower_land", 9999f);
            landedTime = s.onGround && s.groundSpeed < 12f && phaseTime > 5f ? landedTime + dt : 0f;
            if (landedTime < 2.5f) return;
            Say("tower_landed"); SortieSettings.Debrief = Report("SORTIE COMPLETE");
            if (free) { Waypoint(null, ""); phaseTime = 0f; landedTime = -100000f; return; }     // free flight: stay in the cockpit
            Go(Phase.Complete); Waypoint(null, "");
        }

        public int Score => AirKills * 500 + GroundKills * 300 + WingmanKills * 100 + (Wingman != null && Wingman.Self.Alive ? 250 : 0);

        string Report(string title) =>
            $"{title}   {Mathf.FloorToInt(Seconds / 60f)}:{Mathf.FloorToInt(Seconds % 60f):00}\nFighters {AirKills}   Ground targets {GroundKills}   Wingman {WingmanKills}   Launches survived {SamLaunches}   SCORE {(lost ? Score / 2 : Score)}";
    }
}
