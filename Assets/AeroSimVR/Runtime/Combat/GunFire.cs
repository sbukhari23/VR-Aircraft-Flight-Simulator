using System.Collections.Generic;
using UnityEngine;

namespace AeroSimVR.Combat
{
    /// <summary>
    /// All cannon rounds in the scene, simulated as points in one list (no GameObjects): straight flight with gravity,
    /// swept against target spheres each step and against the ground. Tracers are particles.
    /// </summary>
    public sealed class GunFire : MonoBehaviour
    {
        public const float MuzzleVelocity = 1030f, RoundLife = 2.2f, RoundDamage = 9f;
        struct Round { public Vector3 p, v; public float life; public CombatTarget owner; }
        static readonly List<Round> rounds = new(512);
        public static int LiveRounds => rounds.Count;

        public static void Fire(Vector3 muzzle, Vector3 direction, Vector3 platformVelocity, CombatTarget owner, bool tracer)
        {
            if (rounds.Count >= 512) return;
            Vector3 v = direction.normalized * MuzzleVelocity + platformVelocity;
            rounds.Add(new Round { p = muzzle, v = v, life = RoundLife, owner = owner });
            if (tracer) CombatEffects.Tracer(muzzle, v, RoundLife * 0.8f, owner == null || owner.team == Team.Friendly);
        }

        void OnDisable() => rounds.Clear();
        public static void Shift(Vector3 by) { for (int i = 0; i < rounds.Count; i++) { var r = rounds[i]; r.p += by; rounds[i] = r; } }
        void FixedUpdate() => Step(Time.fixedDeltaTime, true);

        /// <summary>Advances every round (public and static so edit-mode tests can run it).</summary>
        public static void Step(float dt, bool groundCheck)
        {
            for (int i = rounds.Count - 1; i >= 0; i--)
            {
                var r = rounds[i];
                Vector3 a = r.p;
                r.v += Physics.gravity * dt; r.p += r.v * dt; r.life -= dt;
                bool gone = r.life <= 0f;
                var all = CombatTarget.All;
                for (int k = 0; k < all.Count && !gone; k++)
                {
                    var t = all[k];
                    if (t == null || t == r.owner || !t.Alive || (r.owner != null && t.team == r.owner.team)) continue;
                    // sweep relative to the moving target
                    Vector3 rel = r.p - t.Velocity * dt;
                    if (SegmentDistance(a, rel, t.Position, out Vector3 hit) > t.hitRadius) continue;
                    t.Damage(RoundDamage, hit, r.owner, r.v - t.Velocity);
                    CombatEffects.Impact(hit, -r.v.normalized);
                    gone = true;
                }
                if (!gone && groundCheck && World.WorldTerrain.HeightAt(r.p) > r.p.y)
                {
                    CombatEffects.Impact(new Vector3(r.p.x, World.WorldTerrain.HeightAt(r.p), r.p.z), Vector3.up);
                    gone = true;
                }
                if (gone) { rounds[i] = rounds[rounds.Count - 1]; rounds.RemoveAt(rounds.Count - 1); }
                else rounds[i] = r;
            }
        }

        public static float SegmentDistance(Vector3 a, Vector3 b, Vector3 p, out Vector3 closest)
        {
            Vector3 ab = b - a;
            float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            closest = a + ab * t;
            return Vector3.Distance(closest, p);
        }

        /// <summary>Where to aim so a round meets a target moving at constant velocity (world point).</summary>
        public static Vector3 LeadPoint(Vector3 shooter, Vector3 shooterVelocity, Vector3 target, Vector3 targetVelocity)
        {
            Vector3 rel = targetVelocity - shooterVelocity;
            float t = Vector3.Distance(shooter, target) / MuzzleVelocity;
            for (int i = 0; i < 3; i++) t = Vector3.Distance(shooter, target + rel * t) / MuzzleVelocity;
            return target + rel * t - 0.5f * t * t * Physics.gravity;
        }
    }
}
