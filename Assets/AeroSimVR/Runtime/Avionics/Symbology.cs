using AeroSimVR.Combat;
using UnityEngine;

namespace AeroSimVR.Avionics
{
    /// <summary>
    /// The target and weapon symbols of the HUD and of the helmet display (2026-12-27; user: the visor should be the HUD, only outside
    /// it). Every shape is written once here, in metres on the HUD glass before HudRenderer.symbolScale; each display brings a pen
    /// that puts the lines on its glass or around a direction, at the same angular size.
    /// </summary>
    public static class Symbology
    {
        public interface IPen { void Line(Vector2 a, Vector2 b); }

        public const float Box = 0.0055f;

        /// <summary>The chosen target: corner brackets, with a diamond around them once it is locked. b: half size of the box.</summary>
        public static void Chosen(IPen p, float b, bool locked)
        {
            float k = b * 0.45f;
            for (int i = 0; i < 4; i++)
            {
                float x = (i & 1) == 0 ? -1f : 1f, y = (i & 2) == 0 ? -1f : 1f; Vector2 q = new(x * b, y * b);
                p.Line(q, q - new Vector2(x * k, 0f)); p.Line(q, q - new Vector2(0f, y * k));
            }
            if (!locked) return;
            float d = b * 1.4f; Vector2 n = new(0f, d), e = new(d, 0f); p.Line(n, e); p.Line(e, -n); p.Line(-n, -e); p.Line(-e, n);
        }

        /// <summary>A place on the ground as aim: open cross in a small box, with the diamond once the weapon is locked on it.</summary>
        public static void Spot(IPen p, bool locked)
        {
            Seeing(p); if (!locked) return;
            const float d = Box * 1.4f; Vector2 n = new(0f, d), e = new(d, 0f); p.Line(n, e); p.Line(e, -n); p.Line(-n, -e); p.Line(-e, n);
        }

        /// <summary>The picture seeker of the AGM-65: an open cross on what it looks at.</summary>
        public static void Seeing(IPen p)
        {
            const float a = 0.0012f, b = 0.0042f; Vector2 x = Vector2.right, y = Vector2.up;
            p.Line(x * a, x * b); p.Line(-x * a, -x * b); p.Line(y * a, y * b); p.Line(-y * a, -y * b);
        }

        /// <summary>Any other contact: small box in the air, small triangle on the ground, ring = friend.</summary>
        public static void Contact(IPen p, bool airborne, bool friend)
        {
            const float s = 0.0026f;
            if (friend) { Ring(p, Vector2.zero, s, 10); return; }
            if (!airborne) { Vector2 a = new(-s, -s * 0.7f), b = new(s, -s * 0.7f), c = new(0f, s); p.Line(a, b); p.Line(b, c); p.Line(c, a); return; }
            Vector2 u = new(s, s), v = new(s, -s); p.Line(u, v); p.Line(v, -u); p.Line(-u, -v); p.Line(-v, u);
        }

        /// <summary>Seeker circle: dashed, and filled clockwise as the lock builds.</summary>
        public static void Seeker(IPen p, float progress)
        {
            const float r = 0.034f; const int n = 40; int on = Mathf.RoundToInt(n * progress);
            for (int i = 0; i < n; i++)
            {
                if (i >= on && (i & 1) == 1) continue;
                float a = Mathf.PI / 2f - i * Mathf.PI * 2f / n, b = Mathf.PI / 2f - (i + 1) * Mathf.PI * 2f / n;
                p.Line(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * r);
            }
        }

        /// <summary>Launch zone right of the seeker circle: the bar runs to the longest shot, its thick part is the range from which even
        /// a target that turns and runs is caught, and the pointer is the target.</summary>
        public static void RangeBar(IPen p, WeaponSystem w)
        {
            const float tall = 0.052f; Vector2 foot = new(0.043f, -tall * 0.5f); float full = w.Zone.Max * 1.25f;
            float Y(float range) => tall * Mathf.Clamp01(range / full);
            void Tick(float range, float len) { var q = foot + new Vector2(0f, Y(range)); p.Line(q, q + new Vector2(len, 0f)); }
            p.Line(foot + new Vector2(0f, Y(w.Zone.Min)), foot + new Vector2(0f, Y(w.Zone.Max)));
            Tick(w.Zone.Min, 0.003f); Tick(w.Zone.Max, 0.005f); Tick(w.Zone.NoEscape, 0.005f);
            p.Line(foot + new Vector2(0.0012f, Y(w.Zone.Min)), foot + new Vector2(0.0012f, Y(w.Zone.NoEscape)));
            var c = foot + new Vector2(-0.0008f, Y(w.TargetRange)); p.Line(c, c + new Vector2(-0.004f, 0.002f)); p.Line(c, c + new Vector2(-0.004f, -0.002f));
        }

        public static void GunPipper(IPen p) { Ring(p, Vector2.zero, 0.0045f, 12); Ring(p, Vector2.zero, 0.0008f, 4); }

        public static void Waypoint(IPen p) { const float s = 0.004f; Vector2 a = new(-s, s), b = new(s, s), c = new(0f, -s); p.Line(a, b); p.Line(b, c); p.Line(c, a); }

        public static void FlightPath(IPen p)
        {
            Ring(p, Vector2.zero, 0.004f, 14); p.Line(new Vector2(-0.011f, 0f), new Vector2(-0.004f, 0f)); p.Line(new Vector2(0.004f, 0f), new Vector2(0.011f, 0f)); p.Line(new Vector2(0f, 0.004f), new Vector2(0f, 0.008f));
        }

        /// <summary>The cross in the middle: nose of the jet on the HUD, middle of the view in the helmet.</summary>
        public static void Cross(IPen p) { p.Line(new Vector2(-0.006f, 0f), new Vector2(-0.002f, 0f)); p.Line(new Vector2(0.002f, 0f), new Vector2(0.006f, 0f)); p.Line(new Vector2(0f, 0.002f), new Vector2(0f, 0.006f)); }

        /// <summary>Arrow at a distance from the middle toward something that cannot be seen. dir: unit vector.</summary>
        public static void Arrow(IPen p, Vector2 dir, float radius)
        {
            Vector2 tip = dir * radius, side = new Vector2(-dir.y, dir.x) * 0.0028f; p.Line(tip - dir * 0.008f, tip); p.Line(tip, tip - dir * 0.0032f + side); p.Line(tip, tip - dir * 0.0032f - side);
        }

        public static void Ring(IPen p, Vector2 c, float r, int n)
        {
            for (int i = 0; i < n; i++) { float a = i * Mathf.PI * 2f / n, b = (i + 1) * Mathf.PI * 2f / n; p.Line(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, c + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * r); }
        }

        /// <summary>Half size of the target's box: never smaller than the symbol, and around the jet when it is close. glass: distance of the glass, metres.</summary>
        public static float BoxFor(CombatTarget t, float range, float glass, float scale) => Mathf.Clamp(t.hitRadius * 1.3f / Mathf.Max(range, 1f) * glass / scale, Box, 0.06f);
    }
}
