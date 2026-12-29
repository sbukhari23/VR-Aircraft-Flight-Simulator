using System;
using AeroSimVR.Flight;
using UnityEngine;

namespace AeroSimVR.Combat
{
    /// <summary>Append only (serialised).</summary>
    public enum Weapon { Gun, HeatSeeker, Radar, Strike, GuidedBomb, Bomb, SmallBomb }
    /// <summary>A/A: gun, AIM-9X, AIM-120 against aircraft. A/G: AGM-65, bombs and gun against targets on the ground.</summary>
    public enum MasterMode { Air, Ground }

    /// <summary>
    /// The player's weapons: cannon, heat- and radar-guided missiles, AGM-65, satellite guided and plain bombs, flares and
    /// chaff. Picks and locks targets in front of the nose, works out the launch zone, fires from the stations of the chosen
    /// loadout, and opens the weapon bay on aircraft that have one. Nothing leaves the jet while the master arm is SAFE, the
    /// wheels are on the ground or the battery is off.
    /// </summary>
    [RequireComponent(typeof(FlightModel))]
    public sealed class WeaponSystem : MonoBehaviour
    {
        [Header("Loadout")]
        public int gunRounds = 480, heatSeekers = 2, radarMissiles = 4, strikeMissiles = 4, flareCount = 60, chaffCount = 60, guidedBombs = 0, smallBombs = 0, bombs = 0;
        public string guidedBombName = "GBU-38";
        [Tooltip("Stations and what may hang on them; chosen in the briefing.")] public StationPair[] stations = Array.Empty<StationPair>();
        [Tooltip("Bodies of the weapons, in the order of the Weapon enum (gun empty).")] public GameObject[] weaponVisuals = Array.Empty<GameObject>();
        [Header("Mounts (aircraft local)")]
        public Vector3 gunMuzzle = new(0.55f, 0.35f, 6.4f);
        public Vector3[] missileMounts = { new(-0.25f, -0.95f, -0.6f), new(0.25f, -0.95f, -0.6f) };
        public Vector3[] flareMounts = { new(-0.9f, -0.75f, -5.5f), new(0.9f, -0.75f, -5.5f) };
        [Tooltip("Internal weapon bay: missiles wait for the doors.")]
        public bool internalBay;
        public GameObject missileVisual;
        public Material missileTrail;
        [Header("Sound")]
        public AudioClip gunLoop, lockTone, seekTone, launchWarning, flareClip;

        /// <summary>The pilot's head while the helmet display is on: targets are chosen by looking at them, and the missiles accept
        /// targets much further off the nose. Null = the nose of the aircraft decides.</summary>
        [System.NonSerialized] public Transform sight;
        public Weapon Selected { get; private set; } = Weapon.HeatSeeker;
        public MasterMode Mode { get; private set; }
        /// <summary>Stations picked (index of the option per pair).</summary>
        public int[] Picks { get; private set; }
        public LaunchZone Zone { get; } = new();
        /// <summary>Plain bomb: where it would come down if released now.</summary>
        public Vector3? ImpactPoint { get; private set; }
        /// <summary>The last guided weapon fired, while it is on its way.</summary>
        public Missile LastShot { get; private set; }
        public float TargetRange { get; private set; } = float.MaxValue;
        public CombatTarget Target { get; private set; }
        public float LockProgress { get; private set; }
        public bool Locked => LockProgress >= 1f && HasAim;
        /// <summary>A place on the ground chosen by looking at it, for weapons that need no contact: the AGM-65 locks its picture on whatever
        /// it sees there, satellite guided bombs take the coordinates.</summary>
        public Vector3? Spot { get; private set; }
        public bool HasAim => Target != null || Spot.HasValue;
        /// <summary>What the weapon would fly to.</summary>
        public Vector3 AimPoint => Target != null ? Target.Position : Spot ?? transform.position + transform.forward * 1000f;
        public static bool TakesSpots(Weapon w) => w is Weapon.Strike or Weapon.GuidedBomb or Weapon.SmallBomb;
        public bool InRange { get; private set; }
        public static bool IsBomb(Weapon w) => w is Weapon.Bomb or Weapon.GuidedBomb or Weapon.SmallBomb;
        /// <summary>The bomb may go: the diamond stands in the middle circle of the release rings (<see cref="Avionics.Symbology"/>). Without an aim a plain bomb falls where the pipper is.</summary>
        public bool InBasket => IsBomb(Selected) && HasAim && InRange && (Selected == Weapon.Bomb || Locked);
        /// <summary>Way to the aim over the ground, what the reach of a guided bomb is measured by.</summary>
        public float GroundRange => Vector3.ProjectOnPlane(AimPoint - transform.position, Vector3.up).magnitude;
        public bool Firing { get; private set; }
        /// <summary>0 closed … 1 open; the bay animator follows it.</summary>
        public float BayDemand { get; private set; }
        public CombatTarget Self { get; private set; }
        public Missile Incoming { get; private set; }
        public float IncomingRange { get; private set; } = float.MaxValue;
        public bool Tracked { get; private set; }      // a SAM radar is tracking us
        public event Action<Weapon> Fired;

        FlightModel flight; AircraftSystems systems;
        float gunTimer, bayTimer, pendingLaunch = -1f, flareCooldown, scanTimer;
        int mount, round, flareBurst;
        AudioSource gunVoice, toneVoice, warnVoice;
        SamSite[] sams = Array.Empty<SamSite>();

        static readonly Weapon[] AirWeapons = { Weapon.HeatSeeker, Weapon.Radar, Weapon.Gun }, GroundWeapons = { Weapon.Strike, Weapon.GuidedBomb, Weapon.SmallBomb, Weapon.Bomb, Weapon.Gun };
        static Weapon[] Of(MasterMode m) => m == MasterMode.Air ? AirWeapons : GroundWeapons;
        readonly Weapon[] last = { Weapon.HeatSeeker, Weapon.Strike };
        readonly System.Collections.Generic.List<(Weapon weapon, Transform place)> hanging = new();
        float loadMass, extraDrag, impactTimer, zoneTimer; bool massDone;

        AircraftInternals internals; bool internalsKnown;
        void Awake() => Initialise();

        public void Initialise()
        {
            flight = GetComponent<FlightModel>(); systems = GetComponent<AircraftSystems>(); Self = GetComponent<CombatTarget>();
            if (Picks == null && stations.Length > 0) ApplyLoadout(LoadoutTotal.Preset(stations, LoadoutPreset.Mixed));
            if (!Application.isPlaying) return;
            gunVoice = Voice("Audio_Gun", gunLoop, true); toneVoice = Voice("Audio_Lock", null, true); warnVoice = Voice("Audio_MissileWarning", launchWarning, true);
        }

        AudioSource Voice(string name, AudioClip clip, bool loop)
        {
            var go = new GameObject(name); go.transform.SetParent(transform, false); go.transform.localPosition = new Vector3(0f, 0.9f, 4.4f);
            var a = go.AddComponent<AudioSource>(); a.clip = clip; a.loop = loop; a.playOnAwake = false; a.spatialBlend = 0.3f; a.dopplerLevel = 0f; a.volume = 0f;
            return a;
        }

        // ------------------------------------------------------------------ loadout
        /// <summary>Hangs the chosen weapons on the jet: counts, weight, drag, and what is seen under the wings.</summary>
        public void ApplyLoadout(int[] picks)
        {
            var t = LoadoutTotal.Of(stations, picks); Picks = (int[])picks.Clone();
            heatSeekers = t.heat; radarMissiles = t.radar; strikeMissiles = t.strike; guidedBombs = t.guided; smallBombs = t.small; bombs = t.bombs; guidedBombName = t.bomb;
            // the jet's weight and drag were tuned with the mixed load
            var usual = LoadoutTotal.Of(stations, LoadoutTotal.Preset(stations, LoadoutPreset.Mixed));
            loadMass = t.mass - usual.mass; extraDrag = internalBay ? 0f : t.drag - usual.drag; massDone = false;
            hanging.Clear();
            for (int i = 0; i < stations.Length; i++)
            {
                if (stations[i].options.Length == 0) continue;
                var o = stations[i].options[Mathf.Clamp(picks[i], 0, stations[i].options.Length - 1)];
                for (int k = 0; k < Mathf.Max(stations[i].left.Length, stations[i].right.Length); k++)
                    foreach (var side in new[] { stations[i].left, stations[i].right })
                        if (k < side.Length && side[k] != null) Hang(side[k], k < o.countA ? o.a : k < o.countA + o.countB ? o.b : (Weapon?)null);
            }
            Selected = Rounds(Weapon.HeatSeeker) > 0 ? Weapon.HeatSeeker : Rounds(Weapon.Radar) > 0 ? Weapon.Radar : Weapon.Gun; Mode = MasterMode.Air; last[1] = Weapon.Strike;
        }

        void Hang(Transform place, Weapon? w)
        {
            foreach (Transform c in place) if (c.name == "Hung") { c.name = "Old"; c.gameObject.SetActive(false); if (Application.isPlaying) Destroy(c.gameObject); else DestroyImmediate(c.gameObject); break; }
            place.gameObject.SetActive(w.HasValue);
            if (!w.HasValue) return;
            var visual = Visual(w.Value);
            if (visual != null)
            {
                var v = Instantiate(visual, place); v.name = "Hung"; v.SetActive(true);
                v.transform.localPosition = Vector3.zero; v.transform.localRotation = Quaternion.identity;
            }
            hanging.Add((w.Value, place));
        }

        GameObject Visual(Weapon w) => (int)w < weaponVisuals.Length && weaponVisuals[(int)w] != null ? weaponVisuals[(int)w] : w == Weapon.Gun ? null : missileVisual;

        /// <summary>Mode-independent: flying, powered and alive. Radar, seekers and countermeasures work, weapons may still be safe.</summary>
        public bool Ready => flight != null && !flight.State.onGround && (systems == null || systems.BatteryOn) && (Self == null || Self.Alive);
        public bool MasterArm => systems == null || systems.Get(SwitchFunction.MasterArm) == 1;
        /// <summary>The trigger was pulled on SAFE: the displays point at the switch for two seconds.</summary>
        public bool ArmReminder => Time.time < remindUntil && !MasterArm;
        float remindUntil = -1f;
        public void RemindArm() => remindUntil = Time.time + 2f;
        /// <summary>Where the target stands in the launch zone: "SHOOT", "IN RNG", "FAR", "CLOSE", "GUNS", "DROP" or nothing.</summary>
        public string Call
        {
            get
            {
                if (!HasAim) return "";
                switch (Selected)
                {
                    case Weapon.Gun: return Locked && InRange ? "GUNS" : "";
                    case Weapon.Bomb: return InRange ? "DROP" : "";
                    case Weapon.GuidedBomb: case Weapon.SmallBomb: return InBasket ? "DROP" : InRange ? "NO LOCK" : Zone.Max > 0f && GroundRange <= Zone.Min ? "CLOSE" : "FAR";
                }
                if (TargetRange < Zone.Min) return "CLOSE";
                if (!InRange) return "FAR";
                return !Locked ? "" : TargetRange < Zone.NoEscape ? "SHOOT" : "IN RNG";
            }
        }
        /// <summary>The trigger works.</summary>
        public bool Armed => Ready && MasterArm;

        public int Rounds(Weapon w) => w switch { Weapon.Gun => gunRounds, Weapon.HeatSeeker => heatSeekers, Weapon.Radar => radarMissiles, Weapon.Strike => strikeMissiles, Weapon.GuidedBomb => guidedBombs, Weapon.SmallBomb => smallBombs, _ => bombs };

        public string Name(Weapon w) => w == Weapon.GuidedBomb ? guidedBombName : Label(w);
        public static string Label(Weapon w) => w switch { Weapon.Gun => "GUN", Weapon.HeatSeeker => "AIM-9X", Weapon.Radar => "AIM-120", Weapon.Strike => "AGM-65", Weapon.GuidedBomb => "GBU-38", Weapon.SmallBomb => "GBU-39", _ => "MK-82" };

        public MissileKind KindOf(Weapon w) => w switch { Weapon.HeatSeeker => MissileKind.HeatSeeker, Weapon.Radar => MissileKind.Radar, Weapon.Strike => MissileKind.Strike, Weapon.GuidedBomb => MissileKind.GuidedBomb, Weapon.SmallBomb => MissileKind.SmallBomb, _ => MissileKind.Bomb };

        /// <summary>(range m at which the sensor still sees a target, half cone deg, lock seconds) for a weapon.</summary>
        public static (float range, float cone, float lockSeconds) Envelope(Weapon w) => w switch
        {
            Weapon.Gun => (1500f, 25f, 0f),
            Weapon.HeatSeeker => (11000f, 28f, 0.9f),
            Weapon.Radar => (45000f, 45f, 1.6f),
            Weapon.Strike => (13000f, 35f, 0.35f),
            Weapon.GuidedBomb or Weapon.SmallBomb => (40000f, 60f, 0.1f),
            _ => (20000f, 60f, 0f),
        };

        /// <summary>Half cone around the nose in which this weapon locks: wider with the helmet sight, but inside what its seeker can see.</summary>
        public float Cone(Weapon w) => sight == null ? Envelope(w).cone : w switch { Weapon.Gun => Envelope(w).cone, Weapon.HeatSeeker => 80f, Weapon.Radar => 60f, _ => 60f };

        /// <summary>Next weapon of this mode that has rounds left.</summary>
        public void CycleWeapon()
        {
            var list = Of(Mode); int at = Array.IndexOf(list, Selected);
            for (int i = 1; i <= list.Length; i++) { var w = list[(at + i + list.Length) % list.Length]; if (Rounds(w) > 0) { Select(w); return; } }
        }

        /// <summary>A/A or A/G, back on the weapon last used there.</summary>
        public void SetMode(MasterMode m)
        {
            if (m == Mode) return;
            Mode = m; Target = null; Spot = null; LockProgress = 0f; Selected = last[(int)m];
            if (Rounds(Selected) <= 0) CycleWeapon();
        }
        public void ToggleMode() => SetMode(Mode == MasterMode.Air ? MasterMode.Ground : MasterMode.Air);

        public void Select(Weapon w)
        {
            if (Selected == w) return;
            if (w != Weapon.Gun) { var m = w is Weapon.HeatSeeker or Weapon.Radar ? MasterMode.Air : MasterMode.Ground; if (m != Mode) { Mode = m; Target = null; } }
            Selected = w; last[(int)Mode] = w; LockProgress = 0f; InRange = false; zoneTimer = 0f;
        }

        /// <summary>The pilot's head, also without the helmet sight; null when nobody looks out of the cockpit.</summary>
        [NonSerialized] public Transform head;
        /// <summary>Contacts are shown up to this range, metres.</summary>
        public const float SightRange = 40000f;
        const float LookCone = 12f;
        readonly System.Collections.Generic.List<CombatTarget> taken = new(); Vector3 lastLook; float lastPress = -99f;

        bool Hostile(CombatTarget t) => t != null && t.Alive && t != Self && t.team == Team.Hostile && Vector3.Distance(t.Position, transform.position) < 45000f;

        /// <summary>The contact nearest to the middle of the pilot's view, in the air or on the ground (one that suits the present mode
        /// wins if two are about equally near); null if there is none within twelve degrees.</summary>
        public CombatTarget LookedAt() => LookedAt(null);
        CombatTarget LookedAt(System.Collections.Generic.List<CombatTarget> without)
        {
            Transform eye = sight != null ? sight : head; if (eye == null) return null;
            CombatTarget best = null; float least = LookCone;
            foreach (var t in CombatTarget.All)
            {
                if (!Hostile(t) || without != null && without.Contains(t)) continue;
                float a = Vector3.Angle(eye.forward, t.Position - eye.position); if (a > LookCone) continue;
                if (t.airborne != (Mode == MasterMode.Air)) a += 2f;
                if (a < least) { least = a; best = t; }
            }
            return best;
        }

        /// <summary>The pilot's button. Takes what the pilot looks at, whether it flies or stands on the ground (A/A or A/G follows); pressed
        /// again with the same look it goes on to the next contact there, one after the other. With nothing in view it steps outward.</summary>
        public void NextTarget()
        {
            Transform eye = sight != null ? sight : head;
            if (eye != null)
            {
                bool again = Time.time - lastPress < 4f && Vector3.Angle(lastLook, eye.forward) < 4f; lastPress = Time.time; lastLook = eye.forward;
                if (!again) taken.Clear();
                if (Mode == MasterMode.Ground && TakesSpots(Selected) && !Near(eye) && World.WorldTerrain.Ray(eye.position, eye.forward, SpotReach, out var place)) { SetSpot(place); return; }      // at any angle: the lock waits until the nose is near enough
                if (Target != null && !taken.Contains(Target)) taken.Add(Target);
                var next = LookedAt(taken);
                if (next == null && again) { taken.Clear(); taken.Add(Target); next = LookedAt(taken); }      // all of them had their turn
                if (next == null && Target != null && LookedAt() == Target) return;                           // the only one there
                if (next != null)
                {
                    taken.Add(next); Spot = null; SetMode(next.airborne ? MasterMode.Air : MasterMode.Ground);
                    Target = next; LockProgress = 0f; return;
                }
            }
            StepTarget();
        }

        const float SpotReach = 15000f;
        /// <summary>A contact stands close to the middle of the view: the pilot means it, not the ground next to it.</summary>
        bool Near(Transform eye) { var t = LookedAt(); return t != null && Vector3.Angle(eye.forward, t.Position - eye.position) < 4f; }
        /// <summary>Aims at a place on the ground instead of a contact.</summary>
        public void SetSpot(Vector3 place) { Target = null; Spot = place; LockProgress = 0f; zoneTimer = 0f; }

        /// <summary>Next contact of this mode outward from the direction of view or the nose.</summary>
        void StepTarget()
        {
            float current = Target != null ? Angle(Target) : -1f; CombatTarget next = null, first = null; float bestNext = 999f, bestFirst = 999f;
            foreach (var t in CombatTarget.All)
            {
                if (!Valid(t) || t == Target) continue;
                float a = Angle(t);
                if (a > current && a < bestNext) { bestNext = a; next = t; }
                if (a < bestFirst) { bestFirst = a; first = t; }
            }
            if (next == null) next = first;
            if (next != null) { Target = next; Spot = null; LockProgress = 0f; }
        }

        /// <summary>A friendly missile is already on its way to this target.</summary>
        static bool Engaged(CombatTarget t)
        {
            foreach (var m in Missile.All) if (m != null && m.Live && (m.Target == t || m.Aimed(t)) && m.Owner != null && m.Owner.team == Team.Friendly) return true;
            return false;
        }

        /// <summary>The target closest to the nose that nobody is shooting at yet; false if there is none.</summary>
        bool SelectFree()
        {
            CombatTarget best = null; float angle = 999f;
            foreach (var t in CombatTarget.All) { if (!Valid(t) || Engaged(t)) continue; float a = Angle(t); if (a < angle) { angle = a; best = t; } }
            if (best == null) return false;
            if (best != Target) { Target = best; LockProgress = 0f; }
            return true;
        }

        /// <summary>Angle from where the pilot looks (helmet sight) or from the nose.</summary>
        float Angle(CombatTarget t) => sight != null ? Vector3.Angle(sight.forward, t.Position - sight.position) : OffNose(t);
        float OffNose(CombatTarget t) => OffNose(t.Position);
        float OffNose(Vector3 at) => Vector3.Angle(transform.forward, at - transform.position);

        bool Valid(CombatTarget t) => Hostile(t) && t.airborne == (Mode == MasterMode.Air);

        void Update()
        {
            Step(Time.deltaTime);
            Sounds();
        }

        /// <summary>Targeting, lock, bay and gun timing. Public for tests.</summary>
        public void Step(float dt)
        {
            flareCooldown -= dt; bayTimer -= dt; scanTimer -= dt;
            Incoming = Self != null ? Missile.NearestIncoming(Self, out float d) : null;
            IncomingRange = Incoming != null ? Vector3.Distance(Incoming.transform.position, Self.Position) : float.MaxValue;
            if (scanTimer <= 0f)
            {
                scanTimer = 1f;
                sams = Application.isPlaying ? FindObjectsByType<SamSite>(FindObjectsInactive.Exclude, FindObjectsSortMode.None) : Array.Empty<SamSite>();
            }
            if (Self != null) Self.Heat = Heat();
            Load(dt);
            Tracked = false;
            foreach (var s in sams) if (s != null && s.Tracking > 0.15f) Tracked = true;

            if (Spot.HasValue && !TakesSpots(Selected)) { Spot = null; LockProgress = 0f; }
            if (!Valid(Target)) { Target = null; if (!Spot.HasValue) LockProgress = 0f; }
            if (!HasAim && !SelectFree()) StepTarget();
            var env = Envelope(Selected);
            InRange = false; TargetRange = float.MaxValue;
            Vector3 v = flight != null && flight.Body != null ? flight.Body.linearVelocity : transform.forward * 200f;
            if (HasAim)
            {
                Vector3 at = AimPoint, moving = Target != null ? Target.Velocity : Vector3.zero;
                float range = TargetRange = Vector3.Distance(at, transform.position);
                bool cone = OffNose(at) < Cone(Selected);
                if (Selected == Weapon.Gun) InRange = range < env.range;
                else if (Selected != Weapon.Bomb)
                {
                    // the bomb falls behind the line of sight: its reach is measured over the ground
                    if (Selected is Weapon.GuidedBomb or Weapon.SmallBomb) range = GroundRange;
                    if ((zoneTimer -= dt) <= 0f)
                    {
                        // 24 trial flights at once for the first answer, then one at a time; out of reach is looked at again twice a second
                        if (Zone.Max <= 0f) { Zone.Solve(KindOf(Selected), transform.position, v, at, moving); zoneTimer = Zone.Max <= 0f ? 0.5f : 0.04f; }
                        else { Zone.Step(KindOf(Selected), transform.position, v, at, moving); zoneTimer = Zone.Max <= 0f ? 0f : 0.04f; }
                    }
                    InRange = range > Zone.Min && range < Zone.Max;
                }
                bool seen = cone && TargetRange < env.range && Ready && (Selected is Weapon.GuidedBomb or Weapon.SmallBomb or Weapon.Bomb || World.WorldTerrain.LineOfSight(transform.position, at + Vector3.up * 4f));
                LockProgress = env.lockSeconds <= 0f ? (seen ? 1f : 0f) : Mathf.Clamp01(LockProgress + (seen ? dt / env.lockSeconds : -dt * 1.5f));
            }
            Impact(dt, v);
            if (LastShot != null && !LastShot.Live) LastShot = null;

            // battle damage: a wrecked radar cannot guide radar missiles, a wrecked gun does not fire
            if (internals == null && !internalsKnown) { internalsKnown = true; internals = GetComponent<AircraftInternals>(); }
            if (Selected == Weapon.Radar && internals != null && !internals.RadarWorks) LockProgress = 0f;
            if (Firing && Selected == Weapon.Gun && Armed && (internals == null || internals.GunWorks)) FireGun(dt); else gunTimer = 0f;

            bool manualBay = systems != null && internalBay && systems.Get(SwitchFunction.WeaponBay) == 1;
            BayDemand = internalBay && (manualBay || bayTimer > 0f) ? 1f : 0f;
            if (pendingLaunch >= 0f)
            {
                pendingLaunch -= dt;
                if (pendingLaunch < 0f) Release();
            }
            if (flareBurst > 0 && flareCooldown <= 0f) DropPair();
        }

        /// <summary>Weight and drag of the chosen load against the one the jet was tuned with.</summary>
        void Load(float dt)
        {
            var body = flight != null ? flight.Body : null; if (body == null) return;
            if (!massDone) { massDone = true; body.mass = Mathf.Max(1000f, body.mass + loadMass); }
            if (extraDrag != 0f && dt > 0f && Application.isPlaying) dragForce = -body.linearVelocity * body.linearVelocity.magnitude * 0.5f * Atmosphere.Density(flight.State.altitude) * extraDrag;
        }
        Vector3 dragForce;
        void FixedUpdate() { if (extraDrag != 0f && flight != null && flight.Body != null) flight.Body.AddForce(dragForce); }

        float Heat()
        {
            if (flight == null || flight.engines == null || flight.engines.Length == 0) return 1f;
            float h = 0f; foreach (var e in flight.engines) h = Mathf.Max(h, e == null || e.State == EngineState.Off ? 0.4f : e.Afterburner ? 1.4f : Mathf.Lerp(0.55f, 1f, e.Spool)); return h;
        }

        /// <summary>Plain bomb: keeps the point of impact up to date and says when it lies on the target.</summary>
        void Impact(float dt, Vector3 v)
        {
            if (Selected != Weapon.Bomb || !Ready) { ImpactPoint = null; return; }
            impactTimer -= dt; if (impactTimer <= 0f || !ImpactPoint.HasValue) { impactTimer = 0.03f; ImpactPoint = LaunchZone.Fall(transform.position + v * ReleaseDelay, v - transform.up * 3f, out var at, out _) ? at : null; }
            if (ImpactPoint.HasValue && Target != null) InRange = Vector3.Distance(ImpactPoint.Value, Target.Position) < Target.hitRadius + 22f;
        }

        void OnEnable() => World.WorldOrigin.Shifted += OnShift;
        void OnDisable() => World.WorldOrigin.Shifted -= OnShift;
        void OnShift(Vector3 by) { if (ImpactPoint.HasValue) ImpactPoint += by; if (Spot.HasValue) Spot += by; }

        /// <summary>Seconds from the trigger until the weapon leaves: the doors of a bay have to open first. The bomb sight counts them in.</summary>
        public float ReleaseDelay => internalBay && BayDemand < 1f ? 0.16f : 0.02f;

        Weapon? heldFor;      // trigger held on a bomb that may not go yet

        /// <summary>Trigger state. Missiles leave on the press edge, the gun fires while held. A bomb leaves when the diamond is in the middle circle: at once, or as
        /// soon as it gets there while the trigger is held.</summary>
        public bool Trigger(bool pressed)
        {
            bool edge = pressed && !Firing;
            Firing = pressed;
            if (edge) heldFor = IsBomb(Selected) && HasAim && !InBasket ? Selected : null;
            else if (!pressed || heldFor != Selected) heldFor = null;
            if (heldFor.HasValue && InBasket) { heldFor = null; return FireMissile(); }
            if (!edge || Selected == Weapon.Gun) return false;
            return FireMissile();
        }

        public bool FireMissile()
        {
            // no contact and no spot: the AGM-65 takes what lies under the pilot's (or the nose's) cross
            if (Armed && Selected == Weapon.Strike && !HasAim && pendingLaunch < 0f)
            {
                Transform eye = sight != null ? sight : transform;
                if (World.WorldTerrain.Ray(eye.position, eye.forward, SpotReach, out var place) && OffNose(place) < Cone(Selected)) { SetSpot(place); LockProgress = 1f; }
            }
            if (!Armed || (Selected != Weapon.Bomb && !Locked) || Selected == Weapon.Gun || Rounds(Selected) <= 0 || pendingLaunch >= 0f) return false;
            if (IsBomb(Selected) && HasAim && !InBasket) return false;      // the diamond is not in the circle
            fired = Selected;
            pendingLaunch = ReleaseDelay; bayTimer = 2.2f;
            return true;
        }

        void Release()
        {
            pendingLaunch = -1f; var w = fired;
            if ((w != Weapon.Bomb && !HasAim) || w != Selected || Rounds(w) <= 0) return;
            switch (w) { case Weapon.HeatSeeker: heatSeekers--; break; case Weapon.Radar: radarMissiles--; break; case Weapon.Strike: strikeMissiles--; break; case Weapon.GuidedBomb: guidedBombs--; break; case Weapon.SmallBomb: smallBombs--; break; case Weapon.Bomb: bombs--; break; default: return; }
            var kind = KindOf(w);
            Vector3 from = transform.TransformPoint(missileMounts[mount++ % missileMounts.Length]);
            for (int i = 0; i < hanging.Count; i++)
            {
                if (hanging[i].weapon != w || hanging[i].place == null || !hanging[i].place.gameObject.activeInHierarchy) continue;
                from = hanging[i].place.position; hanging[i].place.gameObject.SetActive(false); hanging.RemoveAt(i); break;
            }
            Vector3 v = flight.Body != null ? flight.Body.linearVelocity : transform.forward * 150f;
            if (flight.Body != null) flight.Body.mass = Mathf.Max(1000f, flight.Body.mass - Stores.Mass(w, guidedBombName));
            if (!internalBay) extraDrag -= Stores.Drag(w);
            // rail launch for the AIM-9X, all others are pushed off downwards
            var m = Missile.Launch(kind, from, transform.forward, v - transform.up * (w == Weapon.HeatSeeker ? 1f : w == Weapon.Bomb ? 3f : 7f), Self, Target, Visual(w), missileTrail, Target == null ? Spot : null);
            if (w != Weapon.Bomb) LastShot = m;
            Fired?.Invoke(w);
            if (!Spot.HasValue && w is Weapon.Strike or Weapon.GuidedBomb or Weapon.SmallBomb or Weapon.Radar) SelectFree();      // move on to a target without a missile on it
            if (Rounds(w) <= 0) CycleWeapon();
        }
        Weapon fired;

        void FireGun(float dt)
        {
            gunTimer += dt;
            const float interval = 1f / 50f;
            Vector3 v = flight.Body != null ? flight.Body.linearVelocity : Vector3.zero;
            while (gunTimer >= interval && gunRounds > 0)
            {
                gunTimer -= interval; gunRounds--; round++;
                Vector3 dir = Quaternion.Euler(UnityEngine.Random.insideUnitSphere * 0.25f) * transform.forward;
                GunFire.Fire(transform.TransformPoint(gunMuzzle), dir, v, Self, round % 3 == 0);
            }
            CombatEffects.Glow(transform.TransformPoint(gunMuzzle), v, 1.1f, 0.03f, new Color(1f, 0.8f, 0.5f, 1f));
            if (gunRounds <= 0) CycleWeapon();
        }

        /// <summary>One programme: three pairs of flares with a bundle of chaff each side. Works with the master arm on SAFE too.</summary>
        public void DropFlares() { if (Ready && flareCount + chaffCount > 0 && flareBurst == 0) flareBurst = 3; }

        void DropPair()
        {
            flareBurst--; flareCooldown = 0.28f;
            Vector3 v = flight.Body != null ? flight.Body.linearVelocity : Vector3.zero;
            foreach (var m in flareMounts)
            {
                if (flareCount + chaffCount <= 0) { flareBurst = 0; return; }
                var team = Self != null ? Self.team : Team.Friendly; Vector3 at = transform.TransformPoint(m), side = transform.right * Mathf.Sign(m.x);
                if (flareCount > 0) { flareCount--; Countermeasures.Drop(at, v * 0.85f - transform.up * 22f + side * 14f, team); }
                if (chaffCount > 0) { chaffCount--; Countermeasures.Drop(at, v * 0.8f - transform.up * 10f + side * 20f, team, true); }
            }
            if (toneVoice != null && flareClip != null) { toneVoice.volume = Mathf.Max(toneVoice.volume, 0.35f); toneVoice.PlayOneShot(flareClip, 0.8f); };
        }

        void Sounds()
        {
            Loop(gunVoice, gunLoop, Firing && Selected == Weapon.Gun && Armed && gunRounds > 0, 1.1f * Audio.CabinAcoustics.Outside);
            bool seeking = Ready && Selected is not (Weapon.Bomb or Weapon.GuidedBomb or Weapon.SmallBomb) && Selected != Weapon.Gun && Target != null && LockProgress > 0.02f;
            Loop(toneVoice, Locked ? lockTone : seekTone, seeking, (Locked ? 0.24f : 0.13f) * Audio.CabinAcoustics.Helmet);
            Loop(warnVoice, launchWarning, Incoming != null || Tracked, (Incoming != null ? 0.42f : 0.12f) * Audio.CabinAcoustics.Helmet);
            if (warnVoice != null) warnVoice.pitch = Incoming != null ? Mathf.Lerp(1.6f, 1f, Mathf.Clamp01(IncomingRange / 5000f)) : 0.6f;
        }

        static void Loop(AudioSource a, AudioClip clip, bool on, float volume)
        {
            if (a == null) return;
            // short ramps instead of hard cuts: a loop that stops in the middle of a wave clicks
            if (on && clip != null)
            {
                if (a.clip != clip) { a.clip = clip; a.volume = 0f; a.Play(); } else if (!a.isPlaying) { a.volume = 0f; a.Play(); }
                a.volume = Mathf.MoveTowards(a.volume, volume, Time.unscaledDeltaTime * 25f);
            }
            else if (a.isPlaying && a.loop) { a.volume = Mathf.MoveTowards(a.volume, 0f, Time.unscaledDeltaTime * 12f); if (a.volume <= 0f) a.Stop(); }
        }
    }
}
