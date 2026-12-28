using System.Collections.Generic;
using System.Text;
using AeroSimVR.Combat;
using AeroSimVR.Flight;
using AeroSimVR.XR;
using TMPro;
using UnityEngine;

namespace AeroSimVR.Avionics
{
    /// <summary>
    /// One touch display of the glass cockpit (original AeroSim pages, 2026-12-22). Vector drawing in one vertex-coloured
    /// mesh plus one text block, redrawn a few times a second. Touching the top strip changes the page; touching the rest
    /// does the page's main action (map range, next weapon) or, on pages without one, changes the page too.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class GlassDisplay : CockpitPokeControl
    {
        public enum Page { Map, Defence, Stores, Systems, Damage, Standby, Cautions, Engines, Readout, Terrain }

        public Page page;
        [Tooltip("Page the screen switches to when it is pressed (same as page = the press does something else).")]
        public Page alternate;
        public FlightModel flight;
        public WeaponSystem weapons;
        public CombatHud combatHud;
        public AircraftDamage damage;
        public TMP_Text title, body;
        [Tooltip("Half size of the usable screen, metres.")] public Vector2 halfSize = new(0.09f, 0.09f);
        [Range(1, 30)] public float refreshHz = 8f;
        public float[] ranges = { 10000f, 20000f, 40000f, 80000f };
        public int rangeIndex = 1;

        static readonly Color Green = new(0.32f, 0.95f, 0.45f), Dim = new(0.10f, 0.30f, 0.17f), Red = new(1f, 0.25f, 0.2f), Cyan = new(0.35f, 0.8f, 1f),
                              Amber = new(1f, 0.72f, 0.2f), White = new(0.85f, 0.9f, 0.92f), Grey = new(0.32f, 0.36f, 0.4f), River = new(0.1f, 0.26f, 0.45f),
                              Sky = new(0.10f, 0.42f, 0.72f), Earth = new(0.02f, 0.02f, 0.03f), Ring = new(0.14f, 0.36f, 0.95f);
        Mesh mesh; float next; bool sawDamage;
        readonly List<Vector3> v = new(1024); readonly List<Color> col = new(1024); readonly List<int> tri = new(2048);
        readonly StringBuilder sb = new(512);
        string lastTitle = "", lastBody = "";
        /// <summary>Text on the screen now (tests).</summary>
        public string LastText => lastTitle + "\n" + lastBody;
        public int VertexCount => v.Count;

        void Awake() => EnsureMesh();
        void EnsureMesh()
        {
            if (mesh != null) return;
            mesh = new Mesh { name = "Glass " + page }; mesh.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        protected override void OnEnable() { base.OnEnable(); if (damage != null) damage.Failure += OnFailure; World.WorldOrigin.Shifted += OnShift; }
        protected override void OnDisable() { base.OnDisable(); if (damage != null) damage.Failure -= OnFailure; World.WorldOrigin.Shifted -= OnShift; }
        void OnShift(Vector3 by) => sampled = false;
        void OnFailure(string what) { if (page == Page.Systems && alternate == Page.Damage && !sawDamage) { sawDamage = true; Swap(); } }   // comes up by itself once

        /// <summary>A display is touched anywhere on its glass, not only near the middle.</summary>
        public override Vector3 ContactPoint(Vector3 from)
        {
            Vector3 p = transform.InverseTransformPoint(from);
            return transform.TransformPoint(new Vector3(Mathf.Clamp(p.x, -halfSize.x, halfSize.x), Mathf.Clamp(p.y, -halfSize.y, halfSize.y), 0f));
        }
        protected override float Reach => 0.045f;

        protected override void OnPress(CockpitHand hand)
        {
            if (hand != null && HasAction && transform.InverseTransformPoint(hand.FingerTip).y < halfSize.y * 0.5f) { Action(); next = 0f; }
            else Touch();
        }
        bool HasAction => page is Page.Map or Page.Terrain || (page == Page.Stores && weapons != null);
        void Action()
        {
            if (page == Page.Stores) weapons.CycleWeapon();
            else { rangeIndex = (rangeIndex + 1) % Mathf.Max(1, ranges.Length); sampled = false; }
        }

        /// <summary>A touch on the top strip: next page, or the page's action when the display has only one page.</summary>
        public void Touch()
        {
            if (alternate != page) Swap();
            else if (HasAction) Action();
            next = 0f;
        }
        Page laidOut = (Page)(-1);
        void Swap() { (page, alternate) = (alternate, page); next = 0f; }

        void Update()
        {
            if (flight == null || Time.unscaledTime < next) return;
            next = Time.unscaledTime + 1f / refreshHz;
            Redraw();
        }

        public void Redraw()
        {
            EnsureMesh();
            v.Clear(); col.Clear(); tri.Clear(); sb.Clear();
            string head = "";
            // the two up-front displays run from the battery alone, like standby instruments
            bool on = systems == null || (page is Page.Standby or Page.Cautions or Page.Readout ? systems.BatteryOn : systems.MfdPowered);
            if (on)
                switch (page)
                {
                    case Page.Map: head = Map(ranges[Mathf.Clamp(rangeIndex, 0, ranges.Length - 1)], 0.5f, false); break;
                    case Page.Defence: head = Map(12000f, 0f, true); break;
                    case Page.Stores: head = Stores(); break;
                    case Page.Systems: head = Systems(); break;
                    case Page.Damage: head = DamagePage(); break;
                    case Page.Standby: head = Standby(); break;
                    case Page.Cautions: head = Cautions(); break;
                    case Page.Engines: head = Engines(); break;
                    case Page.Readout: Readout(); break;
                    case Page.Terrain: head = Terrain(ranges[Mathf.Clamp(rangeIndex, 0, ranges.Length - 1)]); break;
                }
            if (body != null && page != laidOut)
            {
                laidOut = page;      // lists hang from the top, short captions sit at the bottom
                if (page is not (Page.Standby or Page.Readout or Page.Cautions)) body.verticalAlignment = page is Page.Stores or Page.Systems or Page.Damage ? VerticalAlignmentOptions.Top : VerticalAlignmentOptions.Bottom;
            }
            Set(title, head, ref lastTitle); Set(body, sb.ToString(), ref lastBody);
            mesh.Clear(); mesh.SetVertices(v); mesh.SetColors(col); mesh.SetTriangles(tri, 0);
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(halfSize.x * 2f, halfSize.y * 2f, 0.01f));
        }

        static void Set(TMP_Text t, string s, ref string last) { if (s == last) return; last = s; if (t != null) t.text = s; }

        // ------------------------------------------------------------------ pages
        string Map(float range, float offset, bool threats)
        {
            Transform ac = flight.transform; float heading = flight.State.headingDegrees;
            Quaternion toMap = Quaternion.Euler(0f, -heading, 0f);
            float h = Mathf.Min(halfSize.x, halfSize.y), scale = h * (1f + offset) * 0.86f / range, w = h * 0.006f, u = h * 0.045f;
            Vector2 own = new(0f, -h * offset);
            Vector2 P(Vector3 world) { Vector3 d = toMap * (world - ac.position); return own + new Vector2(d.x, d.z) * scale; }
            for (int ring = 1; ring <= 2; ring++) {
                Circle(own, range * ring / 2f * scale, w * 1.2f, Ring, 40);
                if (!threats) Write((range * ring / 2000f).ToString("0"), own + new Vector2(-1f, 1f) * (range * ring / 2f * scale * .7071f) + new Vector2(-u * .5f, u * .3f), u * .8f, Cyan, .5f);
            }
            for (int i = 0; i < 12; i++)
            {
                float a = (i * 30f - heading) * Mathf.Deg2Rad; Vector2 d = new(Mathf.Sin(a), Mathf.Cos(a));
                Line(own + d * range * scale * 0.96f, own + d * range * scale * (i == 0 ? 1.06f : 1f), i == 0 ? w * 3f : w * 1.4f, i == 0 ? White : Ring);
                if (!threats && i % 3 == 0) Write("NESW".Substring(i / 3, 1), own + d * range * scale * 1.11f - new Vector2(0f, u * .5f), u, White, .5f);
            }
            var world = World.WorldTerrain.Current;
            if (world != null && !threats) for (int i = 0; i + 1 < world.canyonRoute.Length; i++) Line(P(world.canyonRoute[i]), P(world.canyonRoute[i + 1]), w * 2f, River);
            CombatTarget locked = weapons != null ? weapons.Target : null;
            int hostiles = 0, friends = 0;
            foreach (var t in CombatTarget.All)
            {
                if (t == null || !t.Alive || t.IsPlayer) continue;
                bool hostile = t.team == Team.Hostile;
                if (hostile) hostiles++; else friends++;
                Vector2 p = P(t.Position);
                if (threats && hostile && !t.airborne && t.TryGetComponent(out SamSite sam)) Circle(p, sam.range * scale, w * 1.2f, sam.Tracking > 0.15f ? Red : Amber, 36);
                if (!Inside(p)) continue;
                Vector3 f3 = toMap * t.transform.forward; Vector2 f = new Vector2(f3.x, f3.z).normalized * u, s = new(-f.y, f.x);
                if (!t.airborne) { Quad(p - new Vector2(u, u) * .6f, p + new Vector2(u, u) * .6f, hostile ? Red : Cyan); }
                else if (hostile) { Tri(p + f, p - f * .7f + s * .8f, p - f * .7f - s * .8f, Red); Line(p + f, p + f * 2.4f, w, Red); }   // hostile triangle, friendly circle
                else { Circle(p, u * .75f, w * 1.6f, Cyan, 12); Line(p + f * .8f, p + f * 2.2f, w, Cyan); }
                if (t == locked) Circle(p, u * 1.7f, w * 1.6f, White, 20);
            }
            foreach (var m in Missile.All)
                if (m != null && m.Live) { Vector2 p = P(m.transform.position); if (Inside(p)) { Vector3 d = toMap * m.Velocity; Line(p, p - new Vector2(d.x, d.z).normalized * u * 1.6f, w * 2f, threats && m == (weapons != null ? weapons.Incoming : null) ? Red : Amber); } }
            if (!threats && combatHud != null && combatHud.Waypoint.HasValue)
            {
                Vector2 p = P(combatHud.Waypoint.Value);
                p = new Vector2(Mathf.Clamp(p.x, -halfSize.x * .94f, halfSize.x * .94f), Mathf.Clamp(p.y, -halfSize.y * .8f, halfSize.y * .8f));
                Line(own, p, w, Amber); Circle(p, u * .8f, w * 1.6f, Amber, 4);
            }
            Line(own + new Vector2(0, u * 1.3f), own - new Vector2(0, u * 1.1f), w * 2f, White); Line(own + new Vector2(-u, 0), own + new Vector2(u, 0), w * 2f, White); Line(own + new Vector2(-u * .5f, -u), own + new Vector2(u * .5f, -u), w * 2f, White);
            if (threats)
            {
                sb.Append("FLR ").Append(weapons != null ? weapons.flareCount : 0).Append("  CHAFF ").Append(weapons != null ? weapons.chaffCount : 0).Append('\n');
                if (weapons != null && weapons.Incoming != null) sb.Append("<color=#ff4a38>").Append(weapons.Incoming.RadarGuided ? "RADAR MISSILE " : "HEAT MISSILE ").Append((weapons.IncomingRange / 1000f).ToString("0.0")).Append(weapons.Incoming.RadarGuided ? " KM\nNOTCH + CHAFF</color>" : " KM\nFLARES</color>");
                else sb.Append(weapons != null && weapons.Tracked ? "<color=#ffb838>SAM TRACKING</color>" : "CLEAR");
                return "DEFENCE  12 KM";
            }
            sb.Append("HOSTILE ").Append(hostiles).Append("  FRIENDLY ").Append(friends);
            if (combatHud != null && combatHud.Waypoint.HasValue) sb.Append("\nWPT ").Append((Vector3.Distance(combatHud.Waypoint.Value, ac.position) / 1000f).ToString("0")).Append(" KM");
            return $"SITUATION  {range / 1000f:0} KM   HDG {Mathf.RoundToInt(heading) % 360:000}";
        }

        // Plan view of the airframe in metres (x right, y forward): right half, mirrored. Named after the breakable parts.
        static readonly (string part, Vector2[] poly)[] Plan =
        {
            ("Jet_Wing_", new Vector2[] { new(2.15f, 0.91f), new(4.3f, -1.03f), new(4.3f, -5.64f), new(2.15f, -6.30f) }),
            ("WingFold_", new Vector2[] { new(4.35f, -1.07f), new(6.78f, -3.30f), new(6.78f, -4.40f), new(5.92f, -5.15f), new(4.35f, -5.63f) }),
            ("Stabilator_", new Vector2[] { new(1.97f, -6.46f), new(2.8f, -6.30f), new(4.42f, -7.79f), new(4.42f, -8.98f), new(2.83f, -9.52f), new(1.97f, -8.75f) }),
            ("Jet_Fin_", new Vector2[] { new(1.5f, -3.58f), new(2.86f, -4.93f), new(2.86f, -6.37f), new(1.5f, -7.67f) }),
        };
        // The smaller parts on top (2026-12-24); names ending in an underscore exist left and right, the others sit on the centre line.
        static readonly (string part, Vector2[] poly)[] Details =
        {
            ("Jet_Tail", new Vector2[] { new(0f, -3.56f), new(2.1f, -3.56f), new(2.1f, -6.30f), new(1.9f, -8.20f), new(1.3f, -7.80f), new(1.3f, -5.45f), new(0f, -5.45f) }),
            ("Jet_Nose", new Vector2[] { new(0f, 8.30f), new(0.47f, 8.30f), new(0.64f, 7.35f), new(0f, 7.35f) }),
            ("Jet_Radome", new Vector2[] { new(0f, 9.40f), new(0.3f, 8.85f), new(0.47f, 8.30f), new(0f, 8.30f) }),
            ("Jet_Canopy", new Vector2[] { new(0f, 6.90f), new(0.35f, 6.55f), new(0.53f, 5.40f), new(0.5f, 4.30f), new(0.34f, 3.60f), new(0f, 3.50f) }),
            ("Jet_Spine", new Vector2[] { new(0f, 3.15f), new(0.6f, 3.15f), new(0.6f, -1.55f), new(0f, -1.55f) }),
            ("Intake_", new Vector2[] { new(0.95f, 4.50f), new(1.9f, 3.65f), new(1.95f, 2.80f), new(0.95f, 2.80f) }),
            ("Lex_", new Vector2[] { new(0.95f, 2.70f), new(1.97f, 2.70f), new(2.12f, 1.00f), new(0.95f, 1.00f) }),
            ("EngineDeck_", new Vector2[] { new(0.12f, -3.80f), new(1.1f, -3.80f), new(1.1f, -5.30f), new(0.12f, -5.30f) }),
            ("Nozzle_", new Vector2[] { new(0.17f, -5.50f), new(1.26f, -5.50f), new(1.25f, -7.00f), new(0.71f, -7.32f), new(0.18f, -7.00f) }),
            ("Slat_", new Vector2[] { new(2.35f, 0.73f), new(4.3f, -1.03f), new(4.3f, -1.43f), new(2.35f, 0.33f) }),
            ("SlatOuter_", new Vector2[] { new(4.35f, -1.07f), new(6f, -2.56f), new(6f, -2.91f), new(4.35f, -1.42f) }),
            ("WingTip_", new Vector2[] { new(6f, -2.56f), new(6.78f, -3.30f), new(6.78f, -4.40f), new(6f, -5.10f) }),
            ("Flap_", new Vector2[] { new(2.62f, -4.60f), new(4.3f, -4.35f), new(4.3f, -5.64f), new(2.62f, -6.16f) }),
            ("Aileron_", new Vector2[] { new(4.35f, -4.35f), new(5.85f, -4.20f), new(5.85f, -5.17f), new(4.35f, -5.63f) }),
            ("StabTip_", new Vector2[] { new(3.55f, -7.00f), new(4.42f, -7.79f), new(4.42f, -8.98f), new(3.55f, -9.28f) }),
            ("FinTip_", new Vector2[] { new(2.42f, -4.50f), new(2.86f, -4.93f), new(2.86f, -6.37f), new(2.55f, -6.60f) }),
        };
        static readonly Vector2[] Body = { new(0f, 9.40f), new(0.4f, 8.60f), new(0.66f, 7.10f), new(0.83f, 5.20f), new(0.86f, 4.60f), new(1.88f, 3.65f), new(2.15f, 0.90f), new(2.15f, -6.30f), new(1.9f, -8.20f), new(1.3f, -7.80f), new(1.3f, -5.50f), new(0f, -5.50f) };

        void DrawPlan(Vector2 centre, float s, System.Func<string, Color> colour, Color bodyColour, bool details = false)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 M(Vector2 p) => centre + new Vector2(p.x * side, p.y) * s;
                for (int i = 1; i + 1 < Body.Length; i++) Tri(M(Body[0]), M(Body[i]), M(Body[i + 1]), bodyColour);
                Shapes(Plan); if (details) Shapes(Details);
                void Shapes((string part, Vector2[] poly)[] shapes)
                {
                foreach (var (part, poly) in shapes)
                {
                    Color c = colour(part.EndsWith("_") ? part + (side < 0 ? "L" : "R") : part); if (c.a <= 0f) { Outline(poly, M, Red); continue; }
                    for (int i = 1; i + 1 < poly.Length; i++) Tri(M(poly[0]), M(poly[i]), M(poly[i + 1]), c);
                    Outline(poly, M, part == "Jet_Fin_" ? White : Grey);
                }
                }
            }
        }
        void Outline(Vector2[] poly, System.Func<Vector2, Vector2> m, Color c) { for (int i = 0; i < poly.Length; i++) Line(m(poly[i]), m(poly[(i + 1) % poly.Length]), halfSize.x * 0.004f, c); }

        static Color HealthColour(float h) => h > 0.995f ? new Color(0.10f, 0.33f, 0.18f) : h > 0.6f ? new Color(0.45f, 0.42f, 0.1f) : h > 0.3f ? new Color(0.75f, 0.4f, 0.08f) : new Color(0.8f, 0.12f, 0.08f);

        string DamagePage()
        {
            float s = halfSize.y / 11.5f; Vector2 c = new(-halfSize.x * 0.38f, -halfSize.y * 0.02f);
            DrawPlan(c, s, n => { if (damage != null) foreach (var p in damage.parts) if (p != null && p.name == n) return p.Separated ? Color.clear : HealthColour(p.Health); return Grey; },
                     HealthColour(damage != null && damage.Internals != null ? damage.Internals.BodyHealth : 1f), true);
            if (damage != null && damage.Internals != null)
                foreach (var k in damage.Internals.components)
                {
                    if (k.Lost) continue;
                    Vector2 a = c + new Vector2(k.a.x, k.a.z) * s, b = c + new Vector2(k.b.x, k.b.z) * s;
                    Color q = k.Fire > 0f ? (Mathf.Repeat(Time.unscaledTime, 0.5f) < 0.25f ? Red : Amber) : k.Health > 0.995f ? Green : HealthColour(k.Health) * 1.3f;
                    Line(a, (b - a).sqrMagnitude < 1e-8f ? a + Vector2.up * s * .5f : b, s * Mathf.Min(k.radius, .35f) * .6f, q);
                }
            string list = damage != null ? damage.DamageSummary() : "";
            sb.Append(list.Length > 0 ? "<align=right>" + list + "</align>" : "<align=right>NO DAMAGE</align>");
            return "DAMAGE";
        }

        static readonly Weapon[] AirList = { Weapon.HeatSeeker, Weapon.Radar, Weapon.Gun }, GroundList = { Weapon.Strike, Weapon.GuidedBomb, Weapon.SmallBomb, Weapon.Bomb, Weapon.Gun };
        string Stores()
        {
            float s = halfSize.y / 11.5f; Vector2 c = new(0f, -halfSize.y * 0.05f);
            DrawPlan(c, s, _ => new Color(0.05f, 0.09f, 0.08f), new Color(0.07f, 0.12f, 0.11f));
            if (weapons != null)
            {
                void Row(int count, float x0, float y, float dx, float len, bool selected)
                { for (int i = 0; i < count; i++) { Vector2 p = c + new Vector2(x0 + dx * (i - (count - 1) * .5f), y) * s; Line(p, p + Vector2.up * len * s, s * .13f, selected ? White : Green); Tri(p + new Vector2(-.13f, len) * s, p + new Vector2(.13f, len) * s, p + new Vector2(0, len + .45f) * s, selected ? White : Green); } }
                bool ground = weapons.Mode == MasterMode.Ground;
                Row(weapons.radarMissiles, 0f, -1.9f, .42f, 2.6f, weapons.Selected == Weapon.Radar);
                int left = weapons.strikeMissiles + weapons.guidedBombs + weapons.smallBombs + weapons.bombs; Row(left, 0f, -4.6f, left > 8 ? 3.2f / left : left > 6 ? .4f : .55f, 1.9f, weapons.Selected is Weapon.Strike or Weapon.GuidedBomb or Weapon.SmallBomb or Weapon.Bomb);
                for (int i = 0; i < weapons.heatSeekers; i++) { Vector2 p = c + new Vector2((i % 2 == 0 ? -1f : 1f) * (1.6f + .5f * (i / 2)), -1.2f) * s; Line(p, p + Vector2.up * 2.2f * s, s * .12f, weapons.Selected == Weapon.HeatSeeker ? White : Green); }
                sb.Append(weapons.MasterArm ? "<color=#ff4a38>ARMED</color>  " : "SAFE  ").Append(ground ? "A/G\n" : "A/A\n");
                foreach (var w in ground ? GroundList : AirList)
                {
                    bool sel = weapons.Selected == w; if (weapons.Rounds(w) <= 0 && !sel && w != Weapon.Gun) continue;
                    sb.Append(sel ? "<color=#ffffff>> " : "  ").Append(weapons.Name(w)).Append(' ').Append(weapons.Rounds(w)).Append(sel ? "</color>\n" : "\n");
                }
                if (weapons.internalBay) sb.Append(weapons.BayDemand > 0.5f ? "<color=#ffb838>BAY OPEN</color>" : "BAY CLOSED");
                if (weapons.Target != null) sb.Append("\nTGT ").Append((Vector3.Distance(weapons.Target.Position, flight.transform.position) / 1000f).ToString("0.0")).Append(" KM").Append(weapons.Call.Length > 0 ? "\n<color=#ffffff>" + weapons.Call + "</color>" : "");
            }
            return "STORES";
        }

        void Bar(Vector2 at, Vector2 size, float value, Color c)
        {
            Quad(at, at + size, new Color(0.04f, 0.07f, 0.06f)); Quad(at, at + new Vector2(size.x, size.y * Mathf.Clamp01(value)), c);
            float w = halfSize.x * 0.005f; Line(at, at + new Vector2(size.x, 0), w, Grey); Line(at + size, at + new Vector2(size.x, 0), w, Grey); Line(at + size, at + new Vector2(0, size.y), w, Grey); Line(at, at + new Vector2(0, size.y), w, Grey);
        }

        static string Tick(bool done) => done ? "<color=#5dff7a>[x]</color> " : "[ ] ";
        float Rpm(int i) => i < flight.engines.Length ? EngineModel.DisplayRpmPercent(flight.engines[i].Spool, flight.config != null ? flight.config.idleSpool : 0.12f) : 0f;

        string Systems()
        {
            var y = systems; if (y == null) return "SYSTEMS";
            for (int i = 0; i < 2; i++) Bar(new Vector2(halfSize.x * (.42f + .22f * i), -halfSize.y * .55f), new Vector2(halfSize.x * .13f, halfSize.y * 1.1f), Rpm(i) / 105f, y.EngineStateOf(i) == EngineState.Failed ? Red : flight.engines[i].Afterburner ? Amber : Green);
            Bar(new Vector2(halfSize.x * .86f, -halfSize.y * .55f), new Vector2(halfSize.x * .07f, halfSize.y * 1.1f), y.ApuSpool, Cyan);
            bool e1 = y.EngineStateOf(0) == EngineState.Running, e2 = y.EngineStateOf(1) == EngineState.Running;
            if ((!flight.State.onGround && flight.State.airspeed > 20f) || (e1 && e2 && y.Apu == ApuState.Off && y.Get(SwitchFunction.ParkingBrake) == 0))
            {
                for (int i = 0; i < 2; i++) sb.Append("ENG ").Append(i + 1).Append(' ').Append(y.EngineStateOf(i).ToString().ToUpperInvariant()).Append(' ').Append(Mathf.RoundToInt(Rpm(i))).Append("%\n");
                sb.Append("FUEL ").Append(Mathf.RoundToInt(flight.FuelKg)).Append(" KG\nFLOW ").Append(Mathf.RoundToInt(flight.FuelFlow * 3600f)).Append(" KG/H\n");
                sb.Append("HYD ").Append(Mathf.RoundToInt((flight.rig != null ? flight.rig.Hydraulics : 1f) * 100f)).Append("%\nGEN ").Append(y.AcPower ? y.DisplayFault ? "FAULT" : "ON" : "OFF").Append("\nFLCS ").Append(flight.DirectLaw ? "DIRECT" : "NORMAL");
                return "SYSTEMS     E1 E2 A";
            }
            sb.Append(Tick(y.BatteryOn)).Append("BATTERY\n").Append(Tick(y.HudPowered && y.MfdPowered)).Append("HUD / MFD\n").Append(Tick(y.ApuRunning || (e1 && e2))).Append("APU 100%\n").Append(Tick(e1)).Append("ENGINE 1\n").Append(Tick(e2)).Append("ENGINE 2\n")
              .Append(Tick(e1 && e2 && y.Apu == ApuState.Off)).Append("APU OFF\n").Append(Tick(y.Get(SwitchFunction.Canopy) == 0)).Append("CANOPY SHUT\n").Append(Tick(y.Get(SwitchFunction.NoseWheelSteering) == 1)).Append("NWS\n").Append(Tick(y.Get(SwitchFunction.ParkingBrake) == 0)).Append("BRAKE OFF");
            return "START      E1 E2 A";
        }

        /// <summary>Round dial: a 260 degree scale, a coloured sweep, a needle and the value underneath.</summary>
        void Dial(Vector2 c, float r, float value, Color k, string text)
        {
            const float from = -130f, sweep = 260f; value = Mathf.Clamp01(value);
            Vector2 D(float deg) => new(Mathf.Sin(deg * Mathf.Deg2Rad), Mathf.Cos(deg * Mathf.Deg2Rad));
            int n = Mathf.CeilToInt(18 * value);
            for (int i = 0; i < n; i++) Line(c + D(from + sweep * i / 18f) * r * .86f, c + D(from + sweep * Mathf.Min(i + 1f, 18f * value) / 18f) * r * .86f, r * .055f, k);
            for (int i = 0; i < 18; i++) Line(c + D(from + sweep * i / 18f) * r, c + D(from + sweep * (i + 1) / 18f) * r, r * .02f, Green);
            for (int i = 0; i <= 5; i++) Line(c + D(from + sweep * i / 5f) * r, c + D(from + sweep * i / 5f) * r * .76f, r * .025f, Green);
            Line(c, c + D(from + sweep * value) * r * .8f, r * .045f, White);
            Write(text, c + new Vector2(0f, -r * .95f), r * .46f, k, .5f);
        }

        string Engines()
        {
            float h = halfSize.y, x = halfSize.x; var y = systems;
            string[] names = { "RPM", "THRUST", "FLOW" };
            for (int row = 0; row < 3; row++)
            {
                float v0 = h * (.60f - .46f * row); Write(names[row], new Vector2(0f, v0 - h * .05f), h * .095f, White, .5f);
                for (int i = 0; i < 2 && i < flight.engines.Length; i++)
                {
                    var e = flight.engines[i]; bool dead = y != null && y.EngineStateOf(i) == EngineState.Failed; Color k = dead ? Red : e.Afterburner ? Amber : Green;
                    float max = flight.config != null ? flight.config.maxThrustPerEngineNewtons * flight.config.afterburnerThrustFactor : 100000f, flow = flight.FuelFlow * 3600f * Share(i);
                    var at = new Vector2(x * (i == 0 ? -.58f : .58f), v0);
                    if (row == 0) Dial(at, h * .215f, Rpm(i) / 110f, k, Mathf.RoundToInt(Rpm(i)).ToString());
                    else if (row == 1) Dial(at, h * .215f, e.ThrustNewtons / max, k, Mathf.RoundToInt(e.ThrustNewtons / 1000f).ToString());
                    else Dial(at, h * .215f, flow / 30000f, k, (flow / 1000f).ToString("0.0"));
                }
            }
            float base_ = -h * .68f; Line(new Vector2(-x, base_), new Vector2(x, base_), h * .006f, Grey);
            for (int i = 0; i < 2 && i < flight.engines.Length; i++)
            {
                // nozzle position: the vane turns with the thrust vector (drawn at twice the angle)
                float ang = flight.config != null && flight.config.thrustVectorDegrees > 0f ? flight.NozzleAngle(i) * Mathf.Deg2Rad * 2f : 0f; Vector2 q = new(x * (i == 0 ? -.72f : .44f), -h * .84f);
                Line(q, q + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * x * .28f, h * .02f, White);
            }
            sb.Append("<align=center>VECTOR ").Append(Mathf.RoundToInt(flight.NozzleDegrees)).Append("\nAOA ").Append(Mathf.RoundToInt(flight.State.angleOfAttack)).Append("</align>");
            return "ENGINES";
        }
        float Share(int i) { float a = 0f; foreach (var e in flight.engines) a += e.ThrustNewtons; return a > 1f ? flight.engines[i].ThrustNewtons / a : 1f / Mathf.Max(1, flight.engines.Length); }

        /// <summary>Four green data lines beside the keypad: speed, altitude, angle of attack and G, flight clock.</summary>
        void Readout()
        {
            var s = flight.State; if (s.onGround && s.airspeed < 3f) clock = Time.time;
            int t = Mathf.Max(0, Mathf.FloorToInt(Time.time - clock));
            void Row(string name, string value) => sb.Append(name).Append("<pos=38%>").Append(value).Append('\n');
            Row("SPD", Mathf.RoundToInt(s.airspeed * 1.94384f).ToString()); Row("ALT", Mathf.RoundToInt(s.altitude * 3.28084f).ToString());
            Row("AOA", s.angleOfAttack.ToString("0.0") + "<pos=66%>G " + s.loadFactor.ToString("0.0")); Row("TIME", $"{t / 3600:00}:{t / 60 % 60:00}:{t % 60:00}"); sb.Length--;
            Line(new Vector2(-halfSize.x, halfSize.y * .94f), new Vector2(halfSize.x, halfSize.y * .94f), halfSize.y * .012f, Dim); Line(new Vector2(-halfSize.x, -halfSize.y * .94f), new Vector2(halfSize.x, -halfSize.y * .94f), halfSize.y * .012f, Dim);
        }
        float clock;

        // ---- terrain map: north up, coloured by height and slope, sampled from the baked landscape
        const int Cells = 28;
        readonly Color[] ground = new Color[(Cells + 1) * (Cells + 1)]; Vector3 centre; bool sampled;
        static readonly Color Sea = new(0.05f, 0.20f, 0.50f), Shore = new(0.42f, 0.40f, 0.24f), Low = new(0.10f, 0.33f, 0.12f), High = new(0.36f, 0.29f, 0.17f), Peak = new(0.62f, 0.62f, 0.62f);

        string Terrain(float range)
        {
            Transform ac = flight.transform; var world = World.WorldTerrain.Current;
            float h = Mathf.Min(halfSize.x, halfSize.y), scale = h / range, u = h * .05f, w = h * .006f, cell = range * 2f / Cells;
            // the picture is only sampled again after the jet has crossed a cell; in between it slides under the glass
            if (!sampled || Mathf.Abs(ac.position.x - centre.x) > cell || Mathf.Abs(ac.position.z - centre.z) > cell)
            {
                centre = new Vector3(Mathf.Round(ac.position.x / cell) * cell, 0f, Mathf.Round(ac.position.z / cell) * cell); sampled = world != null;
                for (int z = 0; z <= Cells; z++)
                    for (int x = 0; x <= Cells; x++)
                    {
                        float wx = centre.x + (x - Cells / 2) * cell, wz = centre.z + (z - Cells / 2) * cell, y = world != null ? world.Height(wx, wz) : 100f;
                        bool water = y < 1f && (world == null || !world.IsDry(wx, wz)); Color k = water ? Sea : y < 1f ? Low : y < 12f ? Shore : y < 500f ? Color.Lerp(Low, High, y / 500f) : Color.Lerp(High, Peak, (y - 500f) / 900f);
                        if (y >= 1f && world != null) k *= Mathf.Clamp(1f + (world.Height(wx - cell * .4f, wz + cell * .4f) - y) / cell * -2.2f, .55f, 1.5f);   // lit from the north-west
                        k.a = 1f; ground[z * (Cells + 1) + x] = k;
                    }
            }
            Vector2 slide = new Vector2(centre.x - ac.position.x, centre.z - ac.position.z) * scale; int first = v.Count;
            for (int z = 0; z <= Cells; z++)
                for (int x = 0; x <= Cells; x++)
                    Add(new Vector2(Mathf.Clamp(slide.x + (x - Cells / 2) * cell * scale, -halfSize.x, halfSize.x), Mathf.Clamp(slide.y + (z - Cells / 2) * cell * scale, -halfSize.y, halfSize.y)), ground[z * (Cells + 1) + x]);
            for (int z = 0; z < Cells; z++)
                for (int x = 0; x < Cells; x++) { int a = first + z * (Cells + 1) + x, b = a + Cells + 1; tri.Add(a); tri.Add(b); tri.Add(b + 1); tri.Add(a); tri.Add(b + 1); tri.Add(a + 1); }
            Vector2 P(Vector3 p) => new Vector2(p.x - ac.position.x, p.z - ac.position.z) * scale;
            foreach (var t in CombatTarget.All)
            {
                if (t == null || !t.Alive || t.IsPlayer) continue; Vector2 p = P(t.Position); if (!Inside(p)) continue;
                Color k = t.team == Team.Hostile ? Red : Cyan; if (t.airborne) Tri(p + new Vector2(0, u * .7f), p + new Vector2(u * .6f, -u * .5f), p + new Vector2(-u * .6f, -u * .5f), k); else Quad(p - new Vector2(u, u) * .4f, p + new Vector2(u, u) * .4f, k);
            }
            if (combatHud != null && combatHud.Waypoint.HasValue) { Vector2 p = P(combatHud.Waypoint.Value); Line(Vector2.zero, p, w, Amber); if (Inside(p)) Circle(p, u * .8f, w * 1.6f, Amber, 4); }
            Quad(new Vector2(-halfSize.x, halfSize.y * .84f), halfSize, Color.black); Quad(-halfSize, new Vector2(halfSize.x, -halfSize.y * .84f), Color.black);   // title and data strips
            float a0 = flight.State.headingDegrees * Mathf.Deg2Rad; Vector2 f = new(Mathf.Sin(a0), Mathf.Cos(a0)), r = new(f.y, -f.x);
            Tri(f * u * 1.4f, -f * u + r * u * .9f, -f * u - r * u * .9f, White); Line(f * u * 1.4f, f * u * 4f, w, White);
            Write("N", new Vector2(halfSize.x * .88f, halfSize.y * .66f), u * 1.2f, White, .5f); Line(new Vector2(halfSize.x * .88f, halfSize.y * .60f), new Vector2(halfSize.x * .88f, halfSize.y * .44f), w * 1.5f, White);
            float bar = h * .5f; Vector2 s0 = new(halfSize.x * .92f - bar, -halfSize.y * .97f); Line(s0, s0 + new Vector2(bar, 0f), w * 2f, White); Write((range / 2000f).ToString("0") + " KM", s0 + new Vector2(bar * .5f, u * .5f), u, White, .5f);
            if (world == null) Write("NO MAP DATA", new Vector2(0f, -h * .4f), u * 1.4f, White, .5f);
            sb.Append("GROUND ").Append(Mathf.RoundToInt((world != null ? Mathf.Max(0f, world.Height(ac.position.x, ac.position.z)) : 0f) * 3.28084f)).Append(" FT");
            return "TERRAIN MAP";
        }

        string Standby()
        {
            // attitude: horizon band rotated by bank, clipped to the glass
            var s = flight.State; float h = halfSize.y, k = h / 30f; float bank = s.rollDegrees * Mathf.Deg2Rad;
            Vector2 right = new(Mathf.Cos(bank), Mathf.Sin(bank)), up = new(-right.y, right.x);
            Vector2 mid = -up * Mathf.Clamp(s.pitchDegrees, -40f, 40f) * k;
            Half(mid, up, Sky); Half(mid, -up, Earth);
            Line(mid - right * h * 4f, mid + right * h * 4f, h * .012f, White);
            for (int p = -20; p <= 20; p += 10) if (p != 0) { Vector2 m = mid + up * p * k; Line(m - right * h * .22f, m + right * h * .22f, h * .008f, White); }
            Line(new Vector2(-h * .5f, 0), new Vector2(-h * .18f, 0), h * .02f, Amber); Line(new Vector2(h * .18f, 0), new Vector2(h * .5f, 0), h * .02f, Amber); Quad(new Vector2(-h * .02f, -h * .02f), new Vector2(h * .02f, h * .02f), Amber);
            Quad(-halfSize, new Vector2(halfSize.x, -h * .56f), Color.black);   // strip behind the numbers
            float full = flight.config != null && flight.config.fuelKg > 0f ? flight.config.fuelKg : 1f; int step = Mathf.CeilToInt(Mathf.Clamp01(flight.FuelKg / full) * 10f);   // fuel in tenths, as a column
            Quad(new Vector2(halfSize.x * .78f, -halfSize.y), halfSize, Color.black);
            for (int i = 0; i < 10; i++) Quad(new Vector2(halfSize.x * .83f, h * (-.94f + i * .19f)), new Vector2(halfSize.x * .97f, h * (-.94f + i * .19f + .14f)), i < step ? step <= 2 ? Red : Green : Dim);
            sb.Append(Mathf.RoundToInt(s.airspeed * 1.94384f)).Append(" KT<pos=46%>").Append(Mathf.RoundToInt(s.altitude * 3.28084f)).Append(" FT");
            return $"{Mathf.RoundToInt(s.headingDegrees) % 360:000}";
        }

        string Cautions()
        {
            var s = flight.State; int n = 0;
            void C(bool on, string text, bool red = false) { if (!on || n >= 5) return; n++; sb.Append(red ? "<color=#ff4a38>" : "<color=#ffb838>").Append(text).Append("</color>\n"); }
            var inside = damage != null ? damage.Internals : null;
            if (inside != null) foreach (var c in inside.components) if (c.Fire > 0f && !c.Lost) C(true, c.displayName + " FIRE", true);
            bool air = !s.onGround;
            for (int i = 0; i < flight.engines.Length; i++) C(flight.engines[i].State == EngineState.Failed || (air && flight.engines[i].State == EngineState.Off), "ENG " + (i + 1) + " OUT", true);
            if (flight.config != null && flight.config.fuelKg > 0f) { C(flight.FuelKg < flight.config.fuelKg * .1f, "FUEL LOW", true); C(flight.FuelLeak > .5f, "FUEL LEAK"); }
            C(flight.rig != null && flight.rig.Hydraulics < .7f, "HYD PRESS"); C(flight.DirectLaw, "FLCS DIRECT"); C(systems != null && systems.DisplayFault, "GEN FAULT");
            C(damage != null && damage.SeparatedCount > 0, "STRUCTURE", true); C(damage != null && damage.WeakestAttachedHealth() < .6f, "STRUCT DAMAGE");
            C(air && systems != null && !systems.GearDown && s.airspeed < 95f && s.verticalSpeed < -2f && s.altitude < 400f, "GEAR UP"); C(flight.PostStall, "HIGH ALPHA");
            C(systems != null && systems.Get(SwitchFunction.Canopy) == 1, "CANOPY OPEN"); C(systems != null && systems.Get(SwitchFunction.ParkingBrake) == 1, "PARK BRAKE");
            if (n == 0) sb.Append("NO CAUTIONS\n");
            float full = flight.config != null && flight.config.fuelKg > 0f ? flight.config.fuelKg : 1f, f = flight.FuelKg / full;
            Vector2 a = new(-halfSize.x * .92f, -halfSize.y * .92f); Quad(a, a + new Vector2(halfSize.x * 1.84f, halfSize.y * .12f), new Color(.05f, .08f, .07f)); Quad(a, a + new Vector2(halfSize.x * 1.84f * Mathf.Clamp01(f), halfSize.y * .12f), f < .1f ? Red : f < .25f ? Amber : Green);
            return $"FUEL {Mathf.RoundToInt(flight.FuelKg)} KG";
        }

        // ------------------------------------------------------------------ drawing
        bool Inside(Vector2 p) => Mathf.Abs(p.x) < halfSize.x * .97f && Mathf.Abs(p.y) < halfSize.y * .97f;
        void Circle(Vector2 c, float r, float w, Color k, int n) { for (int i = 0; i < n; i++) { float a = i * Mathf.PI * 2f / n, b = (i + 1) * Mathf.PI * 2f / n; Line(c + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * r, c + new Vector2(Mathf.Sin(b), Mathf.Cos(b)) * r, w, k); } }
        void Quad(Vector2 a, Vector2 b, Color c) { int i = v.Count; Add(a, c); Add(new Vector2(a.x, b.y), c); Add(b, c); Add(new Vector2(b.x, a.y), c); tri.Add(i); tri.Add(i + 1); tri.Add(i + 2); tri.Add(i); tri.Add(i + 2); tri.Add(i + 3); }

        readonly List<Vector2> poly = new(8), clipped = new(8);
        /// <summary>The part of the screen on the up side of a line, filled.</summary>
        void Half(Vector2 p, Vector2 up, Color c)
        {
            poly.Clear(); poly.Add(new(-halfSize.x, -halfSize.y)); poly.Add(new(-halfSize.x, halfSize.y)); poly.Add(new(halfSize.x, halfSize.y)); poly.Add(new(halfSize.x, -halfSize.y));
            clipped.Clear();
            for (int i = 0; i < poly.Count; i++)
            {
                Vector2 a = poly[i], b = poly[(i + 1) % poly.Count]; float da = Vector2.Dot(a - p, up), db = Vector2.Dot(b - p, up);
                if (da >= 0f) clipped.Add(a);
                if (da * db < 0f) clipped.Add(Vector2.Lerp(a, b, da / (da - db)));
            }
            for (int i = 1; i + 1 < clipped.Count; i++) Tri(clipped[0], clipped[i], clipped[i + 1], c);
        }

        void Line(Vector2 a, Vector2 b, float w, Color c)
        {
            Vector2 d = b - a; float t0 = 0f, t1 = 1f;
            for (int e = 0; e < 4; e++)
            {
                float p = e == 0 ? -d.x : e == 1 ? d.x : e == 2 ? -d.y : d.y, q = e == 0 ? a.x + halfSize.x : e == 1 ? halfSize.x - a.x : e == 2 ? a.y + halfSize.y : halfSize.y - a.y;
                if (Mathf.Abs(p) < 1e-9f) { if (q < 0f) return; continue; }
                float r = q / p; if (p < 0f) t0 = Mathf.Max(t0, r); else t1 = Mathf.Min(t1, r);
            }
            if (t0 >= t1) return;
            Vector2 A = a + d * t0, B = a + d * t1, n = new Vector2(-d.y, d.x).normalized * w; int i = v.Count;
            Add(A - n, c); Add(A + n, c); Add(B + n, c); Add(B - n, c); tri.Add(i); tri.Add(i + 1); tri.Add(i + 2); tri.Add(i); tri.Add(i + 2); tri.Add(i + 3);
        }
        // stroke letters on a 3 x 5 grid (a..o, left to right from the bottom row), so pages can put short labels anywhere
        static readonly Dictionary<char, string> Strokes = new()
        {
            ['0'] = "amoca", ['1'] = "jnb ac", ['2'] = "moigac", ['3'] = "moca gi", ['4'] = "mgi oc", ['5'] = "omgica", ['6'] = "omacig", ['7'] = "mob", ['8'] = "amoca gi", ['9'] = "igmoca",
            ['A'] = "ajnlc gi", ['B'] = "amnlhfba gh", ['C'] = "omac", ['D'] = "amnlfba", ['E'] = "omac gh", ['F'] = "oma gh", ['G'] = "omacih", ['H'] = "am co gi", ['I'] = "bn", ['J'] = "ocad", ['K'] = "am ogc", ['L'] = "mac",
            ['M'] = "amhoc", ['N'] = "amco", ['O'] = "amoca", ['P'] = "amoig", ['Q'] = "amoca ec", ['R'] = "amoig hc", ['S'] = "omgica", ['T'] = "mo nb", ['U'] = "maco", ['V'] = "mbo", ['W'] = "mahco", ['X'] = "mc oa", ['Y'] = "mho hb", ['Z'] = "moac",
            ['-'] = "gi", ['/'] = "ao", ['.'] = ".",
        };
        /// <summary>Vector label: bottom edge at at.y, h tall; align 0 = starts at at.x, 0.5 = centred, 1 = ends there.</summary>
        void Write(string s, Vector2 at, float h, Color c, float align)
        {
            float cw = h * .5f, adv = h * .74f, w = h * .075f, total = 0f;
            foreach (char k in s) total += k == '.' ? adv * .45f : adv;
            float x = at.x - (total - (adv - cw)) * align;
            foreach (char k in s)
            {
                if (k == '.') { Quad(new Vector2(x, at.y - w), new Vector2(x + w * 2.4f, at.y + w * 1.4f), c); x += adv * .45f; continue; }
                if (Strokes.TryGetValue(k, out var path))
                    for (int i = 0; i + 1 < path.Length; i++)
                    {
                        if (path[i] == ' ' || path[i + 1] == ' ') continue;
                        int p = path[i] - 'a', q = path[i + 1] - 'a';
                        Vector2 a = new(x + p % 3 * cw * .5f, at.y + p / 3 * h * .25f), b = new(x + q % 3 * cw * .5f, at.y + q / 3 * h * .25f), e = (b - a).normalized * w; Line(a - e, b + e, w, c);
                    }
                x += adv;
            }
        }
        void Tri(Vector2 a, Vector2 b, Vector2 c, Color k) { int i = v.Count; Add(a, k); Add(b, k); Add(c, k); tri.Add(i); tri.Add(i + 1); tri.Add(i + 2); }
        // the display material writes no depth, so shapes cover each other in drawing order
        void Add(Vector2 p, Color c) { v.Add(p); col.Add(c); }
    }
}
