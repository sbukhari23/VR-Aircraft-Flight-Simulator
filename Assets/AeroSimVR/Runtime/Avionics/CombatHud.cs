using AeroSimVR.Combat;
using UnityEngine;

namespace AeroSimVR.Avionics
{
    /// <summary>
    /// Weapon and mission symbology on the HUD: target box, lock diamond, gun lead pipper, missile seeker circle,
    /// steering cue to the next waypoint, weapon status and missile warning. The shapes are in <see cref="Symbology"/>; while the
    /// helmet display is on it draws the ones that lie on something outside, across the glass as well, so there is no seam.
    /// </summary>
    public sealed class CombatHud : MonoBehaviour, IHudSymbology
    {
        public WeaponSystem weapons;
        public HudRenderer hud;
        /// <summary>Set by the mission: where to go next, and a short text such as "WP 2".</summary>
        public Vector3? Waypoint { get; set; }
        public string WaypointLabel { get; set; } = "";
        /// <summary>The two text lines at the foot of the HUD; the helmet display shows the same ones.</summary>
        public string Status { get; private set; } = ""; public string Cue { get; private set; } = "";
        float nextText; Flight.AircraftDamage damage; HelmetDisplay helmet;

        sealed class GlassPen : Symbology.IPen { public HudRenderer h; public Vector2 at; public void Line(Vector2 a, Vector2 b) => h.Seg(at + a * h.symbolScale, at + b * h.symbolScale); }
        readonly GlassPen pen = new();
        GlassPen At(Vector2 p) { pen.at = p; return pen; }

        void OnEnable() { if (hud != null) hud.AddSymbology(this); }

        public void DrawHud(HudRenderer h, Vector3 eye)
        {
            var w = weapons; if (w == null) return;
            if (helmet == null) helmet = w.GetComponent<HelmetDisplay>();
            pen.h = h; bool air = w.Ready, outside = helmet == null || !helmet.Active; var t = air ? w.Target : null; float glass = h.SeatDistance;
            if (outside && air)
                foreach (var c in CombatTarget.All)
                    if (c != null && c != w.Self && c != t && c.Alive && Vector3.Distance(c.Position, eye) < WeaponSystem.SightRange && On(h, eye, c.Position, out var at)) Symbology.Contact(At(at), c.airborne, c.team == Team.Friendly);
            if (t != null && t.Alive)
            {
                bool inside = On(h, eye, t.Position, out var c);
                if (inside && outside) { Symbology.Chosen(At(c), Symbology.BoxFor(t, Vector3.Distance(eye, t.Position), glass, h.symbolScale), w.Locked); if (w.Selected == Weapon.Strike) Symbology.Seeing(At(c)); }
                if (!inside) Arrow(h, eye, t.Position);
                if (outside && w.Selected == Weapon.Gun && w.InRange)
                {
                    Vector3 v = w.Self != null ? w.Self.Velocity : Vector3.zero;
                    if (h.Project(GunFire.LeadPoint(w.transform.position, v, t.Position, t.Velocity) - eye, out var lead)) { lead = h.Clamp(lead, 0.98f); Symbology.GunPipper(At(lead)); if (inside) h.Seg(c, lead); }
                }
            }
            else if (air && w.Spot.HasValue)
            {
                if (!On(h, eye, w.Spot.Value, out var s)) Arrow(h, eye, w.Spot.Value); else if (outside) Symbology.Spot(At(s), w.Locked);
            }
            if (air && w.Selected == Weapon.Bomb && w.ImpactPoint.HasValue) Pipper(h, eye, w.ImpactPoint.Value, w.InRange, outside);
            if (HasRangeBar(w)) Symbology.RangeBar(At(h.LastBoresight), w);
            if (HasSeeker(w)) Symbology.Seeker(At(h.LastBoresight + new Vector2(0f, h.seekerDrop)), w.LockProgress);
            if (Symbology.HasRelease(w)) Symbology.Release(At(h.LastBoresight + new Vector2(0f, h.seekerDrop)), w);
            if (outside && air && w.Selected == Weapon.HeatSeeker)
            {
                if (On(h, eye, eye + Symbology.SeekerLook(w, eye, h.transform.forward) * 1000f, out var look)) Symbology.SeekerHead(At(look), w.Locked);
                if (Symbology.HasLead(w) && On(h, eye, Symbology.LeadPlace(w), out var meet)) { Symbology.Lead(At(meet)); if (On(h, eye, w.Target.Position, out var from)) h.Seg(from, meet); }
            }
            if (Waypoint.HasValue)
            {
                if (On(h, eye, Waypoint.Value, out var wp)) { if (outside) Symbology.Waypoint(At(wp)); }
                else if (t == null) Arrow(h, eye, Waypoint.Value);
            }
            Texts();
            h.Write(h.weaponText, Status); h.Write(h.cueText, Cue);
            h.PriorityWarning = Warning;
        }

        /// <summary>Launch zone and seeker circle belong to guided weapons with a target or a seeker of their own.</summary>
        public static bool HasRangeBar(WeaponSystem w) => w.Ready && w.HasAim && w.Selected is not (Weapon.Gun or Weapon.Bomb) && w.Zone.Max > 0f;
        public static bool HasSeeker(WeaponSystem w) => w.Ready && w.Selected is Weapon.HeatSeeker or Weapon.Radar;

        static bool On(HudRenderer h, Vector3 eye, Vector3 world, out Vector2 p) => h.Project(world - eye, out p) && (h.Clamp(p, 0.95f) - p).sqrMagnitude < 1e-8f;

        string Warning = "";

        /// <summary>Weapon line, target line and missile warning, ten times a second. Both displays ask for them.</summary>
        public void Texts()
        {
            var w = weapons; if (w == null) return;
            bool air = w.Ready; var t = air ? w.Target : null;
            if (Time.unscaledTime < nextText && Application.isPlaying) return;
            nextText = Time.unscaledTime + 0.1f;
            if (damage == null) damage = w.GetComponent<Flight.AircraftDamage>();
            // the letters say what helps: radar = notch and chaff, heat = flares
            Warning = w.Incoming != null ? w.Incoming.RadarGuided ? "MSL RDR" : "MSL IR" : w.Tracked ? "SAM" : damage != null && damage.TyresHot ? "ROTATE" : "";
            string status = "";
            if (air)
            {
                status = (w.MasterArm ? "" : "SAFE ") + (w.Mode == MasterMode.Air ? "A/A " : "A/G ") + w.Name(w.Selected) + " " + w.Rounds(w.Selected);
                if (w.LastShot != null) status += w.LastShot.TimeToActive > 0f ? "  A" + Mathf.CeilToInt(w.LastShot.TimeToActive) : "  T" + Mathf.Min(99, Mathf.CeilToInt(w.LastShot.TimeToGo));
                else if (w.MasterArm) status += "  CM " + w.flareCount;
            }
            string cue = "";
            if (air && t != null)
            {
                float km = Vector3.Distance(t.Position, w.transform.position) / 1000f;
                cue = (t.displayName.Length > 8 ? t.displayName.Substring(0, 8).TrimEnd() : t.displayName) + " " + km.ToString("0.0") + "  " + Say(w);
            }
            else if (air && w.Spot.HasValue) cue = "GROUND " + (w.TargetRange / 1000f).ToString("0.0") + "  " + Say(w);
            else if (Waypoint.HasValue) cue = WaypointLabel + " " + (Vector3.Distance(Waypoint.Value, w.transform.position) / 1000f).ToString("0.0");
            if (w.ArmReminder) cue = "MASTER ARM SAFE";
            Status = status; Cue = cue;
        }

        /// <summary>The call of the weapon system, or the seconds until a bomb may go.</summary>
        public static string Say(WeaponSystem w) { float s = Symbology.ReleaseIn(w); return s >= 0f && s < 100f ? "REL " + Mathf.CeilToInt(s) : w.Call; }

        /// <summary>Bomb fall line down to the point of impact; a ring around it closes when that point lies on the target.</summary>
        static void Pipper(HudRenderer h, Vector3 eye, Vector3 at, bool onTarget, bool edge)
        {
            if (!h.Project(at - eye, out var p)) return;
            Vector2 c = h.Clamp(p, 0.92f); float k = h.symbolScale; bool seen = (c - p).sqrMagnitude < 1e-8f;
            h.Seg(h.LastBoresight, c + (h.LastBoresight - c).normalized * 0.0045f * k);
            if (seen) { h.Circle(c, 0.0045f * k, 14); h.Circle(c, 0.0007f * k, 4); } else if (edge) h.Seg(c - new Vector2(0.004f * k, 0f), c + new Vector2(0.004f * k, 0f));
            if (onTarget && (seen || edge)) h.Circle(c, 0.0075f * k, 18);
        }

        /// <summary>Arrow at the edge of the glass toward something outside the view.</summary>
        void Arrow(HudRenderer h, Vector3 eye, Vector3 world)
        {
            Vector3 l = h.transform.InverseTransformDirection(world - eye);
            Vector2 d = new Vector2(l.x, l.y); if (d.sqrMagnitude < 1e-6f) return; d.Normalize();
            pen.at = h.LastBoresight; Symbology.Arrow(pen, d, 0.046f);
        }
    }
}
