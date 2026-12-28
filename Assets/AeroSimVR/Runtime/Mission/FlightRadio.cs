using AeroSimVR.Combat;
using AeroSimVR.World;
using UnityEngine;

namespace AeroSimVR.Mission
{
    using Flight;

    /// <summary>
    /// What is said on the radio in every kind of flight, from the airport as on the island (2026-12-28): ground and tower from
    /// start-up to parking, the pilot's own weapon, kill, fuel and emergency calls, the practice range, and now and then other
    /// traffic. Missions add their controller and wingman (<see cref="MissionDirector"/>). It comes with the pilot
    /// (CockpitPilotRig) and needs battery power; without a RadioKit in the project it does nothing.
    /// </summary>
    [RequireComponent(typeof(FlightModel)), DefaultExecutionOrder(50)]     // after the mission: the wingman's warning comes first
    public sealed class FlightRadio : MonoBehaviour
    {
        /// <summary>The runway of the home field in true coordinates (WorldOrigin.True): its start, its direction and its length.</summary>
        public sealed class Airfield
        {
            public Vector3 start; public float heading, length;
            /// <summary>x = right of the centre line, y = height, z = along the runway.</summary>
            public Vector3 Local(Vector3 inScene) => Quaternion.Euler(0f, -heading, 0f) * (WorldOrigin.True(inScene) - start);
        }

        public enum Step { Parked, StartApproved, Taxi, Cleared, Departed, Away, Inbound, ClearedToLand, Down }

        /// <summary>Set by the world that is loaded; null = nobody in the tower.</summary>
        public static Airfield Home;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => Home = null;

        public Step Now { get; private set; }

        const float HoldLine = 80f;        // the holding positions of both bases are nearer to the centre line than this, the taxiways farther

        FlightModel flight; AircraftSystems systems; AircraftDamage damage; WeaponSystem weapons; RadioChannel radio;
        float timer, airborne, trafficIn = 30f, dry; int kills, traffic, loaded = -1; bool joker, bingo, gearWarned, rangeAsked; Missile watched, announced;

        readonly System.Collections.Generic.HashSet<string> declared = new();

        /// <summary>Called when a pilot sits down.</summary>
        public static FlightRadio Attach(GameObject jet)
        {
            if (!Application.isPlaying || Resources.Load<RadioKit>("RadioKit") == null || !jet.TryGetComponent(out FlightModel _)) return null;
            if (!jet.TryGetComponent(out FlightRadio r)) r = jet.AddComponent<FlightRadio>();
            r.enabled = true; return r;
        }

        void OnEnable()
        {
            flight = GetComponent<FlightModel>(); systems = GetComponent<AircraftSystems>(); damage = GetComponent<AircraftDamage>(); weapons = GetComponent<WeaponSystem>();
            if (weapons != null) weapons.Fired += OnFired; if (damage != null) damage.Failure += OnFailure; CombatTarget.AnyDestroyed += OnDestroyed;
        }

        void OnDisable()
        {
            if (weapons != null) weapons.Fired -= OnFired; if (damage != null) damage.Failure -= OnFailure; CombatTarget.AnyDestroyed -= OnDestroyed;
            if (radio != null) radio.Powered = false;
        }

        void Say(string id, float cooldown = 0f, bool urgent = false, float fresh = 60f) { if (radio != null) radio.Say(id, cooldown, urgent, fresh); }

        void Update()
        {
            if (radio == null) { radio = RadioChannel.Get(transform.parent); if (radio == null) { enabled = false; return; } }
            bool power = (systems == null || systems.BatteryOn) && (damage == null || !damage.Crashed);
            radio.Powered = power; if (!power || flight.engines == null) return;
            float dt = Time.deltaTime; timer += dt;
            if (Home != null) Tower(dt, Home.Local(transform.position));
            Fight(dt); Fuel(); Traffic(dt);
        }

        bool Running { get { foreach (var e in flight.engines) if (e.State != EngineState.Running) return false; return flight.engines.Length > 0; } }
        void Go(Step s) { Now = s; timer = 0f; }

        void Tower(float dt, Vector3 at)
        {
            var s = flight.State; float side = Mathf.Abs(at.x), past = Mathf.Max(-at.z, at.z - Home.length, 0f), away = Mathf.Sqrt(side * side + past * past);
            bool near = away < 6000f;
            if (s.onGround)
            {
                airborne = 0f;
                if (!near) return;
                switch (Now)
                {
                    case Step.Parked:
                        if (timer < 2.5f) return;
                        if (Running) Go(Step.Taxi); else { Say("tower_start"); Go(Step.StartApproved); }
                        break;
                    case Step.StartApproved:
                        if (!Running || timer < 2f) return;
                        Say("lead_taxi"); Say("tower_taxi"); Go(Step.Taxi);
                        break;
                    case Step.Taxi:
                        if (side > HoldLine || past > 200f || !Running) return;
                        Say("lead_ready"); Say("tower_takeoff"); Say("lead_takeoff"); Go(Step.Cleared);
                        break;
                    case Step.Departed: case Step.Away: case Step.Inbound: case Step.ClearedToLand:
                        if (s.groundSpeed > 15f || timer < 3f) return;
                        Say("tower_landed"); Go(Step.Down);
                        break;
                    case Step.Down:                 // off the runway: ready for another flight
                        if (side > HoldLine + 20f) Go(Running ? Step.Taxi : Step.Parked);
                        break;
                }
                return;
            }
            airborne += dt;
            if (Now < Step.Departed)
            {
                if (s.airspeed < 75f || at.y < 40f) return;
                bool range = FindAnyObjectByType<PracticeRange>() != null;
                if (near && Now != Step.Parked) Say(range ? "tower_departure_range" : "tower_departure", 0f, false, 12f);
                gearWarned = false; rangeAsked = !range; Go(near ? Step.Departed : Step.Away);
                return;
            }
            if (Now == Step.Down) Go(Step.Departed);
            if (!rangeAsked && airborne > 14f && away > 2500f) { rangeAsked = true; Say("lead_range"); Say("range_hot"); }
            if (Now == Step.Departed && (away > 9000f || airborne > 150f)) Go(Step.Away);

            Vector3 v = Quaternion.Euler(0f, -Home.heading, 0f) * flight.Body.linearVelocity;
            if (Now == Step.Away && away < 11000f && at.y < 2500f && away > 1500f && Vector2.Angle(new Vector2(v.x, v.z), new Vector2(-at.x, Home.length * 0.5f - at.z)) < 30f)
            {
                if (timer < 4f) return;             // holds a course towards the field
                Say("lead_inbound", 90f); Say("tower_inbound", 90f); Go(Step.Inbound); return;
            }
            if (Now == Step.Away) { if (away > 11000f || timer > 5f && away < 1500f) timer = 0f; }
            // on final, from either side
            bool north = v.z > 0f; float to = north ? -at.z : at.z - Home.length;
            bool final = airborne > 25f && to > 0f && to < 7500f && side < 250f + to * 0.2f && Mathf.Abs(v.x) < Mathf.Abs(v.z) * 0.5f && at.y < 150f + to * 0.16f && v.y < 3f;
            if (Now is Step.Departed or Step.Away or Step.Inbound && final)
            {
                Say(north ? "tower_land" : "tower_land_18"); Say(systems != null && systems.GearDownAndLocked ? "lead_land" : "lead_land_nogear"); gearWarned = false; Go(Step.ClearedToLand);
            }
            else if (Now == Step.ClearedToLand)
            {
                if (final && !gearWarned && to < 1800f && at.y < 200f && systems != null && !systems.GearDown) { gearWarned = true; Say("tower_gear", 0f, true); }
                if (timer > 20f && !final && (at.y > 250f || to > 3000f)) Go(Step.Departed);        // went around
            }
        }

        void OnFired(Weapon w) => Say(w switch { Weapon.HeatSeeker => "lead_fox2", Weapon.Radar => "lead_fox3", Weapon.Strike => "lead_rifle", _ => "lead_away" }, 0f, false, 4f);

        void OnDestroyed(CombatTarget victim, CombatTarget by)
        {
            if (weapons == null || by == null || by != weapons.Self || victim == null || victim.team != Team.Hostile) return;
            if (victim.airborne) Say("lead_splash" + Mathf.Min(++kills, 6), 0f, false, 8f); else Say("lead_hit", 6f, false, 6f);
        }

        void Fight(float dt)
        {
            if (weapons == null) return;
            if (weapons.Firing && weapons.Selected == Weapon.Gun && weapons.Armed && weapons.Rounds(Weapon.Gun) > 0) Say("lead_guns", 14f, false, 2f);
            var shot = weapons.LastShot;
            if (shot != null && shot != announced && shot.Kind == MissileKind.Radar && shot.Active) { announced = shot; Say("lead_pitbull", 0f, false, 3f); }
            var threat = weapons.Incoming;
            if (threat != null && threat != watched) { watched = threat; Say("lead_defending", 15f, true, 4f); }
            int left = weapons.heatSeekers + weapons.radarMissiles + weapons.strikeMissiles + weapons.guidedBombs + weapons.smallBombs + weapons.bombs;
            if (left > 0) { loaded = left; dry = 0f; } else if (loaded > 0 && (dry += dt) > 8f) { loaded = 0; Say("lead_winchester"); }
        }

        void Fuel()
        {
            float full = flight.config != null ? flight.config.fuelKg : 0f; if (full <= 0f || flight.State.onGround) return;
            float part = flight.FuelKg / full;
            if (!bingo && part < 0.18f) { bingo = joker = true; Say("lead_bingo"); } else if (!joker && part < 0.30f) { joker = true; Say("lead_joker"); }
        }

        /// <summary>The call for a failure as the damage model reports it; null if it is none to declare an emergency for.</summary>
        public static string EmergencyCall(string what) =>
            what.StartsWith("ENG") && what.EndsWith("FIRE") ? "lead_fire" : what.StartsWith("ENG") && what.EndsWith("FAILED") ? "lead_engine" :
            what.StartsWith("HYD") && what.EndsWith("FAILED") ? "lead_hyd" : what.StartsWith("GEN") && what.EndsWith("FAILED") ? "lead_elec" : what.EndsWith("JAMMED") ? "lead_jam" : null;

        void OnFailure(string what)
        {
            string id = EmergencyCall(what);
            if (id == null || declared.Contains(id) || flight.State.onGround) return;       // each kind once; the tower answers the first
            Say(id); if (Home != null && declared.Count == 0) Say("tower_emergency"); declared.Add(id);
        }

        /// <summary>Somebody else on the frequency, only while it is quiet and the field is near enough to hear.</summary>
        void Traffic(float dt)
        {
            if (Home == null || radio.Silence < 6f) return;
            if ((trafficIn -= dt) > 0f) return;
            trafficIn = Random.Range(22f, 45f);
            Vector3 at = Home.Local(transform.position); if (at.y > 3000f || new Vector2(at.x, at.z).magnitude > 15000f || Now is Step.ClearedToLand || weapons != null && weapons.Incoming != null) return;
            radio.Say(new[] { "amb_" + (traffic++ % 8 + 1) }, 0f, false, 1f, true);
        }
    }
}
