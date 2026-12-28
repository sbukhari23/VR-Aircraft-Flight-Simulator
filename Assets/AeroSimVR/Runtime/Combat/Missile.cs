using System.Collections.Generic;
using AeroSimVR.Flight;
using UnityEngine;

namespace AeroSimVR.Combat
{
    /// <summary>Append only (serialised).</summary>
    public enum MissileKind { HeatSeeker, Radar, Strike, SurfaceToAir, GuidedBomb, SmallBomb, Bomb }

    /// <summary>
    /// Everything that is dropped or launched. Rocket boost, then coasting against drag that thins out with height and grows
    /// with every hard turn; proportional navigation; and a seeker of its own kind:
    /// <list type="bullet">
    /// <item>Heat (AIM-9X): sees far to the side, turns hardest, burns out early. Flares can draw it off, more easily when the
    /// target's engines are cool. Chaff means nothing to it.</item>
    /// <item>Radar (AIM-120, launchers on the ground): fed by the launcher at first, with its own radar near the target ("active").
    /// Flares mean nothing to it. A target that flies across its path (the notch) disappears in the ground return, and then chaff
    /// works.</item>
    /// <item>Picture (AGM-65): locks on what it sees; not decoyed.</item>
    /// <item>Satellite guided bombs: glide to a point fixed at release. Plain bombs: just fall.</item>
    /// </list>
    /// Speeds, burn times and turn limits are set after published figures, ranges are scaled to the size of our world.
    /// </summary>
    public sealed class Missile : MonoBehaviour
    {
        [System.Serializable]
        public struct Spec
        {
            public float boostAccel, boostSeconds, maxSpeed, lifeSeconds, maxG, seekerDegrees, fuseRadius, damage, flareChance;
            /// <summary>Drag per speed squared at sea level (1/m), and the price of turning.</summary>
            public float drag, turnDrag;
            /// <summary>Chance that one bundle of chaff catches the seeker in the notch, and seconds in the notch until it loses the target.</summary>
            public float chaffChance, notchSeconds;
            /// <summary>Distance at which its own seeker takes over; closest useful shot; blast radius on the ground.</summary>
            public float activeRange, minRange, splash;
            /// <summary>Speed at which the fins reach the full turn limit at sea level.</summary>
            public float fullSpeed;
            public bool RadarGuided => chaffChance > 0f;
            public bool Falls => boostAccel <= 0f;
        }

        public static Spec SpecOf(MissileKind k) => k switch
        {
            MissileKind.HeatSeeker => new Spec { boostAccel = 160f, boostSeconds = 5f, maxSpeed = 860f, lifeSeconds = 24f, maxG = 50f, seekerDegrees = 90f, fuseRadius = 9f, damage = 105f, flareChance = 0.20f, drag = 0.00016f, turnDrag = 420f, minRange = 450f, splash = 14f, fullSpeed = 380f },
            MissileKind.Radar => new Spec { boostAccel = 140f, boostSeconds = 7.5f, maxSpeed = 1360f, lifeSeconds = 85f, maxG = 35f, seekerDegrees = 65f, fuseRadius = 12f, damage = 130f, drag = 0.000075f, turnDrag = 420f, chaffChance = 0.34f, notchSeconds = 1.7f, activeRange = 8000f, minRange = 1200f, splash = 18f, fullSpeed = 420f },
            MissileKind.Strike => new Spec { boostAccel = 62f, boostSeconds = 4f, maxSpeed = 420f, lifeSeconds = 70f, maxG = 16f, seekerDegrees = 80f, fuseRadius = 2f, damage = 240f, drag = 0.00005f, turnDrag = 300f, minRange = 900f, splash = 22f, fullSpeed = 260f },
            MissileKind.GuidedBomb => new Spec { maxSpeed = 420f, lifeSeconds = 120f, maxG = 6f, fuseRadius = 2f, damage = 320f, drag = 0.00002f, turnDrag = 260f, minRange = 500f, splash = 45f, fullSpeed = 230f },
            MissileKind.SmallBomb => new Spec { maxSpeed = 380f, lifeSeconds = 180f, maxG = 5f, fuseRadius = 2f, damage = 170f, drag = 0.000012f, turnDrag = 100f, minRange = 500f, splash = 24f, fullSpeed = 210f },
            MissileKind.Bomb => new Spec { maxSpeed = 420f, lifeSeconds = 90f, fuseRadius = 2f, damage = 320f, drag = 0.00003f, minRange = 300f, splash = 45f, fullSpeed = 230f },
            _ => new Spec { boostAccel = 210f, boostSeconds = 4f, maxSpeed = 820f, lifeSeconds = 22f, maxG = 22f, seekerDegrees = 70f, fuseRadius = 13f, damage = 85f, drag = 0.0001f, turnDrag = 420f, chaffChance = 0.38f, notchSeconds = 2.6f, activeRange = 99999f, minRange = 300f, splash = 18f, fullSpeed = 400f },
        };

        public MissileKind Kind { get; private set; }
        public CombatTarget Target { get; private set; }
        public CombatTarget Owner { get; private set; }
        public Vector3 Velocity { get; private set; }
        public bool Decoyed => decoy != null;
        /// <summary>The target is hidden in the notch: flying on where it was last seen.</summary>
        public bool Blind { get; private set; }
        public bool Live { get; private set; }
        /// <summary>Its own seeker has taken over.</summary>
        public bool Active { get; private set; }
        public bool RadarGuided => spec.RadarGuided;
        /// <summary>Seconds until it arrives at the present closing speed.</summary>
        public float TimeToGo { get; private set; } = 99f;
        /// <summary>Seconds until its own radar takes over (0 once active).</summary>
        public float TimeToActive { get; private set; }

        public static readonly List<Missile> All = new();

        /// <summary>Sideways speed (m/s) toward the missile below which a target is in the notch.</summary>
        public const float NotchSpeed = 48f;

        Spec spec;
        float age, smokeTimer, notched, blindFor, sightTimer, unsupported;
        Vector3 point, ghost, ghostVelocity; bool toPoint;
        Countermeasures.Flare decoy;
        readonly HashSet<int> seenFlares = new();
        TrailRenderer trail;

        /// <summary>Creates and launches a missile or bomb. visual may be null (tests); trailMaterial is optional. A satellite
        /// guided bomb flies to where the target is now, or to aimPoint; an AGM-65 without a target to the spot its picture is locked on.</summary>
        public static Missile Launch(MissileKind kind, Vector3 position, Vector3 direction, Vector3 platformVelocity,
                                     CombatTarget owner, CombatTarget target, GameObject visual, Material trailMaterial, Vector3? aimPoint = null)
        {
            var go = new GameObject("Missile " + kind);
            go.transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction));
            var m = go.AddComponent<Missile>();
            m.Kind = kind; m.spec = SpecOf(kind); m.Owner = owner; m.Velocity = platformVelocity; m.Live = true;
            if (kind is MissileKind.GuidedBomb or MissileKind.SmallBomb || kind == MissileKind.Strike && target == null && aimPoint.HasValue) { m.toPoint = true; m.point = aimPoint ?? (target != null ? target.Position : position + platformVelocity * 10f); }
            else if (kind != MissileKind.Bomb) m.Target = target;
            if (target != null) { m.ghost = target.Position; m.ghostVelocity = target.Velocity; }
            if (visual != null)
            {
                var v = Instantiate(visual, go.transform);
                v.transform.localPosition = Vector3.zero; v.transform.localRotation = Quaternion.identity; v.SetActive(true);
            }
            if (trailMaterial != null && !m.spec.Falls)
            {
                var t = m.trail = go.AddComponent<TrailRenderer>();
                t.sharedMaterial = trailMaterial; t.time = kind == MissileKind.HeatSeeker ? 3.5f : 5.5f; t.minVertexDistance = 14f;
                t.widthCurve = new AnimationCurve(new Keyframe(0f, 0.8f), new Keyframe(0.15f, 2.2f), new Keyframe(1f, 6f));
                t.startColor = new Color(0.95f, 0.95f, 0.95f, 0.8f); t.endColor = new Color(0.9f, 0.9f, 0.9f, 0f);
                t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            All.Add(m);
            if (!m.spec.Falls) CombatEffects.Launch(position);
            return m;
        }

        void OnEnable() => World.WorldOrigin.Shifted += OnShift;
        void OnDisable() { All.Remove(this); World.WorldOrigin.Shifted -= OnShift; }
        void OnShift(Vector3 by) { point += by; ghost += by; }
        void FixedUpdate() { if (Live) Step(Time.fixedDeltaTime); }

        /// <summary>A guided bomb on its way to this target's place.</summary>
        public bool Aimed(CombatTarget t) => toPoint && !t.airborne && (t.Position - point).sqrMagnitude < 900f;

        public static Missile NearestIncoming(CombatTarget t, out float distance)
        {
            Missile best = null; distance = float.MaxValue;
            foreach (var m in All)
            {
                if (m == null || !m.Live || m.Target != t || m.Decoyed) continue;
                float d = Vector3.Distance(m.transform.position, t.Position);
                if (d < distance) { distance = d; best = m; }
            }
            return best;
        }

        // ------------------------------------------------------------------ flight, shared with the launch zone computer
        public static float Thin(float altitude) => Atmosphere.Density(altitude) / Atmosphere.SeaLevelDensity;

        /// <summary>Sideways acceleration the guidance asks for, inside what the fins can give at this speed and height.</summary>
        public static Vector3 Guide(in Spec s, float thin, Vector3 p, Vector3 v, Vector3 aim, Vector3 aimVel)
        {
            float speed = Mathf.Max(v.magnitude, 1f), range = Vector3.Distance(p, aim); Vector3 dir = v / speed;
            if (s.Falls)
            {
                // glide in and drop onto the target: aim above it until close
                Vector2 flat = new(aim.x - p.x, aim.z - p.z);
                aim.y += Mathf.Clamp((flat.magnitude - 250f) * 0.30f, 0f, Mathf.Max(0f, p.y - aim.y) * 0.75f);
            }
            else if (range > 6000f && s.activeRange < 50000f && s.RadarGuided) aim.y += Mathf.Min((range - 6000f) * 0.20f, 3500f);      // climbs into thin air on long shots
            else if (s.splash > 20f && range > 2500f) aim.y += Mathf.Min((range - 2500f) * 0.10f, 500f);                                 // clears hills on the way
            Vector3 a = Navigate(p, v, aim, aimVel);
            Vector3 lift = Vector3.up * 9.81f; a += lift;                    // carries its own weight
            a -= dir * Vector3.Dot(a, dir);
            return Vector3.ClampMagnitude(a, s.maxG * 9.81f * Mathf.Clamp01(speed * speed * thin / (s.fullSpeed * s.fullSpeed) + 0.08f));
        }

        /// <summary>Velocity after dt with this sideways acceleration: thrust, drag, the cost of turning, and weight.</summary>
        public static Vector3 Fly(in Spec s, float thin, float age, Vector3 v, Vector3 lateral, float dt)
        {
            float speed = Mathf.Max(v.magnitude, 1f); Vector3 dir = v / speed;
            float along = age < s.boostSeconds ? s.boostAccel : 0f;
            along -= s.drag * thin * speed * speed + s.turnDrag * lateral.sqrMagnitude / Mathf.Max(speed * speed * thin, 2500f);
            v += (dir * along + lateral + Vector3.down * 9.81f) * dt;
            return Vector3.ClampMagnitude(v, s.maxSpeed);
        }

        /// <summary>One guidance and motion step.</summary>
        public void Step(float dt)
        {
            age += dt;
            Vector3 p = transform.position;
            bool boosting = age < spec.boostSeconds;
            float speed = Mathf.Max(Velocity.magnitude, 1f), thin = Thin(p.y);
            Vector3 dir = Velocity / speed;
            if (age < 0.05f) dir = transform.forward;

            Vector3 aim = default, aimVel = default; bool guided = false;
            if (toPoint) { aim = point; guided = true; }
            else if (Kind != MissileKind.Bomb) guided = Seek(p, dir, dt, out aim, out aimVel);

            Vector3 lateral = Vector3.zero;
            if (guided && age > (spec.Falls ? 0.8f : 0.25f)) lateral = Guide(spec, thin, p, Velocity, aim, aimVel);
            else if (!spec.Falls) { lateral = Vector3.up * 9.81f; lateral -= dir * Vector3.Dot(lateral, dir); }
            Velocity = Fly(spec, thin, age, Velocity, lateral, dt);
            Vector3 next = p + Velocity * dt;
            if (guided)
            {
                float range = Vector3.Distance(next, aim), closing = Mathf.Max(20f, Vector3.Dot(Velocity - aimVel, (aim - next).normalized));
                TimeToGo = range / closing; TimeToActive = Active || !spec.RadarGuided ? 0f : Mathf.Max(0f, (range - spec.activeRange) / closing);
            }

            // Proximity fuse against the target (swept, relative motion) and any other hostile on the way.
            if (age > 0.4f)
                foreach (var t in CombatTarget.All)
                {
                    if (t == null || !t.Alive || t == Owner || (Owner != null && t.team == Owner.team) || (spec.Falls && t.airborne)) continue;
                    if (GunFire.SegmentDistance(p, next - t.Velocity * dt, t.Position, out Vector3 c) > spec.fuseRadius + t.hitRadius * 0.4f) continue;
                    transform.position = c;
                    t.Damage(spec.damage, c, Owner);
                    if (!t.airborne) SplashGround(c, t);
                    Detonate(spec.Falls ? 24f : 12f);
                    return;
                }
            float ground = World.WorldTerrain.HeightAt(next);
            transform.position = next;
            if (Velocity.sqrMagnitude > 1f) transform.rotation = Quaternion.LookRotation(Velocity);
            if (next.y < ground) { SplashGround(next, null); Detonate(spec.Falls ? 24f : 16f); return; }
            if (age > spec.lifeSeconds || (!spec.Falls && !boosting && speed < (Kind == MissileKind.Strike ? 105f : 170f))) { Detonate(5f); return; }

            if (boosting)
            {
                CombatEffects.Glow(next - transform.forward * 1.6f, Velocity, 2.2f, 0.05f, new Color(1f, 0.8f, 0.5f, 1f));
                smokeTimer += dt;
            }
        }

        // ------------------------------------------------------------------ seeker
        bool Seek(Vector3 p, Vector3 dir, float dt, out Vector3 aim, out Vector3 aimVel)
        {
            aim = default; aimVel = default;
            if (decoy != null)
            {
                if (decoy.life <= 0f) return false;
                aim = decoy.position; aimVel = decoy.velocity; return true;
            }
            if (Target == null || !Target.Alive) return false;
            aim = Target.Position; aimVel = Target.Velocity;
            float range = Vector3.Distance(p, aim); Vector3 los = (aim - p) / Mathf.Max(range, 1f);
            if (!Active && (!spec.RadarGuided || range < spec.activeRange)) Active = true;
            if (age > 0.6f && Active && Vector3.Angle(dir, los) > spec.seekerDegrees) { Target = null; return false; }     // out of its view for good

            if (spec.RadarGuided && !Notch(p, los, dt, ref aim, ref aimVel)) return Target != null;
            CheckDecoys(p, dir, los);
            if (decoy != null) { aim = decoy.position; aimVel = decoy.velocity; }
            return true;
        }

        /// <summary>Radar only: false while the target is hidden (aim is then where it should be).</summary>
        bool Notch(Vector3 p, Vector3 los, float dt, ref Vector3 aim, ref Vector3 aimVel)
        {
            bool masked = false;
            if (Kind == MissileKind.SurfaceToAir)
            {
                // the launcher's radar guides it: behind a ridge the target is gone
                sightTimer -= dt;
                if (sightTimer <= 0f) { sightTimer = 0.25f; unsupported = Owner != null && !World.WorldTerrain.LineOfSight(Owner.Position + Vector3.up * 8f, aim) ? 1f : 0f; }
                masked = unsupported > 0f;
            }
            if (Active || masked)
            {
                bool inNotch = Mathf.Abs(Vector3.Dot(Target.Velocity, los)) < NotchSpeed;
                // looking down there is ground behind the target; looking up there is only sky, and it takes longer
                float rate = masked ? 1.6f : inNotch ? los.y < 0.01f ? 1f : 0.45f : -1.2f;
                notched = Mathf.Clamp(notched + rate * dt, 0f, spec.notchSeconds + 0.4f);
            }
            if (!Blind)
            {
                ghost = aim; ghostVelocity = aimVel;
                if (notched < spec.notchSeconds) return true;
                Blind = true; blindFor = 0f;
            }
            else if (notched < spec.notchSeconds * 0.45f) { Blind = false; return true; }       // it turned back too early: found again
            blindFor += dt; ghost += ghostVelocity * dt; aim = ghost; aimVel = ghostVelocity;
            if (blindFor > 3.5f) Target = null;
            return false;
        }

        public bool InNotch(Vector3 los) => Target != null && Mathf.Abs(Vector3.Dot(Target.Velocity, los)) < NotchSpeed * 1.6f;

        void CheckDecoys(Vector3 p, Vector3 dir, Vector3 los)
        {
            if (!Active || (spec.flareChance <= 0f && spec.chaffChance <= 0f)) return;
            var list = Countermeasures.Active;
            for (int i = 0; i < list.Count; i++)
            {
                var f = list[i];
                if (f.chaff != spec.RadarGuided) continue;
                if (Owner != null && f.team == Owner.team) continue;
                float reach = f.chaff ? 4500f : 2600f;
                if ((f.position - p).sqrMagnitude > reach * reach || Vector3.Angle(dir, f.position - p) > 35f || !seenFlares.Add(f.id)) continue;
                float chance;
                if (f.chaff) chance = InNotch(los) ? spec.chaffChance : spec.chaffChance * 0.07f;         // out of the notch its speed gives the chaff away
                else chance = Mathf.Min(0.6f, spec.flareChance / Mathf.Max(Target.Heat * Target.Heat, 0.2f) * (Vector3.Dot(Target.transform.forward, los) < -0.4f ? 1.3f : 1f));
                if (Random.value < chance) { decoy = f; return; }
            }
        }

        /// <summary>Proportional navigation: turn at N times the rotation rate of the line of sight.</summary>
        public static Vector3 Navigate(Vector3 p, Vector3 v, Vector3 target, Vector3 targetV, float n = 4f)
        {
            Vector3 r = target - p, vr = targetV - v;
            float r2 = Mathf.Max(r.sqrMagnitude, 1f);
            Vector3 omega = Vector3.Cross(r, vr) / r2;
            Vector3 pn = n * Vector3.Cross(vr, omega);
            // pull the nose onto the target early in the flight, when closing speed is still low
            Vector3 toTarget = r / Mathf.Sqrt(r2), dir = v.sqrMagnitude > 1f ? v.normalized : toTarget;
            float off = Vector3.Angle(dir, toTarget);
            if (off > 12f) pn += (toTarget - dir * Vector3.Dot(toTarget, dir)).normalized * Mathf.Min(off * 6f, 320f);
            return pn;
        }

        /// <summary>The blast on the ground: full at the centre, nothing at the edge.</summary>
        void SplashGround(Vector3 p, CombatTarget done)
        {
            foreach (var t in CombatTarget.All.ToArray())
            {
                if (t == null || t == done || !t.Alive || t.airborne || (Owner != null && t.team == Owner.team)) continue;
                float d = Vector3.Distance(t.Position, p) - t.hitRadius; if (d >= spec.splash) continue;
                t.Damage(spec.damage * Mathf.Lerp(1f, 0.25f, Mathf.Clamp01(d / spec.splash)), p, Owner);
            }
        }

        void Detonate(float size)
        {
            Live = false; All.Remove(this);
            CombatEffects.Explosion(transform.position, size, Velocity * 0.12f);
            if (!Application.isPlaying) { DestroyImmediate(gameObject); return; }
            foreach (var r in GetComponentsInChildren<MeshRenderer>()) r.enabled = false;
            Destroy(gameObject, trail != null ? trail.time : 0f);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => All.Clear();
    }
}
