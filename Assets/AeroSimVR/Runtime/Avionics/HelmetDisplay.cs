using System.Collections.Generic;
using AeroSimVR.Combat;
using AeroSimVR.Flight;
using AeroSimVR.XR;
using TMPro;
using UnityEngine;

namespace AeroSimVR.Avionics
{
    /// <summary>
    /// The pilot's helmet display (2026-12-25): the HUD, not tied to its glass, so targets keep their boxes wherever the pilot looks.
    /// Since 2026-12-27 it has the shapes, sizes, line width, colour and text lines of the HUD (<see cref="Symbology"/>, CombatHud). World
    /// symbols (contacts, waypoint, gun lead, flight path, horizon) lie on their true direction from the head and are drawn here
    /// also where they cross the glass; speed, height, weapon, seeker circle and launch zone go with the head and give way when the
    /// pilot looks through the HUD or down at the panel. Only the chosen contact and the one looked at carry text: that is the
    /// one the next press of "next target" takes. While it is on, the weapons lock what the pilot looks at.
    /// Lines are one mesh, drawn 40 m away over everything. Needs the battery.
    /// </summary>
    [DefaultExecutionOrder(150)]       // after the HUD (its glass and power are asked here)
    public sealed class HelmetDisplay : MonoBehaviour
    {
        const string Key = "AeroSim.HelmetDisplay";
        /// <summary>The pilot's choice, kept between flights.</summary>
        public static bool Shown { get => PlayerPrefs.GetInt(Key, 1) == 1; set => PlayerPrefs.SetInt(Key, value ? 1 : 0); }

        public FlightModel flight; public AircraftSystems systems; public WeaponSystem weapons; public HudRenderer hud; public CombatHud combatHud;
        public Material lineMaterial, textMaterial;
        [Tooltip("Metres from the head to the symbols.")] [Min(5)] public float distance = 40f;

        static readonly Color Alarm = new(1f, 0.16f, 0.12f, 1f);      // a missile on its way: the only thing that is not in the colour of the HUD
        Color Own => hud != null ? hud.colour : new Color(0.35f, 1f, 0.45f, 1f);
        Color Faint { get { var c = Own; c.a = 0.45f; return c; } }

        /// <summary>One mesh of lines. "sky" lies on true directions, "block" goes with the head.</summary>
        sealed class Sheet
        {
            public readonly List<Vector3> verts = new(1024); public readonly List<Color> colours = new(1024); public readonly List<int> tris = new(1536);
            public Mesh mesh; public Transform at;
            public void Clear() { verts.Clear(); colours.Clear(); tris.Clear(); }
            public void Upload(float size) { mesh.Clear(); mesh.SetVertices(verts); mesh.SetColors(colours); mesh.SetTriangles(tris, 0); mesh.bounds = new Bounds(Vector3.zero, Vector3.one * size); }
        }
        readonly Sheet sky = new(), block = new(); Sheet sheet;
        Transform view; bool glassOn, blockShown; float freeSince = -1f;
        readonly List<Transform> carried = new(); readonly List<Pose> carriedPose = new(); Quaternion drawnFor = Quaternion.identity;
        readonly List<TextMeshPro> pool = new(); int used; float nextText; bool freshText;
        Vector3 eye, right, up, forward;
        float width, degrees = 1f;          // of one metre on the glass, symbolScale included

        sealed class SkyPen : Symbology.IPen { public HelmetDisplay o; public Vector3 d; public Color c; public void Line(Vector2 a, Vector2 b) => o.Line(o.Offset(d, a.x * o.degrees, a.y * o.degrees), o.Offset(d, b.x * o.degrees, b.y * o.degrees), c); }
        SkyPen pen;
        SkyPen At(Vector3 d, Color c) { pen ??= new SkyPen { o = this }; pen.d = d; pen.c = c; return pen; }
        float Glass => hud != null ? Mathf.Clamp(Vector3.Distance(hud.LayoutEye, hud.transform.position), 0.3f, 1.2f) : 0.65f;
        float ScaleOf => hud != null ? hud.symbolScale : 1.25f;

        /// <summary>Drawn in the last frame (tests and tools).</summary>
        public bool Active { get; private set; }
        public int Boxes { get; private set; }
        public int LabelsUsed => used;
        public int LineCount => (sky.tris.Count + block.tris.Count) / 6;
        /// <summary>The numbers that go with the head are drawn.</summary>
        public bool BlockShown => blockShown;

        public Transform Head => hud != null && hud.eye != null ? hud.eye : Camera.main != null ? Camera.main.transform : null;
        public bool Ready => Shown && !OutsideView.Active && (systems == null || systems.BatteryOn) && Head != null;

        void OnEnable() => UnityEngine.Rendering.RenderPipelineManager.beginContextRendering += Follow;
        void OnDisable() { UnityEngine.Rendering.RenderPipelineManager.beginContextRendering -= Follow; if (hud != null) hud.VisorOn = false; if (weapons != null) weapons.sight = weapons.head = null; if (view != null) view.gameObject.SetActive(false); Active = false; }
        void OnDestroy() { if (view != null) Dispose(view.gameObject); if (sky.mesh != null) Dispose(sky.mesh); if (block.mesh != null) Dispose(block.mesh); }
        static void Dispose(Object o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        void LateUpdate() => Render();

        /// <summary>Builds the picture for the present head pose. Public for tests and captures.</summary>
        public void Render()
        {
            Active = Ready && flight != null; if (hud != null) hud.VisorOn = Active;
            if (weapons != null) { weapons.sight = Active ? Head : null; weapons.head = OutsideView.Active ? null : Head; }
            if (view == null) { if (!Active) return; Build(); }
            if (view.gameObject.activeSelf != Active) view.gameObject.SetActive(Active);
            sky.Clear(); block.Clear(); sheet = sky; carried.Clear(); carriedPose.Clear(); used = 0; Boxes = 0;
            if (!Active) return;
            Transform head = Head; eye = head.position; right = head.right; up = head.up; forward = head.forward;
            drawnFor = head.rotation; view.SetPositionAndRotation(eye, Quaternion.identity); block.at.SetPositionAndRotation(eye, Quaternion.identity);
            width = (hud != null ? hud.lineWidth : 0.0007f) / Glass * distance; degrees = Mathf.Rad2Deg / Glass * ScaleOf;
            if (combatHud != null) combatHud.Texts();
            freshText = !Application.isPlaying || Time.unscaledTime >= nextText; if (freshText) nextText = Time.unscaledTime + 0.1f;

            bool powered = hud != null && hud.Powered, throughHud = powered && hud.ThroughWindow(eye, eye + forward * distance);
            glassOn = powered;
            // the numbers of the visor would lie on those of the HUD as long as any of them is seen through its glass
            foreach (var p in BlockEdge) throughHud |= powered && hud.ThroughWindow(eye, eye + Offset(forward, p.x, p.y));
            bool free = !throughHud && !ReadingPanel(flight.transform.InverseTransformDirection(forward), blockShown);
            if (!free) freeSince = -1f; else if (freeSince < 0f) freeSince = Time.unscaledTime;
            blockShown = free && (blockShown || !Application.isPlaying || Time.unscaledTime - freeSince > 0.25f);     // no flicker at the edge of the glass
            Targets(powered);
            World(powered);
            if (blockShown) { sheet = block; HeadBlock(); sheet = sky; }
            for (int i = used; i < pool.Count; i++) if (pool[i].enabled) pool[i].enabled = false;
            sky.Upload(distance * 2.2f); block.Upload(distance * 2.2f);
        }

        /// <summary>The pilot looks at the instruments: the numbers of the visor would lie on them (2026-12-28). In front that begins just
        /// below the nose, to the sides, where the ground is, later. shown = they are on now, and stay a little longer.</summary>
        public static bool ReadingPanel(Vector3 look, bool shown)
        {
            float down = -Mathf.Asin(Mathf.Clamp(look.normalized.y, -1f, 1f)) * Mathf.Rad2Deg, side = Mathf.Abs(Mathf.Atan2(look.x, look.z)) * Mathf.Rad2Deg;
            return down > (side < 50f ? 5f : 15f) - (shown ? 0f : 2f);
        }

        /// <summary>The headset gives a newer head pose right before the picture is drawn. What goes with the head goes along, otherwise it
        /// trails behind every turn of the head.</summary>
        void Follow(UnityEngine.Rendering.ScriptableRenderContext _, List<Camera> cameras)
        {
            if (!Active || !Application.isPlaying || block.at == null) return;
            Transform head = Head; if (head == null) return;
            Quaternion turn = head.rotation * Quaternion.Inverse(drawnFor); Vector3 now = head.position;
            block.at.SetPositionAndRotation(now, turn);
            for (int i = 0; i < carried.Count; i++) carried[i].SetPositionAndRotation(now + turn * carriedPose[i].position, turn * carriedPose[i].rotation);
        }

        static readonly Vector2[] BlockEdge = { new(-10.5f, 0f), new(-8f, 0f), new(-9.5f, -4f), new(8f, 0f), new(11f, 0f), new(0f, 6.6f), new(-4f, -6f), new(4f, -6f), new(0f, -3f), new(0f, 3f) };

        void Build()
        {
            view = new GameObject("Helmet Symbols").transform; view.SetParent(transform, false);
            sky.at = view; block.at = new GameObject("Head Block").transform; block.at.SetParent(view, false);
            foreach (var s in new[] { sky, block })
            {
                s.mesh = new Mesh { name = "Helmet Symbols" }; s.mesh.MarkDynamic(); s.at.gameObject.AddComponent<MeshFilter>().sharedMesh = s.mesh;
                var lines = s.at.gameObject.AddComponent<MeshRenderer>(); lines.sharedMaterial = lineMaterial;
                lines.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lines.receiveShadows = false; lines.sortingOrder = 20;
            }
        }

        // ------------------------------------------------------------------ what it shows
        void Targets(bool hudPowered)
        {
            // on the glass the HUD's own lines name the target; elsewhere the text stands at the symbol
            bool Free(Vector3 d) => !(hudPowered && hud.ThroughWindow(eye, eye + d * distance));
            Vector3 chosen = weapons != null && weapons.Ready && weapons.Target != null ? (weapons.Target.Position - eye).normalized : Vector3.zero;
            var w = weapons; CombatTarget self = w != null ? w.Self : null, pick = w != null && w.Ready ? w.Target : null, looked = w != null && w.Ready ? w.LookedAt() : null;
            foreach (var t in CombatTarget.All)
            {
                if (t == null || t == self || !t.Alive) continue;
                Vector3 d = t.Position - eye; float range = d.magnitude;
                if (range < 1f || range > WeaponSystem.SightRange && t != pick) continue;
                d /= range; float off = Vector3.Dot(d, forward);
                if (t == pick && off < 0.80f) Pointer(d, 0.046f, Own, off < 0.25f ? Named(t, range) : null);
                if (off < 0.25f) continue;
                Boxes++;
                if (t == pick)
                {
                    float b = Symbology.BoxFor(t, range, Glass, ScaleOf), h = b * degrees;
                    Symbology.Chosen(At(d, Own), b, w.Locked);
                    if (!Free(d)) continue;
                    Write(BesideBlock(Offset(d, 0f, -h * (w.Locked ? 1.4f : 1f) - Small), false), Named(t, range), Own, Small);
                    string call = w.ArmReminder ? "MASTER ARM" : w.Call; if (call.Length > 0) Write(BesideBlock(Offset(d, 0f, h * (w.Locked ? 1.4f : 1f) + Small), true), call, Own, Small);
                }
                else { Symbology.Contact(At(d, Own), t.airborne, t.team == Team.Friendly); if (t == looked && Free(d) && Vector3.Dot(d, chosen) < 0.9986f) Write(Offset(d, 0f, -0.0026f * degrees - Small), Named(t, range), Own, Small); }
            }

            if (w == null) return;
            if (w.Incoming != null)
            {
                Vector3 d = (w.Incoming.transform.position - eye).normalized; bool flash = Mathf.Repeat(Time.unscaledTime, 0.3f) < 0.2f;
                if (flash) Symbology.Chosen(At(d, Alarm), Symbology.Box * 1.4f, true);
                if (Vector3.Dot(d, forward) < 0.85f) Pointer(d, 0.056f, Alarm, (w.Incoming.RadarGuided ? "RADAR  " : "HEAT  ") + Km(w.IncomingRange));
                else Write(Offset(d, 0f, -2.0f), (w.Incoming.RadarGuided ? "RADAR  " : "HEAT  ") + Km(w.IncomingRange), Alarm, Small);
            }
            if (w.Selected == Weapon.Gun && w.InRange && pick != null && self != null)
            {
                Vector3 lead = (GunFire.LeadPoint(w.transform.position, self.Velocity, pick.Position, pick.Velocity) - eye).normalized;
                Symbology.GunPipper(At(lead, Own)); Vector3 to = (pick.Position - eye).normalized; if (Vector3.Dot(to, forward) > 0.25f) Line(to * distance, lead * distance, Own);
            }
        }

        void World(bool hudPowered)
        {
            bool Free(Vector3 d) => !(hudPowered && hud.ThroughWindow(eye, eye + d * distance));
            if (combatHud != null && combatHud.Waypoint.HasValue)
            {
                Vector3 to = combatHud.Waypoint.Value - eye; float range = to.magnitude; Vector3 d = to / Mathf.Max(range, 1f);
                if (Vector3.Dot(d, forward) > 0.25f)
                {
                    Symbology.Waypoint(At(d, Own)); if (Free(d)) Write(Offset(d, 0f, 0.004f * degrees + Small), combatHud.WaypointLabel + "  " + Km(range), Own, Small);
                }
                else if (weapons == null || weapons.Target == null) Pointer(d, 0.046f, Own, combatHud.WaypointLabel);
            }
            Vector3 v = flight.ShownVelocity;
            if (v.magnitude > 30f)
            {
                Vector3 d = v.normalized;
                if (Vector3.Dot(d, forward) > 0.3f && Free(d)) Symbology.FlightPath(At(d, Own));
            }
            // horizon: short dashes every ten degrees around the direction of view, with the four quarters of the compass
            Vector3 flat = new(forward.x, 0f, forward.z); if (flat.sqrMagnitude < 0.05f) return;
            int middle = Mathf.RoundToInt(Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg / 10f) * 10;
            for (int az = middle - 40; az <= middle + 40; az += 10)
            {
                Vector3 a = Level(az - 1.6f), b = Level(az + 1.6f);
                if (Vector3.Dot(a, forward) < 0.3f || !Free(a) || !Free(b)) continue;
                Line(a * distance, b * distance, Faint);
                int h = (az % 360 + 360) % 360;
                if (h % 90 == 0) Write(Level(az) * distance + Vector3.up * (distance * 0.016f), h == 0 ? "N" : h == 90 ? "E" : h == 180 ? "S" : "W", Faint, Small);
            }
        }

        static Vector3 Level(float azimuth) { float a = azimuth * Mathf.Deg2Rad; return new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)); }

        void HeadBlock()
        {
            var s = flight.State; Vector3 d = forward; var w = weapons; const float wide = 9.5f, digits = 0.75f;
            Symbology.Cross(At(d, Own));
            Frame(d, -wide, 0f, 1.35f, 0.62f); Frame(d, wide, 0f, 1.6f, 0.62f);
            Write(Offset(d, -wide, 0f), Number(Mathf.RoundToInt(s.airspeed * 1.94384f)), Own, digits); Write(Offset(d, wide, 0f), Number(Mathf.RoundToInt(s.altitude * 3.28084f)), Own, digits);
            Write(Offset(d, -wide, -2.1f), freshText ? $"G {s.loadFactor:0.0}\nM {s.mach:0.00}\nα {s.angleOfAttack:0}" : null, Own, Small);
            Write(Offset(d, 0f, 6.6f), freshText ? $"{Mathf.Repeat(Mathf.RoundToInt(s.headingDegrees), 360):000}" : null, Own, digits);
            if (w == null) return;
            if (CombatHud.HasSeeker(w)) Symbology.Seeker(At(d, Own), w.LockProgress);
            if (CombatHud.HasRangeBar(w)) Symbology.RangeBar(At(d, Own), w);
            if (combatHud != null) { Write(Offset(d, 0f, -5.6f), combatHud.Cue, Own, Small); Write(Offset(d, 0f, -6.6f), combatHud.Status, Own, Small); }
            string warn = w.Incoming != null ? w.Incoming.RadarGuided ? w.Incoming.Blind ? "NOTCHED" : "NOTCH + CHAFF" : "FLARES" : w.Tracked ? "SAM" : s.stallWarning ? "STALL" : "";
            if (warn.Length > 0) Write(Offset(d, 0f, 5.2f), warn, w.Incoming != null ? Alarm : Own, digits);
        }

        // ------------------------------------------------------------------ drawing: directions are seen from the head
        const float Small = 0.62f;           // height of the capitals, degrees
        static string Named(CombatTarget t, float range) => t.displayName + "  " + Km(range);
        static string Km(float metres) => metres < 1000f ? Number(Mathf.RoundToInt(metres / 50f) * 50) + " m" : Tenths(Mathf.RoundToInt(metres / 100f));
        static readonly Dictionary<int, string> numbers = new(), tenths = new();
        static string Number(int n) { if (!numbers.TryGetValue(n, out var s)) { if (numbers.Count > 4000) numbers.Clear(); numbers[n] = s = n.ToString(); } return s; }
        static string Tenths(int n) { if (!tenths.TryGetValue(n, out var s)) tenths[n] = s = (n / 10f).ToString("0.0") + " km"; return s; }

        /// <summary>Point beside a direction, in degrees along the head's axes, on the symbol sphere.</summary>
        Vector3 Offset(Vector3 d, float x, float y)
        {
            Vector3 r = Vector3.Cross(up, d); if (r.sqrMagnitude < 1e-4f) r = right; r.Normalize(); Vector3 u = Vector3.Cross(d, r);
            return (d + r * Mathf.Tan(x * Mathf.Deg2Rad) + u * Mathf.Tan(y * Mathf.Deg2Rad)).normalized * distance;
        }

        void Line(Vector3 a, Vector3 b, Color c)
        {
            var (verts, colours, tris) = (sheet.verts, sheet.colours, sheet.tris);
            Vector3 n = Vector3.Cross(b - a, a + b); if (n.sqrMagnitude < 1e-8f) return;
            n = n.normalized * (width * 0.5f); int i = verts.Count;
            verts.Add(a - n); verts.Add(a + n); verts.Add(b + n); verts.Add(b - n);
            for (int k = 0; k < 4; k++) colours.Add(c);
            tris.Add(i); tris.Add(i + 1); tris.Add(i + 2); tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
        }

        void Frame(Vector3 d, float x, float y, float w, float h) { Vector3 a = Offset(d, x - w, y - h), b = Offset(d, x + w, y - h), e = Offset(d, x + w, y + h), f = Offset(d, x - w, y + h); Line(a, b, Own); Line(b, e, Own); Line(e, f, Own); Line(f, a, Own); }

        /// <summary>Arrow around the centre of view toward something the pilot cannot see.</summary>
        void Pointer(Vector3 d, float radius, Color c, string text)
        {
            Vector2 p = new(Vector3.Dot(d, right), Vector3.Dot(d, up)); if (p.sqrMagnitude < 1e-6f) p = Vector2.right; p.Normalize();
            sheet = block; Symbology.Arrow(At(forward, c), p, radius);
            // on the glass the HUD's own line names the target; a missile is always named
            if (text != null) { Vector2 q = p * (radius * degrees + 1.2f); Vector3 at = Offset(forward, q.x, q.y); if (c == Alarm || !(glassOn && hud.ThroughWindow(eye, eye + at))) Write(at, text, c, Small); }
            sheet = sky;
        }

        /// <summary>Moves a target's text off the numbers of the head block: above them or below.</summary>
        Vector3 BesideBlock(Vector3 at, bool above)
        {
            if (!blockShown) return at;
            float z = Vector3.Dot(at, forward); if (z <= 0f) return at;
            float x = Mathf.Atan2(Vector3.Dot(at, right), z) * Mathf.Rad2Deg, y = Mathf.Atan2(Vector3.Dot(at, up), z) * Mathf.Rad2Deg;
            if (Mathf.Abs(x) < 5.5f || Mathf.Abs(x) > 14.5f) return at;
            float low = x < 0f ? -4.4f : -1.5f, high = 1.5f;       // speed with three lines on the left, height on the right
            return y <= low || y >= high ? at : Offset(forward, x, above ? high : low);
        }

        /// <summary>Text at a point of the symbol sphere; height in degrees. A null text keeps what the label shows.</summary>
        void Write(Vector3 at, string text, Color c, float degrees)
        {
            if (used >= 32) return;
            TextMeshPro t;
            if (used < pool.Count) t = pool[used];
            else
            {
                var g = new GameObject("Helmet Text"); g.transform.SetParent(view, false); t = g.AddComponent<TextMeshPro>(); ((RectTransform)g.transform).sizeDelta = new Vector2(20f, 2f);
                if (textMaterial != null) t.fontSharedMaterial = textMaterial;
                t.alignment = TextAlignmentOptions.Center; t.textWrappingMode = TextWrappingModes.NoWrap; t.raycastTarget = false; t.sortingOrder = 21; t.fontSize = 10f; pool.Add(t); text ??= "";
            }
            used++;
            if (!t.enabled) t.enabled = true;
            if (text != null && t.text != text) t.text = text;
            if (t.color != c) t.color = c;
            // size 10 is an em of one metre; capitals are 0.7 of it
            t.transform.SetPositionAndRotation(eye + at, Quaternion.LookRotation(at, up)); t.transform.localScale = Vector3.one * (Mathf.Tan(degrees * Mathf.Deg2Rad) * distance / 0.7f / Mathf.Max(0.01f, transform.lossyScale.x));
            if (sheet == block) { carried.Add(t.transform); carriedPose.Add(new Pose(at, t.transform.rotation)); }
        }
    }
}
