using UnityEngine;

namespace AeroSimVR.Combat
{
    /// <summary>
    /// How far a weapon reaches right now. It flies the weapon's own flight model toward a target on the present line of sight,
    /// so height, speed, aspect and closure all count: twice the range against a jet coming closer as against one running away.
    /// One trial flight per call of <see cref="Step"/>, 16 calls for a fresh result; the weapon system calls it 25 times a second.
    /// </summary>
    public sealed class LaunchZone
    {
        /// <summary>Longest shot that arrives if the target flies on as now; longest shot that arrives even if it turns and runs; shortest shot.</summary>
        public float Max { get; private set; }
        public float NoEscape { get; private set; }
        public float Min { get; private set; }

        MissileKind kind = (MissileKind)(-1); float lo, hi; int round; bool escape;

        public static float Limit(MissileKind k) => k switch { MissileKind.HeatSeeker => 18000f, MissileKind.Radar => 60000f, MissileKind.Strike => 13000f, MissileKind.SmallBomb => 40000f, _ => 25000f };

        public void Step(MissileKind k, Vector3 p, Vector3 v, Vector3 target, Vector3 targetVelocity)
        {
            if (k != kind) { kind = k; Max = NoEscape = 0f; round = 0; escape = false; }
            var s = Missile.SpecOf(k); Min = s.minRange;
            if (round == 0) { lo = 0f; hi = Limit(k); }
            float range = (lo + hi) * 0.5f;
            if (Reaches(s, p, v, target, targetVelocity, range, escape)) lo = range; else hi = range;
            if (++round < 8) return;
            round = 0;
            if (escape) NoEscape = Mathf.Min(lo, Max); else Max = lo;
            escape = !escape && !s.Falls && k != MissileKind.Strike;
            if (!escape && (s.Falls || k == MissileKind.Strike)) NoEscape = Max * 0.85f;
        }

        public void Solve(MissileKind k, Vector3 p, Vector3 v, Vector3 target, Vector3 targetVelocity)
        {
            kind = k; round = 0; escape = false; Max = NoEscape = 0f;
            for (int i = 0; i < 24; i++) Step(k, p, v, target, targetVelocity);
        }

        /// <summary>Flies one shot at a target on this bearing, at this range.</summary>
        static bool Reaches(in Missile.Spec s, Vector3 p, Vector3 v, Vector3 target, Vector3 targetVelocity, float range, bool runs)
        {
            Vector3 to = target - p, aim;
            if (s.Falls) { Vector3 flat = new Vector3(to.x, 0f, to.z).normalized; aim = p + flat * range; aim.y = target.y; targetVelocity = Vector3.zero; }
            else aim = p + to.normalized * range;
            if (runs) targetVelocity = new Vector3(to.x, 0f, to.z).normalized * Mathf.Max(240f, targetVelocity.magnitude);
            float age = 0f, thin = Missile.Thin(p.y); int n = 0;
            while (age < s.lifeSeconds)
            {
                float left = Vector3.Distance(p, aim), dt = left < 1200f ? 0.05f : left < 5000f ? 0.2f : 0.4f; age += dt;
                if ((n++ & 7) == 0) thin = Missile.Thin(p.y);
                Vector3 lateral = age > 0.25f ? Missile.Guide(s, thin, p, v, aim, targetVelocity) : Vector3.up * 9.81f;
                v = Missile.Fly(s, thin, age, v, lateral, dt); Vector3 next = p + v * dt; Vector3 aimNext = aim + targetVelocity * dt;
                if (GunFire.SegmentDistance(p, next - targetVelocity * dt, aim, out _) < (s.Falls ? 18f : 14f))
                    return s.Falls || v.magnitude > targetVelocity.magnitude + 60f;
                p = next; aim = aimNext;
                if (s.Falls ? p.y < aim.y - 3f : age > s.boostSeconds && v.magnitude < (s.splash > 20f ? 110f : 210f)) return false;
            }
            return false;
        }

        /// <summary>Where a plain bomb released now comes down (ground height read on the way), and the seconds it takes.</summary>
        public static bool Fall(Vector3 p, Vector3 v, out Vector3 at, out float seconds)
        {
            var s = Missile.SpecOf(MissileKind.Bomb); at = p; seconds = 0f; float ground = World.WorldTerrain.HeightAt(p);
            const float dt = 0.1f;
            for (int i = 0; i < 450; i++)
            {
                Vector3 before = v; v = Missile.Fly(s, Missile.Thin(p.y), 1f, v, Vector3.zero, dt); Vector3 next = p + Vector3.Lerp(before, v, 0.6f) * dt;      // as the bomb itself falls in steps of 0.02 s seconds += dt;
                float g = World.WorldTerrain.HeightAt(next);
                if (next.y <= g) { float a = p.y - ground, b = g - next.y; at = Vector3.Lerp(p, next, a / Mathf.Max(a + b, 0.01f)); return true; }
                p = next; ground = g;
            }
            return false;
        }
    }
}
