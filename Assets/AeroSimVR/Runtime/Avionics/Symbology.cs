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

        // ---- release cue of the bombs (2026-12-29): three rings and a diamond, the aim. One rule for every bomb: the diamond in the middle circle = the bomb may
        // go, anywhere else = the trigger does nothing (WeaponSystem.InBasket). It comes in from the side on which the aim lies (up = straight ahead), runs
        // through the middle and leaves on the other side when it is too late. The middle circle is dotted until the diamond is in it.
        public const float Ring1 = 0.010f, Ring2 = 0.020f, Ring3 = 0.030f;
        const float Parked = Ring3 + 0.012f, Outside = Ring1 + 0.0035f;

        public static bool HasRelease(WeaponSystem w) => w.Ready && w.HasAim && WeaponSystem.IsBomb(w.Selected) && (w.Selected != Weapon.Bomb || w.ImpactPoint.HasValue);

        public static void Release(IPen p, WeaponSystem w)
        {
            Vector2 at = ReleasePlace(w); float r = at.magnitude; bool good = w.InBasket;
            Hoop(p, Ring3, true); Hoop(p, Ring2, true); Hoop(p, Ring1, good);
            Diamond(p, at, 0.0045f); if (good) Diamond(p, at, 0.0028f);
            if (r > 0.006f) { Vector2 d = at / r; p.Line(at - d * 0.0045f, d * 0.0015f); }      // the way it still has to go
        }

        /// <summary>Middle of the diamond, in metres on the glass from the middle of the rings: inside the middle circle exactly when the bomb may go.</summary>
        public static Vector2 ReleasePlace(WeaponSystem w)
        {
            Vector3 track = w.Self != null && w.Self.Velocity.sqrMagnitude > 100f ? w.Self.Velocity : w.transform.forward; track.y = 0f; track.Normalize();
            bool plain = w.Selected == Weapon.Bomb; Vector3 from = plain && w.ImpactPoint.HasValue ? w.ImpactPoint.Value : w.transform.position, to = w.AimPoint - from; to.y = 0f;
            float far = to.magnitude; Vector2 side = far < 0.5f || track.sqrMagnitude < 0.5f ? Vector2.up : new Vector2(Vector3.Dot(to, new Vector3(track.z, 0f, -track.x)), Vector3.Dot(to, track)) / far;
            float r;
            if (plain)
            {
                float a = (w.Target != null ? w.Target.hitRadius : 0f) + 22f;      // how far the point of impact may be off
                r = far <= a ? Ring1 * far / a : far <= 250f ? Mathf.Lerp(Ring1, Ring2, Mathf.InverseLerp(a, 250f, far)) : far <= 1500f ? Mathf.Lerp(Ring2, Ring3, (far - 250f) / 1250f) : Mathf.Lerp(Ring3, Parked, (far - 1500f) / 1500f);
            }
            else if (w.Zone.Max <= 0f) r = Parked;      // out of reach from here
            else
            {
                float near = w.Zone.Min, max = Mathf.Max(w.Zone.Max, near + 1f), sure = Mathf.Clamp(w.Zone.NoEscape, Mathf.Lerp(near, max, 0.2f), Mathf.Lerp(near, max, 0.8f));
                r = far >= max ? Mathf.Lerp(Ring1, Parked, (far - max) / max) : far >= sure ? Ring1 * (far - sure) / (max - sure) : far >= near ? -Ring1 * (sure - far) / (sure - near) : -Mathf.Lerp(Ring1, Ring2, (near - far) / Mathf.Max(near, 1f));
            }
            // never a picture that says something else than the trigger does
            float size = Mathf.Abs(r); if (w.InBasket) size = Mathf.Min(size, Ring1 * 0.97f); else size = Mathf.Max(size, Outside);
            return side * (r < 0f && side.y > 0.5f ? -size : size);      // too late only counts for an aim that lies ahead; one abeam stays on its own side
        }

        /// <summary>Seconds until the bomb may go, along the present track; negative = now, too late or not flying toward it.</summary>
        public static float ReleaseIn(WeaponSystem w)
        {
            if (!HasRelease(w) || w.Self == null) return -1f;
            Vector3 v = w.Self.Velocity; v.y = 0f; float speed = v.magnitude; if (speed < 30f) return -1f;
            bool plain = w.Selected == Weapon.Bomb; Vector3 to = w.AimPoint - (plain ? w.ImpactPoint.Value : w.transform.position); to.y = 0f;
            float along = Vector3.Dot(to, v / speed); if (along <= 0f || w.InRange || (!plain && (w.Zone.Max <= 0f || to.magnitude <= w.Zone.Max))) return -1f;
            return plain ? along / speed : (to.magnitude - w.Zone.Max) / Mathf.Max(30f, speed * along / Mathf.Max(to.magnitude, 1f));
        }

        static void Hoop(IPen p, float r, bool solid)
        {
            const int n = 32;
            for (int i = 0; i < n; i++)
            {
                if (!solid && (i & 1) == 1) continue;
                float a = i * Mathf.PI * 2f / n, b = (i + 1) * Mathf.PI * 2f / n; p.Line(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * r);
            }
        }

        public static void Diamond(IPen p, Vector2 at, float r) { Vector2 n = new(0f, r), e = new(r, 0f); p.Line(at + n, at + e); p.Line(at + e, at - n); p.Line(at - n, at - e); p.Line(at - e, at + n); }

        // ---- seeker head of the AIM-9X (2026-12-29)
        /// <summary>Where the seeker looks: straight ahead (or where the pilot looks) without a target, and over to the target while it locks on.</summary>
        public static Vector3 SeekerLook(WeaponSystem w, Vector3 eye, Vector3 rest) => w.Target == null ? rest : Vector3.Slerp(rest, (w.Target.Position - eye).normalized, Mathf.SmoothStep(0f, 1f, w.LockProgress));
        public static void SeekerHead(IPen p, bool locked) => Diamond(p, Vector2.zero, locked ? 0.0100f : 0.0062f);

        /// <summary>Lead mark of a locked heat seeker: about the place where missile and target meet. For the eye only, the missile does not use it.</summary>
        public static bool HasLead(WeaponSystem w) => w.Ready && w.Selected == Weapon.HeatSeeker && w.Locked && w.Target != null;
        public static Vector3 LeadPlace(WeaponSystem w)
        {
            float t = Mathf.Min(12f, Vector3.Distance(w.Target.Position, w.transform.position) / 700f); return w.Target.Position + w.Target.Velocity * t;
        }
        public static void Lead(IPen p) { Ring(p, Vector2.zero, 0.0028f, 10); Ring(p, Vector2.zero, 0.0007f, 4); }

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
