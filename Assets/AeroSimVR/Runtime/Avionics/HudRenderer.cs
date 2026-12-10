using System.Collections.Generic;
using AeroSimVR.Flight;
using TMPro;
using UnityEngine;

namespace AeroSimVR.Avionics
{
    /// <summary>
    /// Original F-16-style head-up display drawn on the combiner plane (this transform: local XY = glass, +Z away from
    /// the pilot). World directions are projected from the seat eye through the glass, then every vertex and label is
    /// pushed out along its sight line to collimationDistance (40 m), so the symbology is seen at distance by both
    /// eyes and floats over the world (approximate collimation; drawn on top with an overlay shader).
    /// Line geometry is rebuilt every frame into one mesh (thin quads); text refreshes at textHz.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class HudRenderer : MonoBehaviour
    {
        public FlightModel flight;
        public AircraftSystems systems;
        [Tooltip("Eye used for projection (the XR camera). Falls back to Camera.main, then eyeFallback.")]
        public Transform eye;
        public Transform eyeFallback;
        [Tooltip("Project from eyeFallback (the seat's design eye) instead of the live head, so symbology does not move on the glass with head motion.")]
        public bool projectFromSeatEye = false;   // 2026-11-25b: with collimation the live head keeps symbology on the glass
        public Vector2 halfExtents = new(0.085f, 0.07f);
        [Tooltip("Collimation: symbology is laid out on the glass as seen from the seat eye, then pushed out along the " +
                 "same sight lines to this distance (m), so both eyes see it at distance, floating over the world like " +
                 "a real HUD. 0 draws on the glass plane.")]
        [Min(0)] public float collimationDistance = 40f;
        [Tooltip("Collimated HUD (2026-11-25d): the layout is projected from a design eye that follows the live head only " +
                 "slowly (this time constant, s), and every symbol is then placed along that fixed direction from the live " +
                 "head. Quick head motion leaves all symbology fixed at infinity (text no longer sweeps with the head); a " +
                 "lasting change of head position re-centres the layout on the glass.")]
        [Min(0)] public float designEyeFollowSeconds = 2f;
        [Min(0.0001f)] public float lineWidth = 0.0007f;
        [Range(1, 60)] public float textHz = 20f;
        public Color colour = new(0.35f, 1f, 0.45f, 1f);
        public TMP_Text speedText, altitudeText, headingText, infoText, configText, warningText;
        public TMP_Text[] ladderLabels = System.Array.Empty<TMP_Text>();
        public TMP_Text[] headingLabels = System.Array.Empty<TMP_Text>();

        public int LastSegmentCount { get; private set; }
        public Vector2 LastFlightPathMarker { get; private set; }
        public Vector2 LastBoresight { get; private set; }
        public bool Powered => systems == null || systems.HudPowered;

        Mesh mesh;
        readonly List<Vector3> verts = new(1024);
        readonly List<int> tris = new(1536);
        float nextText;
        int ladderUsed, headingUsed;
        TMP_Text[] fixedTexts;
        Vector3[] fixedGlassPos, fixedGlassScale;
        Vector3 eyeNow;          // live head: origin the collimated symbology is placed from
        Vector3 layoutEye;       // design eye: origin the symbology directions are laid out from
        Vector3 layoutEyeLocal;  // design eye in the aircraft frame (smoothed there, so the jet's own motion does not lag)
        bool hasLayoutEye;

        public Vector3 LayoutEye => layoutEye;

        void Awake() => EnsureMesh();

        Transform Frame => flight != null ? flight.transform : transform.root;

        Vector3 LayoutEyePosition(Vector3 live)
        {
            if (projectFromSeatEye && eyeFallback != null) return eyeFallback.position;
            var f = Frame;
            Vector3 local = f.InverseTransformPoint(live);
            if (!hasLayoutEye || !Application.isPlaying || designEyeFollowSeconds <= 0f || collimationDistance <= 0f)
                layoutEyeLocal = local;
            else
                layoutEyeLocal = Vector3.Lerp(layoutEyeLocal, local, 1f - Mathf.Exp(-Time.deltaTime / designEyeFollowSeconds));
            hasLayoutEye = true;
            return f.TransformPoint(layoutEyeLocal);
        }

        void EnsureMesh()
        {
            if (mesh != null) return;
            mesh = new Mesh { name = "HUD Symbology" };
            mesh.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        Vector3 EyePosition()
        {
            // The live head: collimated symbology is placed from here. Where it is laid out from is LayoutEyePosition
            // (the seat eye when projectFromSeatEye, else a slowly-following design eye).
            if (eye != null) return eye.position;
            if (Camera.main != null && Application.isPlaying) return Camera.main.transform.position;
            return eyeFallback != null ? eyeFallback.position : transform.position - transform.forward * 0.7f;
        }

        /// <summary>Projects a world direction from the eye onto the glass plane (local metres). False if behind.</summary>
        public bool Project(Vector3 eyePos, Vector3 dir, out Vector2 p)
        {
            Vector3 n = transform.forward;
            float denom = Vector3.Dot(dir, n);
            p = default;
            if (denom <= 1e-4f) return false;
            float t = Vector3.Dot(transform.position - eyePos, n) / denom;
            Vector3 local = transform.InverseTransformPoint(eyePos + dir * t);
            p = new Vector2(local.x, local.y);
            return true;
        }

        void LateUpdate() => Render();

        public void Render()
        {
            EnsureMesh();
            verts.Clear(); tris.Clear();
            bool on = Powered && flight != null;
            SetTextVisible(on);
            eyeNow = EyePosition();
            layoutEye = LayoutEyePosition(eyeNow);
            CacheFixedTexts();
            if (on) Draw(flight.State, layoutEye);
            if (collimationDistance > 0f)
            {
                for (int i = 0; i < verts.Count; i++) verts[i] = Far(verts[i], out _);
                for (int i = 0; i < fixedTexts.Length; i++)
                    if (fixedTexts[i] != null) PlaceFar(fixedTexts[i].transform, fixedGlassPos[i], fixedGlassScale[i]);
            }
            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            if (collimationDistance > 0f) mesh.RecalculateBounds();
            else mesh.bounds = new Bounds(Vector3.zero, new Vector3(halfExtents.x * 2.2f, halfExtents.y * 2.2f, 0.01f));
            LastSegmentCount = tris.Count / 6;
        }

        void Draw(AircraftState s, Vector3 e)
        {
            Transform ac = flight.transform;
            Vector3 up = Vector3.up;
            Vector3 hf = Vector3.ProjectOnPlane(ac.forward, up);
            if (hf.sqrMagnitude < 1e-6f) hf = Vector3.ProjectOnPlane(ac.up, up) * -1f;
            hf.Normalize();
            Vector3 rh = Vector3.Cross(up, hf);   // horizontal right

            // Boresight (gun cross) on the aircraft's forward axis.
            if (Project(e, ac.forward, out var bs))
            {
                LastBoresight = bs;
                Seg(bs + new Vector2(-0.006f, 0), bs + new Vector2(-0.002f, 0));
                Seg(bs + new Vector2(0.002f, 0), bs + new Vector2(0.006f, 0));
                Seg(bs + new Vector2(0, 0.002f), bs + new Vector2(0, 0.006f));
            }

            // Flight path marker on the velocity vector.
            Vector3 v = flight.Body != null ? flight.Body.linearVelocity : Vector3.zero;
            Vector3 fpmDir = v.sqrMagnitude > 25f ? v.normalized : ac.forward;
            if (Project(e, fpmDir, out var fpm))
            {
                fpm = Clamp(fpm, 0.9f);
                LastFlightPathMarker = fpm;
                Circle(fpm, 0.004f, 12);
                Seg(fpm + new Vector2(-0.011f, 0), fpm + new Vector2(-0.004f, 0));
                Seg(fpm + new Vector2(0.004f, 0), fpm + new Vector2(0.011f, 0));
                Seg(fpm + new Vector2(0, 0.004f), fpm + new Vector2(0, 0.008f));
            }

            // Horizon and pitch ladder (every 5°, ±40°), conformal to the eye.
            ladderUsed = 0;
            for (int deg = -40; deg <= 40; deg += 5)
            {
                float th = deg * Mathf.Deg2Rad;
                Vector3 c = Mathf.Cos(th) * hf + Mathf.Sin(th) * up;
                if (deg == 0)
                {
                    if (Project(e, c - rh * 0.6f, out var h0) && Project(e, c + rh * 0.6f, out var h1)) Seg(h0, h1, true);
                    continue;
                }
                float inner = Mathf.Tan(2.0f * Mathf.Deg2Rad), outer = Mathf.Tan(7f * Mathf.Deg2Rad);
                if (!Project(e, c, out var mid)) continue;
                if (Mathf.Abs(mid.y) > halfExtents.y * 1.3f || Mathf.Abs(mid.x) > halfExtents.x * 1.3f) continue;
                for (int side = -1; side <= 1; side += 2)
                {
                    if (!Project(e, c + rh * side * inner, out var a) || !Project(e, c + rh * side * outer, out var b)) continue;
                    if (deg > 0) Seg(a, b, true);
                    else { Seg(a, Vector2.Lerp(a, b, 0.4f), true); Seg(Vector2.Lerp(a, b, 0.6f), b, true); }
                    // end tick points toward the horizon
                    Vector2 tick = (deg > 0 ? -1f : 1f) * Perp(b - a) * 0.003f * side;
                    Seg(b, b + tick, true);
                    if (side == 1) Label(ref ladderUsed, ladderLabels, b + (b - a).normalized * 0.006f, Mathf.Abs(deg).ToString());
                }
            }
            for (int i = ladderUsed; i < ladderLabels.Length; i++) if (ladderLabels[i] != null) ladderLabels[i].enabled = false;

            // Heading tape (non-conformal), top of the glass.
            float yTop = halfExtents.y * 0.86f, perDeg = 0.0028f;
            headingUsed = 0;
            float hdg = s.headingDegrees;
            for (int k = -15; k <= 15; k++)
            {
                float mark = Mathf.Round(hdg / 5f) * 5f + k * 5f;
                float x = (mark - hdg) * perDeg;
                if (Mathf.Abs(x) > halfExtents.x * 0.55f) continue;
                bool major = Mathf.RoundToInt(mark) % 10 == 0;
                Seg(new Vector2(x, yTop), new Vector2(x, yTop - (major ? 0.004f : 0.002f)));
                if (major) Label(ref headingUsed, headingLabels, new Vector2(x, yTop + 0.004f), (((Mathf.RoundToInt(mark) % 360) + 360) % 360 / 10).ToString("00"));
            }
            for (int i = headingUsed; i < headingLabels.Length; i++) if (headingLabels[i] != null) headingLabels[i].enabled = false;
            Seg(new Vector2(0, yTop - 0.0065f), new Vector2(-0.0015f, yTop - 0.0085f));
            Seg(new Vector2(0, yTop - 0.0065f), new Vector2(0.0015f, yTop - 0.0085f));

            // Airspeed (left) and altitude (right) boxes.
            Box(new Vector2(-halfExtents.x * 0.78f, 0f), new Vector2(0.0125f, 0.0045f));
            Box(new Vector2(halfExtents.x * 0.78f, 0f), new Vector2(0.0145f, 0.0045f));

            if (Time.unscaledTime >= nextText || !Application.isPlaying)
            {
                nextText = Time.unscaledTime + 1f / textHz;
                SetText(speedText, Mathf.RoundToInt(s.airspeed * 1.94384f).ToString());
                SetText(altitudeText, Mathf.RoundToInt(s.altitude * 3.28084f).ToString());
                SetText(headingText, Mathf.RoundToInt(s.headingDegrees).ToString("000"));
                SetText(infoText, $"G {s.loadFactor:0.0}\nM {s.mach:0.00}\nα {s.angleOfAttack:0}");
                string gear = systems == null ? "" :
                              systems.GearPosition > 0f && systems.GearPosition < 1f ? "GEAR TRANS" :
                              systems.GearDownAndLocked ? (s.onGround ? "GEAR" : "GEAR DN") : "";
                string flaps = s.flaps < 0.25f ? "" : s.flaps < 0.75f ? "FLAP 1/2" : "FLAP FULL";
                string brk = systems != null && systems.Get(SwitchFunction.ParkingBrake) == 1 ? "BRAKE" : "";
                string nws = systems != null && systems.Get(SwitchFunction.NoseWheelSteering) == 1 && s.onGround ? "NWS" : "";
                string wing = systems != null && systems.WingsFolded ? "WING FOLD" : "";
                SetText(configText, string.Join("\n", System.Array.FindAll(new[] { gear, flaps, brk, nws, wing }, x => x.Length > 0)));
                string warn = s.stallWarning ? "STALL" : s.loadFactor > (flight.config != null ? flight.config.positiveGLimit : 7.5f) ? "OVER G" :
                              s.afterburner ? "AB" : "";
                SetText(warningText, warn);
            }
        }

        /// <summary>Glass-plane local point → the direction it has from the design eye, placed collimationDistance from the
        /// live head. Head translation therefore does not move any symbol against the outside world (true collimation).</summary>
        public Vector3 Far(Vector3 glassLocal, out float scale)
        {
            Vector3 w = transform.TransformPoint(glassLocal);
            Vector3 d = w - layoutEye;
            float len = Mathf.Max(d.magnitude, 1e-3f);
            scale = collimationDistance / len;
            return transform.InverseTransformPoint(eyeNow + d / len * collimationDistance);
        }

        void PlaceFar(Transform t, Vector3 glassLocal, Vector3 glassScale)
        {
            t.localPosition = Far(glassLocal, out float k);
            t.localScale = glassScale * k;
        }

        /// <summary>Remembers where the fixed texts sit on the glass (as authored) so they can be pushed out each frame.</summary>
        void CacheFixedTexts()
        {
            if (fixedTexts != null) return;
            fixedTexts = new[] { speedText, altitudeText, headingText, infoText, configText, warningText };
            fixedGlassPos = new Vector3[fixedTexts.Length]; fixedGlassScale = new Vector3[fixedTexts.Length];
            for (int i = 0; i < fixedTexts.Length; i++)
                if (fixedTexts[i] != null) { fixedGlassPos[i] = fixedTexts[i].transform.localPosition; fixedGlassScale[i] = fixedTexts[i].transform.localScale; }
        }

        static Vector2 Perp(Vector2 d) { d.Normalize(); return new Vector2(-d.y, d.x); }

        Vector2 Clamp(Vector2 p, float f) =>
            new(Mathf.Clamp(p.x, -halfExtents.x * f, halfExtents.x * f), Mathf.Clamp(p.y, -halfExtents.y * f, halfExtents.y * f));

        void Label(ref int used, TMP_Text[] pool, Vector2 pos, string text)
        {
            if (used >= pool.Length || pool[used] == null) return;
            if (Mathf.Abs(pos.x) > halfExtents.x || Mathf.Abs(pos.y) > halfExtents.y) return;
            var l = pool[used++];
            l.enabled = true;
            var glassPos = new Vector3(pos.x, pos.y, -0.0005f);
            if (collimationDistance > 0f) { l.rectTransform.localPosition = Far(glassPos, out float k); l.rectTransform.localScale = Vector3.one * k; }
            else l.rectTransform.localPosition = glassPos;
            if (l.text != text) l.text = text;
        }

        void SetText(TMP_Text t, string value) { if (t != null && t.text != value) t.text = value; }

        void SetTextVisible(bool on)
        {
            foreach (var t in new[] { speedText, altitudeText, headingText, infoText, configText, warningText })
                if (t != null && t.enabled != on) t.enabled = on;
            if (!on)
            {
                foreach (var t in ladderLabels) if (t != null) t.enabled = false;
                foreach (var t in headingLabels) if (t != null) t.enabled = false;
            }
        }

        void Box(Vector2 c, Vector2 h)
        {
            Seg(c + new Vector2(-h.x, -h.y), c + new Vector2(h.x, -h.y));
            Seg(c + new Vector2(h.x, -h.y), c + new Vector2(h.x, h.y));
            Seg(c + new Vector2(h.x, h.y), c + new Vector2(-h.x, h.y));
            Seg(c + new Vector2(-h.x, h.y), c + new Vector2(-h.x, -h.y));
        }

        void Circle(Vector2 c, float r, int n)
        {
            for (int i = 0; i < n; i++)
            {
                float a0 = i * Mathf.PI * 2f / n, a1 = (i + 1) * Mathf.PI * 2f / n;
                Seg(c + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * r, c + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * r);
            }
        }

        /// <summary>Adds a thin quad, clipped to the glass rectangle (Liang–Barsky).</summary>
        void Seg(Vector2 a, Vector2 b, bool clip = true)
        {
            if (clip && !ClipToRect(ref a, ref b)) return;
            Vector2 d = b - a;
            if (d.sqrMagnitude < 1e-10f) return;
            Vector2 n = new Vector2(-d.y, d.x).normalized * (lineWidth * 0.5f);
            int i = verts.Count;
            const float z = -0.0004f;
            verts.Add(new Vector3(a.x - n.x, a.y - n.y, z));
            verts.Add(new Vector3(a.x + n.x, a.y + n.y, z));
            verts.Add(new Vector3(b.x + n.x, b.y + n.y, z));
            verts.Add(new Vector3(b.x - n.x, b.y - n.y, z));
            tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
            tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
        }

        bool ClipToRect(ref Vector2 a, ref Vector2 b)
        {
            float t0 = 0f, t1 = 1f;
            Vector2 d = b - a;
            float[] p = { -d.x, d.x, -d.y, d.y };
            float[] q = { a.x + halfExtents.x, halfExtents.x - a.x, a.y + halfExtents.y, halfExtents.y - a.y };
            for (int i = 0; i < 4; i++)
            {
                if (Mathf.Approximately(p[i], 0f)) { if (q[i] < 0f) return false; continue; }
                float r = q[i] / p[i];
                if (p[i] < 0f) { if (r > t1) return false; if (r > t0) t0 = r; }
                else { if (r < t0) return false; if (r < t1) t1 = r; }
            }
            Vector2 a0 = a;
            a = a0 + d * t0; b = a0 + d * t1;
            return true;
        }
    }
}
