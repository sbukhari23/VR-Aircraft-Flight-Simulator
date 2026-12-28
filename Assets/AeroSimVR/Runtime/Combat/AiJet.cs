using UnityEngine;

namespace AeroSimVR.Combat
{
    /// <summary>
    /// Computer-flown jet (wingmen and bandits). A point-mass energy model: thrust against drag that grows with speed and
    /// with the square of the g pulled, weight along the flight path, a g limit that falls with speed, and a roll before
    /// every turn. Steered by simple tactics: hold formation, fly a route, attack, or break away when a missile is
    /// coming. It avoids the ground, and is destroyed if it hits it. Kinematic: many of these must run on the headset.
    /// </summary>
    [RequireComponent(typeof(CombatTarget))]
    public sealed class AiJet : MonoBehaviour
    {
        public enum Mode { Formation, Route, Attack }

        public Mode mode = Mode.Route;
        [Header("Performance")]
        [Min(1)] public float maxG = 7f;
        public float minSpeed = 110f, cruiseSpeed = 200f, maxSpeed = 300f;
        [Tooltip("Full thrust divided by weight, m/s^2. In level flight it equals the drag at maxSpeed.")]
        [Min(1)] public float acceleration = 7.5f;
        [Tooltip("Lowest speed that still carries 1 g, m/s: the g available grows with the square of speed over this.")]
        [Min(30)] public float stallSpeed = 85f;
        [Tooltip("Drag of a turn: m/s^2 lost per g squared at 200 m/s.")]
        [Min(0)] public float turnDrag = 0.2f;
        [Min(10)] public float rollRate = 130f;
        [Min(20)] public float terrainClearance = 120f;

        [Header("Formation")]
        public CombatTarget leader;
        [Tooltip("Slot in the leader's frame (right, up, forward), metres.")]
        public Vector3 slot = new(28f, -2f, -30f);

        [Header("Route")]
        public Vector3[] route = System.Array.Empty<Vector3>();
        public bool loopRoute = true;

        [Header("Attack")]
        public CombatTarget target;
        public int missiles = 2, radarMissiles = 0, flares = 8, chaff = 10;
        [Tooltip("Seconds between missile shots; gunnery error in degrees.")]
        public float missileInterval = 14f, aimError = 0.9f;
        public GameObject missileVisual, radarVisual;
        [Tooltip("How well it flies the notch against a radar missile: degrees it misses the exact right angle by.")] [Min(0)] public float notchError = 14f;
        public Material missileTrail;

        public Vector3 Velocity { get; private set; }
        public CombatTarget Self { get; private set; }
        public bool Evading { get; private set; }
        /// <summary>It has launched a missile.</summary>
        public event System.Action<MissileKind> Fired;

        float speed, pull, push, nextMissile, nextRadar = 3f, nextFlare, gunTimer, breakTimer, notchOff, react = -1f;
        int routeIndex;
        Vector3 up = Vector3.up, breakDir;
        bool initialised;

        void Start() => Initialise();
        void OnEnable() => World.WorldOrigin.Shifted += OnShift;
        void OnDisable() => World.WorldOrigin.Shifted -= OnShift;
        void OnShift(Vector3 by) { for (int i = 0; i < route.Length; i++) route[i] += by; }

        public void Initialise()
        {
            if (initialised) return;
            initialised = true;
            Self = GetComponent<CombatTarget>();
            speed = cruiseSpeed; pull = 1f; push = acceleration * 0.5f; Velocity = transform.forward * speed; up = transform.up;
            nextMissile = 6f;
            Self.SetVelocity(Velocity);
        }

        void FixedUpdate() => Step(Time.fixedDeltaTime);

        public void Step(float dt)
        {
            if (!initialised) Initialise();
            if (!Self.Alive) { Fall(dt); return; }
            Vector3 p = transform.position;
            Vector3 want; float wantSpeed = cruiseSpeed;
            nextMissile -= dt; nextRadar -= dt; nextFlare -= dt; Self.Heat = push > acceleration * 0.8f ? 1.25f : 0.85f; breakTimer -= dt;

            var threat = Missile.NearestIncoming(Self, out float threatRange);
            // a radar missile is heard as soon as its own radar is on, a heat seeker is only seen when it is close
            bool heard = threat != null && threatRange < (threat.RadarGuided ? 6500f : 3800f);
            // nobody turns in the same instant: a good pilot needs one second, a poor one three
            if (!heard) react = -1f; else if (react < 0f) react = Random.Range(0.03f, 0.10f) * (notchError + 4f); else react = Mathf.Max(0f, react - dt);
            Evading = heard && react <= 0f;
            if (Evading)
            {
                Vector3 los = (threat.transform.position - p).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, los).normalized;
                if (Vector3.Dot(side, transform.forward) < 0f) side = -side;
                if (notchOff == 0f) notchOff = Random.Range(-1f, 1f) * notchError + 0.01f;
                // radar: fly across its path and down into the ground return, chaff once there. Heat: turn hard, flares.
                want = Quaternion.AngleAxis(threat.RadarGuided ? notchOff : 0f, Vector3.up) * side + Vector3.down * (threat.RadarGuided ? 0.35f : 0.25f); wantSpeed = maxSpeed;
                if (nextFlare <= 0f && threatRange < (threat.RadarGuided ? 4200f : 2600f) && (threat.RadarGuided ? chaff > 0 : flares > 0))
                {
                    nextFlare = threat.RadarGuided ? 1.0f : 1.1f; if (threat.RadarGuided) chaff--; else flares--;
                    Countermeasures.Drop(p - transform.forward * 8f, Velocity * 0.7f + Vector3.down * 20f + transform.right * Random.Range(-18f, 18f), Self.team, threat.RadarGuided);
                }
            }
            else if (mode == Mode.Formation && leader != null) { FlyFormation(dt); return; }
            else if (mode == Mode.Attack && target != null && target.Alive) want = Attack(p, dt, ref wantSpeed);
            else want = FollowRoute(p);
            if (!Evading) notchOff = 0f;

            Steer(p, want, wantSpeed, dt);
        }

        Vector3 FollowRoute(Vector3 p)
        {
            if (route.Length == 0) return Quaternion.AngleAxis(20f, Vector3.up) * Vector3.ProjectOnPlane(transform.forward, Vector3.up);   // lazy orbit
            Vector3 to = route[routeIndex] - p;
            if (to.magnitude < 900f) routeIndex = loopRoute ? (routeIndex + 1) % route.Length : Mathf.Min(routeIndex + 1, route.Length - 1);
            return to;
        }

        Vector3 Attack(Vector3 p, float dt, ref float wantSpeed)
        {
            Vector3 to = target.Position - p; float range = to.magnitude;
            Vector3 fwd = transform.forward;
            float off = Vector3.Angle(fwd, to);
            bool chased = range < 1800f && off > 115f && Vector3.Angle(target.transform.forward, -to) < 35f;
            if (chased || breakTimer > 0f)
            {
                if (breakTimer <= 0f)
                {
                    breakTimer = Random.Range(2.5f, 5f);
                    breakDir = Vector3.Cross(Vector3.up, fwd) * (Random.value < 0.5f ? 1f : -1f) + Vector3.up * Random.Range(-0.4f, 0.6f);
                }
                wantSpeed = maxSpeed;
                return breakDir + fwd * 0.2f;
            }
            if (range < 260f) { breakTimer = 2f; breakDir = Vector3.up * 0.7f + transform.right; }   // avoid ramming
            wantSpeed = range > 3500f ? maxSpeed : Mathf.Clamp(target.Velocity.magnitude + (range - 500f) * 0.08f, minSpeed + 30f, maxSpeed);
            if (missiles > 0 && nextMissile <= 0f && off < 22f && range > 700f && range < 5200f && World.WorldTerrain.LineOfSight(p, target.Position))
            {
                nextMissile = missileInterval; missiles--;
                Missile.Launch(MissileKind.HeatSeeker, p + transform.forward * 9f - transform.up * 2f, fwd, Velocity, Self, target, missileVisual, missileTrail); Fired?.Invoke(MissileKind.HeatSeeker);
            }
            if (radarMissiles > 0 && nextRadar <= 0f && off < 35f && range > 5500f && range < 15000f && World.WorldTerrain.LineOfSight(p, target.Position))
            {
                nextRadar = missileInterval * 1.5f; nextMissile = Mathf.Max(nextMissile, 6f); radarMissiles--;
                Missile.Launch(MissileKind.Radar, p + transform.forward * 9f - transform.up * 2f, fwd, Velocity, Self, target, radarVisual != null ? radarVisual : missileVisual, missileTrail); Fired?.Invoke(MissileKind.Radar);
            }
            Vector3 lead = GunFire.LeadPoint(p, Velocity, target.Position, target.Velocity);
            if (range < 900f && Vector3.Angle(fwd, lead - p) < 4f)
            {
                gunTimer += dt;
                while (gunTimer > 0.05f)
                {
                    gunTimer -= 0.05f;
                    GunFire.Fire(p + fwd * 9f, Quaternion.Euler(Random.insideUnitSphere * aimError) * fwd, Velocity, Self, true);
                }
            }
            return range < 1500f ? lead - p : to + target.Velocity * Mathf.Min(range / 500f, 3f);
        }

        /// <summary>g the wing can give at this speed, up to the structural limit.</summary>
        public float AvailableG(float v) => Mathf.Clamp(v * v / (stallSpeed * stallSpeed), 0.5f, maxG);

        void Steer(Vector3 p, Vector3 want, float wantSpeed, float dt)
        {
            want = want.sqrMagnitude > 1e-4f ? want.normalized : transform.forward;
            Vector3 fwd = Velocity.sqrMagnitude > 1f ? Velocity.normalized : transform.forward;
            float available = AvailableG(speed);

            // Ground: room left above the terrain ahead once the present dive has been pulled out (radius v^2 / (n - 1) g).
            float ground = World.WorldTerrain.HighestAhead(p, Velocity, 6f);
            float radius = speed * speed / (Mathf.Max(available - 1f, 0.6f) * 9.81f), dive = Mathf.Max(0f, -fwd.y);
            float room = p.y - ground - terrainClearance - radius * (1f - Mathf.Sqrt(1f - dive * dive)) - dive * speed * 1.2f;
            if (room < 250f)
            {
                Vector3 level = Vector3.ProjectOnPlane(fwd.y < -0.7f ? transform.up : fwd, Vector3.up).normalized;
                want = Vector3.Slerp(want, (level + Vector3.up * 0.8f).normalized, Mathf.Clamp01(1f - room / 250f));
            }
            // Slow: no climbing until there is speed to climb with.
            else if (speed < minSpeed * 1.25f && want.y > 0f) want = Vector3.ProjectOnPlane(want, Vector3.up).normalized + Vector3.down * 0.12f;
            want.Normalize();

            // Turn: roll the lift onto the turn first, then pull.
            float angle = Vector3.Angle(fwd, want) * Mathf.Deg2Rad;
            Vector3 perp = Vector3.ProjectOnPlane(want, fwd); perp = perp.sqrMagnitude > 1e-6f ? perp.normalized : up;
            float gWanted = Mathf.Min(angle * 1.4f * speed / 9.81f, available);
            Vector3 lift = Vector3.ProjectOnPlane(perp * gWanted + Vector3.up, fwd);
            Vector3 roof = Vector3.ProjectOnPlane(up, fwd).normalized;
            float off = lift.sqrMagnitude > 1e-6f ? Vector3.SignedAngle(roof, lift, fwd) : 0f;
            up = Quaternion.AngleAxis(Mathf.Clamp(off * Mathf.Min(1f, 4f * dt), -rollRate * dt, rollRate * dt), fwd) * roof;
            float aligned = Mathf.Clamp01(Mathf.Cos(off * Mathf.Deg2Rad));
            pull = Mathf.MoveTowards(pull, gWanted * aligned * aligned, 7f * dt);
            Vector3 next = Vector3.RotateTowards(fwd, want, pull * 9.81f / Mathf.Max(speed, 40f) * dt, 0f).normalized;

            // Speed: thrust - drag - weight along the path; the throttle takes about a second to act.
            float fast = speed / maxSpeed, slow = 200f / Mathf.Max(speed, 60f);
            float drag = acceleration * fast * fast + turnDrag * Mathf.Max(1f, pull * pull) * slow * slow;
            float throttle = Mathf.Clamp((wantSpeed - speed) * 0.5f + drag + 9.81f * fwd.y, 0f, acceleration + turnDrag);
            push = Mathf.MoveTowards(push, throttle, acceleration * dt);
            float brake = Mathf.Clamp((speed - wantSpeed - 12f) * 0.1f, 0f, 3f);
            speed = Mathf.Max(speed + (push - drag - brake - 9.81f * fwd.y) * dt, stallSpeed * 0.7f);

            Velocity = next * speed;
            p += Velocity * dt;
            transform.SetPositionAndRotation(p, Quaternion.LookRotation(next, up));
            Self.SetVelocity(Velocity);
            if (p.y < World.WorldTerrain.HeightAt(p) + 2f) HitGround(p);
        }

        /// <summary>Flown into the ground: the jet is lost at once.</summary>
        void HitGround(Vector3 p)
        {
            Self.Damage(Self.maxHealth * 10f, p, null);
            CombatEffects.Explosion(p, 30f, Vector3.zero);
            gameObject.SetActive(false);
        }

        void FlyFormation(float dt)
        {
            Vector3 lv = leader.Velocity;
            Vector3 p = transform.position;
            bool slow = lv.magnitude < 85f;
            if (slow)
            {
                // Leader on the ground or landing: hold overhead.
                Vector3 centre = leader.Position + Vector3.up * 700f;
                Vector3 r = Vector3.ProjectOnPlane(p - centre, Vector3.up);
                Vector3 orbit = Vector3.Cross(Vector3.up, r.sqrMagnitude > 1f ? r.normalized : Vector3.right) * 1400f + (r.sqrMagnitude > 1f ? r.normalized : Vector3.right) * 1600f;
                Vector3 goal = centre + Vector3.ClampMagnitude(orbit, 1900f) + Vector3.up * slot.x;
                Steer(p, goal - p, cruiseSpeed * 0.8f, dt);
                return;
            }
            Quaternion frame = Quaternion.LookRotation(lv.normalized, Vector3.Slerp(Vector3.up, leader.transform.up, 0.6f));
            Vector3 station = leader.Position + frame * slot;
            float floor = World.WorldTerrain.HeightAt(station) + 35f;
            if (station.y < floor) station.y = floor;
            Vector3 error = station - p;
            if (error.magnitude > 260f)
            {
                Steer(p, error + lv * Mathf.Clamp(error.magnitude / 400f, 0.5f, 6f), Mathf.Clamp(lv.magnitude + error.magnitude * 0.12f * Mathf.Sign(Vector3.Dot(error, lv)), minSpeed, maxSpeed), dt);
                return;
            }
            // Close in: match velocity and slide into the slot, with a slow breathing motion so it does not look glued on.
            float t = Time.time + slot.x;
            Vector3 breathe = new Vector3(Mathf.Sin(t * 0.7f), Mathf.Sin(t * 0.9f + 1f) * 0.6f, Mathf.Sin(t * 0.5f + 2f)) * 0.7f;
            Vector3 desired = lv + (error + frame * breathe) * 0.9f;
            Velocity = Vector3.MoveTowards(Velocity, desired, 45f * dt);
            speed = Velocity.magnitude;
            up = Vector3.Slerp(up, leader.transform.up, 1f - Mathf.Exp(-2.5f * dt));
            transform.SetPositionAndRotation(p + Velocity * dt, Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(Velocity.normalized, up), 1f - Mathf.Exp(-6f * dt)));
            Self.SetVelocity(Velocity);
        }

        /// <summary>Shot down: burning, tumbling fall until it hits the ground.</summary>
        void Fall(float dt)
        {
            Velocity += (Physics.gravity * 1.2f - Velocity * 0.05f) * dt;
            Vector3 p = transform.position + Velocity * dt;
            transform.SetPositionAndRotation(p, transform.rotation * Quaternion.Euler(20f * dt, 35f * dt, 190f * dt));
            CombatEffects.Glow(p, Velocity * 0.6f, 6f, 0.15f, new Color(1f, 0.6f, 0.25f, 1f));
            if (Random.value < dt * 30f) CombatEffects.Smoke(p, Velocity * 0.1f, 8f, 6f, new Color(0.1f, 0.1f, 0.1f, 0.8f));
            if (p.y > World.WorldTerrain.HeightAt(p)) return;
            CombatEffects.Explosion(p, 30f, Vector3.zero);
            gameObject.SetActive(false);
        }
    }
}
