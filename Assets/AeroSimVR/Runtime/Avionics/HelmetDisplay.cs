using System.Collections.Generic;
using AeroSimVR.Flight;
using AeroSimVR.XR;
using TMPro;
using UnityEngine;

namespace AeroSimVR.Avionics
{
    /// <summary>
    /// The pilot's helmet display (2026-12-25), our own symbology: it is not tied to the glass of the HUD, so the flight path and
    /// the horizon stay in view wherever the pilot looks. They lie on their true direction from the head; a small block with
    /// speed, height, heading and G goes with the head and gives way when the pilot looks through the HUD or down at the panel.
    /// Lines are one mesh, drawn 40 m away over everything. Needs the battery.
    /// </summary>
    [DefaultExecutionOrder(150)]       // after the HUD (its glass and power are asked here)
    public sealed class HelmetDisplay : MonoBehaviour
    {
        const string Key = "AeroSim.HelmetDisplay";
        /// <summary>The pilot's choice, kept between flights.</summary>
        public static bool Shown { get => PlayerPrefs.GetInt(Key, 1) == 1; set => PlayerPrefs.SetInt(Key, value ? 1 : 0); }

        public FlightModel flight; public AircraftSystems systems; public HudRenderer hud;
        public Material lineMaterial, textMaterial;
        [Tooltip("Metres from the head to the symbols.")] [Min(5)] public float distance = 40f;
        [Tooltip("Line width, degrees.")] [Range(0.03f, 0.3f)] public float lineDegrees = 0.11f;

        static readonly Color Own = new(0.40f, 1f, 0.52f, 0.95f), Alarm = new(1f, 0.16f, 0.12f, 1f), Faint = new(0.40f, 1f, 0.52f, 0.40f);

        Transform view; Mesh mesh; MeshRenderer lines;
        readonly List<Vector3> verts = new(1024); readonly List<Color> colours = new(1024); readonly List<int> tris = new(1536);
        readonly List<TextMeshPro> pool = new(); int used; float nextText; bool freshText;
        Vector3 eye, right, up, forward;
        float width;

        /// <summary>Drawn in the last frame (tests and tools).</summary>
        public bool Active { get; private set; }
        public int LabelsUsed => used;
        public int LineCount => tris.Count / 6;

        public Transform Head => hud != null && hud.eye != null ? hud.eye : Camera.main != null ? Camera.main.transform : null;
        public bool Ready => Shown && !OutsideView.Active && (systems == null || systems.BatteryOn) && Head != null;

        void OnDisable() { if (view != null) view.gameObject.SetActive(false); Active = false; }
        void OnDestroy() { if (view != null) Dispose(view.gameObject); if (mesh != null) Dispose(mesh); }
        static void Dispose(Object o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        void LateUpdate() => Render();

        /// <summary>Builds the picture for the present head pose. Public for tests and captures.</summary>
        public void Render()
        {
            Active = Ready && flight != null;
            if (view == null) { if (!Active) return; Build(); }
            if (view.gameObject.activeSelf != Active) view.gameObject.SetActive(Active);
            verts.Clear(); colours.Clear(); tris.Clear(); used = 0;
            if (!Active) return;
            Transform head = Head; eye = head.position; right = head.right; up = head.up; forward = head.forward;
            view.SetPositionAndRotation(eye, Quaternion.identity);
            width = Mathf.Tan(lineDegrees * Mathf.Deg2Rad) * distance;
            freshText = !Application.isPlaying || Time.unscaledTime >= nextText; if (freshText) nextText = Time.unscaledTime + 0.1f;

            bool powered = hud != null && hud.Powered, throughHud = powered && hud.ThroughWindow(eye, eye + forward * distance);
            bool lookingDown = Vector3.Dot(forward, flight.transform.up) < -0.26f;      // about 15 degrees below the nose: reading the panel
            World(powered);
            if (!throughHud && !lookingDown) HeadBlock();
            for (int i = used; i < pool.Count; i++) if (pool[i].enabled) pool[i].enabled = false;
            mesh.Clear(); mesh.SetVertices(verts); mesh.SetColors(colours); mesh.SetTriangles(tris, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * distance * 2.2f);
        }

        void Build()
        {
            view = new GameObject("Helmet Symbols").transform; view.SetParent(transform, false);
            mesh = new Mesh { name = "Helmet Symbols" }; mesh.MarkDynamic();
            view.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            lines = view.gameObject.AddComponent<MeshRenderer>(); lines.sharedMaterial = lineMaterial;
            lines.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lines.receiveShadows = false; lines.sortingOrder = 20;
        }

        // ------------------------------------------------------------------ what it shows
        void World(bool hudPowered)
        {
            bool Free(Vector3 d) => !(hudPowered && hud.ThroughWindow(eye, eye + d * distance));
            Vector3 v = flight.Body != null ? flight.Body.linearVelocity : Vector3.zero;
            if (v.magnitude > 30f)
            {
                Vector3 d = v.normalized;
                if (Vector3.Dot(d, forward) > 0.3f && Free(d))
                {
                    Ring(d, 0.45f, 14, Own); Line(Offset(d, -1.3f, 0f), Offset(d, -0.45f, 0f), Own); Line(Offset(d, 0.45f, 0f), Offset(d, 1.3f, 0f), Own); Line(Offset(d, 0f, 0.45f), Offset(d, 0f, 0.95f), Own);
                }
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
                if (h % 90 == 0) Write(Level(az) * distance + Vector3.up * (distance * 0.016f), h == 0 ? "N" : h == 90 ? "E" : h == 180 ? "S" : "W", Faint, 0.7f);
            }
        }

        static Vector3 Level(float azimuth) { float a = azimuth * Mathf.Deg2Rad; return new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)); }

        void HeadBlock()
        {
            var s = flight.State; Vector3 d = forward;
            Line(Offset(d, -0.75f, 0f), Offset(d, -0.25f, 0f), Own); Line(Offset(d, 0.25f, 0f), Offset(d, 0.75f, 0f), Own); Line(Offset(d, 0f, 0.25f), Offset(d, 0f, 0.75f), Own); Line(Offset(d, 0f, -0.25f), Offset(d, 0f, -0.75f), Own);
            Frame(d, -12f, 0f, 1.9f, 0.75f); Frame(d, 12f, 0f, 2.3f, 0.75f);
            Write(Offset(d, -12f, 0f), Number(Mathf.RoundToInt(s.airspeed * 1.94384f)), Own, 1.25f); Write(Offset(d, 12f, 0f), Number(Mathf.RoundToInt(s.altitude * 3.28084f / 10f) * 10), Own, 1.25f);
            Write(Offset(d, -12f, -1.7f), freshText ? $"{s.loadFactor:0.0} G" : null, Own, 0.95f);
            Write(Offset(d, 0f, 9f), freshText ? $"{Mathf.Repeat(Mathf.RoundToInt(s.headingDegrees), 360):000}" : null, Own, 0.95f);
            string warn = s.stallWarning ? "STALL" : "";
            if (warn.Length > 0) Write(Offset(d, 0f, 6.6f), warn, Alarm, 1.15f);
        }

        // ------------------------------------------------------------------ drawing: directions are seen from the head
        static readonly Dictionary<int, string> numbers = new();
        static string Number(int n) { if (!numbers.TryGetValue(n, out var s)) { if (numbers.Count > 4000) numbers.Clear(); numbers[n] = s = n.ToString(); } return s; }
        /// <summary>Point beside a direction, in degrees along the head's axes, on the symbol sphere.</summary>
        Vector3 Offset(Vector3 d, float x, float y)
        {
            Vector3 r = Vector3.Cross(up, d); if (r.sqrMagnitude < 1e-4f) r = right; r.Normalize(); Vector3 u = Vector3.Cross(d, r);
            return (d + r * Mathf.Tan(x * Mathf.Deg2Rad) + u * Mathf.Tan(y * Mathf.Deg2Rad)).normalized * distance;
        }

        void Line(Vector3 a, Vector3 b, Color c)
        {
            Vector3 n = Vector3.Cross(b - a, a + b); if (n.sqrMagnitude < 1e-8f) return;
            n = n.normalized * (width * 0.5f); int i = verts.Count;
            verts.Add(a - n); verts.Add(a + n); verts.Add(b + n); verts.Add(b - n);
            for (int k = 0; k < 4; k++) colours.Add(c);
            tris.Add(i); tris.Add(i + 1); tris.Add(i + 2); tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
        }

        void Frame(Vector3 d, float x, float y, float w, float h) { Vector3 a = Offset(d, x - w, y - h), b = Offset(d, x + w, y - h), e = Offset(d, x + w, y + h), f = Offset(d, x - w, y + h); Line(a, b, Own); Line(b, e, Own); Line(e, f, Own); Line(f, a, Own); }
        void Ring(Vector3 d, float r, int n, Color c) => Arc(d, r, 1f, c, n);
        void Arc(Vector3 d, float r, float part, Color c, int n = 28)
        {
            int m = Mathf.Max(1, Mathf.RoundToInt(n * Mathf.Clamp01(part))); Vector3 last = Offset(d, 0f, r);
            for (int i = 1; i <= m; i++) { float a = i * Mathf.PI * 2f / n; Vector3 p = Offset(d, Mathf.Sin(a) * r, Mathf.Cos(a) * r); Line(last, p, c); last = p; }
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
        }
    }
}
