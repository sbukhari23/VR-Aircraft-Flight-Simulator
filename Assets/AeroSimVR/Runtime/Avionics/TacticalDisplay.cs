using System.Collections.Generic;
using AeroSimVR.Combat;
using AeroSimVR.Flight;
using AeroSimVR.XR;
using TMPro;
using UnityEngine;

namespace AeroSimVR.Avionics
{
    /// <summary>
    /// Tactical page of the left display: heading-up map with range rings, friendly and hostile contacts, missiles, the
    /// canyon route and the current waypoint. Pressing the screen switches between this page and the flight data; it
    /// comes up by itself after take-off. Drawn as one small vertex-coloured mesh at 10 Hz.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class TacticalDisplay : CockpitPokeControl
    {
        public FlightModel flight;
        public FlightDataDisplay flightPage;
        public CombatHud combatHud;
        public WeaponSystem weapons;
        public TMP_Text caption;
        [Tooltip("Half size of the usable screen, metres.")]
        public Vector2 halfSize = new(0.06f, 0.06f);
        public float rangeMetres = 15000f;
        [Range(1, 30)] public float refreshHz = 10f;

        public bool ShowingTactical { get; private set; }
        public int LastContacts { get; private set; }

        static readonly Color Green = new(0.35f, 0.9f, 0.45f), Dim = new(0.12f, 0.35f, 0.18f), Red = new(1f, 0.3f, 0.22f),
                              Cyan = new(0.4f, 0.85f, 1f), Amber = new(1f, 0.75f, 0.25f), River = new(0.12f, 0.3f, 0.5f);
        Mesh mesh; MeshRenderer rend; float next; bool wasOnGround = true;
        readonly List<Vector3> v = new(1024); readonly List<Color> col = new(1024); readonly List<int> tri = new(2048);

        void Awake()
        {
            mesh = new Mesh { name = "Tactical Page" }; mesh.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = mesh; rend = GetComponent<MeshRenderer>();
            Show(false);
        }

        protected override void OnPress(CockpitHand hand) => Show(!ShowingTactical);

        public void Show(bool tactical)
        {
            ShowingTactical = tactical;
            if (flightPage != null && flightPage.text != null) flightPage.text.enabled = !tactical;
            if (caption != null) caption.enabled = tactical;
            if (rend != null) rend.enabled = tactical;
        }

        void Update()
        {
            if (flight == null) return;
            bool ground = flight.State.onGround;
            if (wasOnGround && !ground && flight.State.altitude > 30f) { wasOnGround = false; Show(true); }
            else if (ground) wasOnGround = true;
            if (!ShowingTactical || Time.unscaledTime < next) return;
            next = Time.unscaledTime + 1f / refreshHz;
            Redraw();
        }

        public void Redraw()
        {
            v.Clear(); col.Clear(); tri.Clear();
            bool on = systems == null || systems.MfdPowered;
            if (caption != null) caption.enabled = on && ShowingTactical;
            if (on) Draw();
            mesh.Clear(); mesh.SetVertices(v); mesh.SetColors(col); mesh.SetTriangles(tri, 0);
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(halfSize.x * 2f, halfSize.y * 2f, 0.01f));
        }

        void Draw()
        {
            Transform ac = flight.transform;
            float heading = flight.State.headingDegrees;
            Quaternion toMap = Quaternion.Euler(0f, -heading, 0f);
            float scale = Mathf.Min(halfSize.x, halfSize.y) * 1.55f / rangeMetres;
            Vector2 own = new Vector2(0f, -halfSize.y * 0.55f);      // own ship low on the screen: more room ahead
            Vector2 Map(Vector3 w) { Vector3 d = toMap * (w - ac.position); return own + new Vector2(d.x, d.z) * scale; }
            for (int ring = 1; ring <= 3; ring++)
            {
                float r = rangeMetres * ring / 3f * scale;
                for (int i = 0; i < 48; i++) { float a = i * Mathf.PI / 24f, b = (i + 1) * Mathf.PI / 24f; Line(own + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * r, own + new Vector2(Mathf.Sin(b), Mathf.Cos(b)) * r, 0.0004f, Dim); }
            }
            var world = World.WorldTerrain.Current;
            if (world != null)
                for (int i = 0; i + 1 < world.canyonRoute.Length; i++) Line(Map(world.canyonRoute[i]), Map(world.canyonRoute[i + 1]), 0.0014f, River);
            LastContacts = 0;
            CombatTarget locked = weapons != null ? weapons.Target : null;
            foreach (var t in CombatTarget.All)
            {
                if (t == null || !t.Alive || t.IsPlayer) continue;
                Vector2 p = Map(t.Position); if (!Inside(p)) continue;
                LastContacts++;
                Color c = t.team == Team.Hostile ? Red : Cyan;
                if (t.airborne)
                {
                    Vector3 f3 = toMap * t.transform.forward; Vector2 f = new Vector2(f3.x, f3.z).normalized * 0.0035f, s = new Vector2(-f.y, f.x) * 0.7f;
                    Tri(p + f, p - f + s, p - f - s, c); Line(p, p + f * 2.6f, 0.0005f, c);
                }
                else { Tri(p + new Vector2(-.0025f, -.0025f), p + new Vector2(.0025f, -.0025f), p + new Vector2(.0025f, .0025f), c); Tri(p + new Vector2(-.0025f, -.0025f), p + new Vector2(.0025f, .0025f), p + new Vector2(-.0025f, .0025f), c); }
                if (t == locked) for (int i = 0; i < 12; i++) { float a = i * Mathf.PI / 6f, b = (i + 1) * Mathf.PI / 6f; Line(p + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 0.006f, p + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * 0.006f, 0.0005f, Green); }
            }
            foreach (var m in Missile.All) if (m != null && m.Live) { Vector2 p = Map(m.transform.position); if (Inside(p)) { Vector3 d = toMap * m.Velocity; Line(p, p - new Vector2(d.x, d.z).normalized * 0.005f, 0.0008f, Amber); } }
            if (combatHud != null && combatHud.Waypoint.HasValue)
            {
                Vector2 p = Map(combatHud.Waypoint.Value);
                p = new Vector2(Mathf.Clamp(p.x, -halfSize.x * .95f, halfSize.x * .95f), Mathf.Clamp(p.y, -halfSize.y * .95f, halfSize.y * .95f));
                Line(own, p, 0.0004f, Amber);
                Tri(p + new Vector2(0, .004f), p + new Vector2(.003f, 0), p + new Vector2(-.003f, 0), Amber); Tri(p + new Vector2(0, -.004f), p + new Vector2(-.003f, 0), p + new Vector2(.003f, 0), Amber);
            }
            Tri(own + new Vector2(0, .005f), own + new Vector2(.0035f, -.004f), own + new Vector2(-.0035f, -.004f), Green);
            if (caption != null) caption.text = $"TAC {rangeMetres / 1000f:0} KM   HDG {Mathf.RoundToInt(heading):000}   {(weapons != null ? weapons.Name(weapons.Selected) + " " + weapons.Rounds(weapons.Selected) : "")}";
        }

        bool Inside(Vector2 p) => Mathf.Abs(p.x) < halfSize.x && Mathf.Abs(p.y) < halfSize.y;

        void Line(Vector2 a, Vector2 b, float w, Color c)
        {
            // Liang-Barsky clip to the screen
            Vector2 d = b - a; float t0 = 0f, t1 = 1f;
            for (int e = 0; e < 4; e++)
            {
                float p = e == 0 ? -d.x : e == 1 ? d.x : e == 2 ? -d.y : d.y;
                float q = e == 0 ? a.x + halfSize.x : e == 1 ? halfSize.x - a.x : e == 2 ? a.y + halfSize.y : halfSize.y - a.y;
                if (Mathf.Abs(p) < 1e-9f) { if (q < 0f) return; continue; }
                float r = q / p;
                if (p < 0f) t0 = Mathf.Max(t0, r); else t1 = Mathf.Min(t1, r);
            }
            if (t0 >= t1) return;
            Vector2 A = a + d * t0, B = a + d * t1, n = new Vector2(-d.y, d.x).normalized * w; int i = v.Count;
            Add(A - n, c); Add(A + n, c); Add(B + n, c); Add(B - n, c);
            tri.Add(i); tri.Add(i + 1); tri.Add(i + 2); tri.Add(i); tri.Add(i + 2); tri.Add(i + 3);
        }

        void Tri(Vector2 a, Vector2 b, Vector2 c, Color k) { int i = v.Count; Add(a, k); Add(b, k); Add(c, k); tri.Add(i); tri.Add(i + 1); tri.Add(i + 2); }
        void Add(Vector2 p, Color c) { v.Add(new Vector3(p.x, p.y, 0f)); col.Add(c); }
    }
}
