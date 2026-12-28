using System.Collections.Generic;
using System.Linq;
using AeroSimVR.Flight;
using TMPro;
using UnityEngine;

namespace AeroSimVR.Avionics
{
    /// <summary>Something that draws extra HUD symbols (weapons, waypoints) through the HUD's own clipping and collimation.</summary>
    public interface IHudSymbology { void DrawHud(HudRenderer hud, Vector3 eye); }

    /// <summary>
    /// Original F-16-style head-up display drawn on the combiner plane (this transform: local XY = glass, +Z away from
    /// the pilot). World directions are projected from the seat eye through the glass, then every vertex and label is
    /// pushed out along its sight line to collimationDistance (40 m), so the symbology is seen at distance by both
    /// eyes and floats over the world (approximate collimation; drawn on top with an overlay shader).
    /// Since 2026-12-10 the symbology is confined to the combiner glass (windowHalfExtents): the overlay shader discards
    /// every fragment whose sight line from the rendering eye misses the glass. Since 2026-12-27 the text has a shader of its
    /// own that does the same (AeroSim/HudText), so numbers slide out behind the frame like the lines instead of switching off
    /// whole. Leaning sideways crops the display at the frame, as with a real HUD.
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
        [Tooltip("Lay the symbology out from eyeFallback (the seat's design eye, fixed in the aircraft) instead of a design " +
                 "eye that follows the head. With collimation every symbol then keeps a fixed direction in the aircraft " +
                 "frame, like a real HUD: moving the head never moves the boxes, tapes or text against the outside world.")]
        public bool projectFromSeatEye = true;    // 2026-12-10b (user: the HUD text "moves left right, forward back" with the head)
        [Tooltip("Half size (m) of the area the glass-fixed symbology (tape, boxes, text) is laid out in. Keep it inside windowHalfExtents.")]
        public Vector2 halfExtents = new(0.085f, 0.07f);
        [Tooltip("Half size (m) of the combiner glass (this transform's local XY). The symbology is only visible through " +
                 "this window: lines and text are cut per eye by their shaders. Zero turns the window off.")]
        public Vector2 windowHalfExtents = Vector2.zero;
        [Tooltip("Height of the heading tape as a fraction of halfExtents.y. Raise it when the boresight sits high on the glass.")]
        [Range(0.5f, 1.05f)] public float headingTapeHeight = 0.86f;
        [Tooltip("Optional: frame of the real glass (forward = away from the pilot) when it leans too far to lay the symbols out on. Empty = this transform.")]
        public Transform windowFrame;
        [Tooltip("Optional: right half of the glass outline in windowFrame's XY, from the foot up to the top centre (convex, at most 16 points). Empty = rectangle.")]
        public Vector2[] windowOutline = System.Array.Empty<Vector2>();
        [Tooltip("Collimation: symbology is laid out on the glass as seen from the seat eye, then pushed out along the " +
                 "same sight lines to this distance (m), so both eyes see it at distance, floating over the world like " +
                 "a real HUD. 0 draws on the glass plane.")]
        [Min(0)] public float collimationDistance = 40f;
        [Tooltip("Only when projectFromSeatEye is off: the layout is projected from a design eye that follows the live head " +
                 "with this time constant (s). A lasting change of head position then slides the layout after the head, " +
                 "which the user found wrong (2026-12-10b); the seat eye is the default.")]
        [Min(0)] public float designEyeFollowSeconds = 2f;
        [Min(0.0001f)] public float lineWidth = 0.0007f;
        [Tooltip("Size of the symbols (not of the layout): 1 = the size made for the first, 25 cm wide glass.")] [Range(0.5f, 2f)] public float symbolScale = 1f;
        [Tooltip("Extra size of the text against the symbols (set with the font sizes by the import); boxes and label offsets follow it.")] [Range(0.5f, 2.5f)] public float textScale = 1f;
        [Range(1, 60)] public float textHz = 20f;
        public Color colour = new(0.35f, 1f, 0.45f, 1f);
        public TMP_Text speedText, altitudeText, headingText, infoText, configText, warningText;
        public TMP_Text[] ladderLabels = System.Array.Empty<TMP_Text>();
        public TMP_Text[] headingLabels = System.Array.Empty<TMP_Text>();

        [Tooltip("Optional: weapon status (bottom centre) and mission cue (above it), written by CombatHud.")]
        public TMP_Text weaponText, cueText;
        /// <summary>Extra symbology drawn after the flight symbols (weapons, waypoints).</summary>
        readonly List<IHudSymbology> symbology = new();
        public void AddSymbology(IHudSymbology s) { if (s != null && !symbology.Contains(s)) symbology.Add(s); }
        /// <summary>Warning that outranks the flight warnings (missile inbound); empty = none.</summary>
        public string PriorityWarning { get; set; } = "";
        public void Write(TMP_Text t, string value) => SetText(t, value);

        public int LastSegmentCount { get; private set; }
        public Vector2 LastFlightPathMarker { get; private set; }
        public Vector2 LastBoresight { get; private set; }
        public bool Powered => systems == null || systems.HudPowered;
        bool Seen => Powered && !XR.OutsideView.Active;      // collimated symbols would hang in the air ahead of the jet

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
        AircraftDamage damage;

        public Vector3 LayoutEye => layoutEye;
        public bool WindowActive => windowHalfExtents.x > 0f && windowHalfExtents.y > 0f && collimationDistance > 0f;

        static readonly int WinCentreId = Shader.PropertyToID("_AeroHudWinCentre");
        static readonly int WinRightId = Shader.PropertyToID("_AeroHudWinRight");
        static readonly int WinUpId = Shader.PropertyToID("_AeroHudWinUp");
        static readonly int WinEdgeId = Shader.PropertyToID("_AeroHudWinEdge"), WinEdgesId = Shader.PropertyToID("_AeroHudWinEdges");
        readonly Vector4[] edges = new Vector4[16]; bool edgesReady;
        Transform Glass => windowFrame != null ? windowFrame : transform;
        bool HasOutline => windowOutline != null && windowOutline.Length > 1;

        /// <summary>Outline as half planes: normal in (|x|, y) and distance; unused slots repeat the foot.</summary>
        Vector4[] Edges()
        {
            if (edgesReady) return edges;
            edgesReady = true;
            for (int i = 0; i < edges.Length; i++) edges[i] = new Vector4(0f, -1f, -windowOutline[0].y, 0f);
            for (int i = 0; i + 1 < windowOutline.Length && i + 1 < edges.Length; i++)
            {
                Vector2 d = windowOutline[i + 1] - windowOutline[i], n = new Vector2(d.y, -d.x).normalized;
                edges[i + 1] = new Vector4(n.x, n.y, Vector2.Dot(n, windowOutline[i]), 0f);
            }
            return edges;
        }

        void Awake() => EnsureMesh();

        void OnDisable() => Shader.SetGlobalVector(WinCentreId, Vector4.zero);

        /// <summary>Publishes the glass rectangle to the overlay shader, which clips every fragment to it per eye.</summary>
        void PublishWindow()
        {
            if (!WindowActive) { Shader.SetGlobalVector(WinCentreId, Vector4.zero); return; }
            Vector3 c = Glass.position, r = Glass.right, u = Glass.up;
            Shader.SetGlobalVector(WinCentreId, new Vector4(c.x, c.y, c.z, 1f));
            Shader.SetGlobalVector(WinRightId, new Vector4(r.x, r.y, r.z, windowHalfExtents.x));
            Shader.SetGlobalVector(WinUpId, new Vector4(u.x, u.y, u.z, windowHalfExtents.y));
            Shader.SetGlobalFloat(WinEdgesId, HasOutline ? 1f : 0f);
            if (HasOutline) Shader.SetGlobalVectorArray(WinEdgeId, Edges());
        }

        /// <summary>True if the line of sight from eyePos to worldPoint passes through the glass window.</summary>
        public bool ThroughWindow(Vector3 eyePos, Vector3 worldPoint)
        {
            if (!WindowActive) return true;
            Vector3 n = Glass.forward, d = worldPoint - eyePos;
            float denom = Vector3.Dot(d, n);
            if (Mathf.Abs(denom) < 1e-6f) return false;
            float t = Vector3.Dot(Glass.position - eyePos, n) / denom;
            if (t <= 0f || t >= 1f) return false;
            Vector3 l = Glass.InverseTransformPoint(eyePos + d * t);
            if (HasOutline)
            {
                foreach (var e in Edges()) if (e.x * Mathf.Abs(l.x) + e.y * l.y > e.z) return false;
                return true;
            }
            return Mathf.Abs(l.x) <= windowHalfExtents.x && Mathf.Abs(l.y) <= windowHalfExtents.y;
        }

        /// <summary>True if every corner of the label's text, seen from the head centre, lies inside the glass window.
        /// Only a question: the text shader cuts what lies outside.</summary>
        public bool InsideWindow(TMP_Text t)
        {
            if (t == null || !WindowActive) return true;
            // textBounds is only valid once the text has been generated while enabled (a never-shown label reports
            // ±4.3e9); fall back to the label's layout box, which holds the text.
            Bounds b = t.textBounds;
            Vector3 s = b.size;
            if (!(s.x >= 0f && s.y >= 0f && s.x < 1e3f && s.y < 1e3f) || float.IsNaN(b.center.x) || Mathf.Abs(b.center.x) > 1e3f)
            {
                Rect r = t.rectTransform.rect;
                b = new Bounds(r.center, new Vector3(r.width, r.height, 0f));
            }
            Vector3 ext = b.extents;
            for (int k = 0; k < 4; k++)
            {
                Vector3 corner = t.transform.TransformPoint(b.center + new Vector3((k & 1) == 0 ? -ext.x : ext.x, (k & 2) == 0 ? -ext.y : ext.y, 0f));
                if (!ThroughWindow(eyeNow, corner)) return false;
            }
            return true;
        }

        static void Show(TMP_Text t, bool on) { if (t != null && t.enabled != on) t.enabled = on; }

        Transform Frame => flight != null ? flight.transform : transform.root;

        Vector3 LayoutEyePosition(Vector3 live)
        {
            if (projectFromSeatEye && eyeFallback != null) return SeatEye(live);
            var f = Frame;
            Vector3 local = f.InverseTransformPoint(live);
            if (!hasLayoutEye || !Application.isPlaying || designEyeFollowSeconds <= 0f || collimationDistance <= 0f)
                layoutEyeLocal = local;
            else
                layoutEyeLocal = Vector3.Lerp(layoutEyeLocal, local, 1f - Mathf.Exp(-Time.deltaTime / designEyeFollowSeconds));
            hasLayoutEye = true;
            return f.TransformPoint(layoutEyeLocal);
        }

        Vector3 settled, resting, lastHead; bool gliding;
        /// <summary>How far the layout has moved from the seat's reference point to where the pilot really sits (aircraft axes, metres).</summary>
        public Vector3 Settled => settled;

        /// <summary>
        /// The seat's eye point, corrected for how this pilot sits (2026-12-27; user: "misaligned a bit"). The calibration on
        /// boarding catches one instant; whoever sits down or leans back afterwards sees the numbers beside the middle of the
        /// glass. Only a head that rests somewhere else for a few seconds moves the layout, slowly, so that nothing follows a glance.
        /// </summary>
        Vector3 SeatEye(Vector3 live)
        {
            var f = Frame; Vector3 seat = f.InverseTransformPoint(eyeFallback.position);
            if (Application.isPlaying && MaySettle) Settle(f.InverseTransformPoint(live) - seat, Time.deltaTime);
            return f.TransformPoint(seat + settled);
        }

        /// <summary>
        /// Only while parked or taxiing, or in the first seconds after sitting down or centring the view (2026-12-28; user: "the hud
        /// symbology moving"). In flight the layout stands still in the aircraft, as in a real HUD.
        /// </summary>
        public bool MaySettle => Time.time < settleUntil || flight != null && flight.State.onGround && flight.State.groundSpeed < 20f;
        float settleUntil;

        /// <summary>The helmet display is on and takes over what leaves the glass.</summary>
        public bool VisorOn { get; set; }

        /// <summary>The view was centred: the head is at the seat's eye point now.</summary>
        public void Centred() { settled = resting = lastHead = Vector3.zero; gliding = false; settleUntil = Time.time + 8f; }

        void OnEnable() => settleUntil = Time.time + 8f;

        /// <summary>Public so edit-mode tests can run it.</summary>
        public void Settle(Vector3 head, float dt)
        {
            if (dt <= 0f || head.magnitude > 0.16f) { gliding = false; return; }          // looking around the canopy, or no head pose yet
            float speed = (head - lastHead).magnitude / dt; lastHead = head;
            resting = Vector3.Lerp(resting, head, 1f - Mathf.Exp(-dt / 2.5f));
            bool still = speed < 0.05f && (head - resting).magnitude < 0.015f;
            if (!still) return;
            float off = (resting - settled).magnitude;
            if (off > 0.012f) gliding = true; else if (off < 0.002f && (head - resting).magnitude < 0.003f) gliding = false;   // the average has caught up too
            if (gliding) settled = Vector3.MoveTowards(settled, resting, 0.012f * dt);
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
            bool on = Seen && flight != null;
            if (!on) SetTextVisible(false);
            eyeNow = EyePosition();
            layoutEye = LayoutEyePosition(eyeNow);
            PublishWindow();
            CacheFixedTexts();
            if (on)
            {
                Draw(flight.State, layoutEye);
                foreach (var s in symbology) if (s != null) s.DrawHud(this, layoutEye);
            }
            if (collimationDistance > 0f)
            {
                for (int i = 0; i < verts.Count; i++) verts[i] = Far(verts[i], out _);
                for (int i = 0; i < fixedTexts.Length; i++)
                    if (fixedTexts[i] != null) PlaceFar(fixedTexts[i].transform, fixedGlassPos[i], fixedGlassScale[i]);
            }
            if (on) foreach (var t in fixedTexts) Show(t, true);        // the shader cuts them at the edge of the glass
            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            if (collimationDistance > 0f) mesh.RecalculateBounds();
            else mesh.bounds = new Bounds(Vector3.zero, new Vector3(halfExtents.x * 2.2f, halfExtents.y * 2.2f, 0.01f));
            LastSegmentCount = tris.Count / 6;
        }

        void Draw(AircraftState s, Vector3 e)
        {
            Transform ac = flight.transform; float k1 = symbolScale;
            Vector3 up = Vector3.up;
            Vector3 hf = Vector3.ProjectOnPlane(ac.forward, up);
            if (hf.sqrMagnitude < 1e-6f) hf = Vector3.ProjectOnPlane(ac.up, up) * -1f;
            hf.Normalize();
            Vector3 rh = Vector3.Cross(up, hf);   // horizontal right

            // Boresight (gun cross) on the aircraft's forward axis.
            if (Project(e, ac.forward, out var bs))
            {
                LastBoresight = bs;
                Seg(bs + new Vector2(-0.006f, 0) * k1, bs + new Vector2(-0.002f, 0) * k1);
                Seg(bs + new Vector2(0.002f, 0) * k1, bs + new Vector2(0.006f, 0) * k1);
                Seg(bs + new Vector2(0, 0.002f) * k1, bs + new Vector2(0, 0.006f) * k1);
            }

            // Flight path marker on the velocity vector.
            Vector3 v = flight.ShownVelocity;
            Vector3 fpmDir = v.sqrMagnitude > 25f ? v.normalized : ac.forward;
            if (Project(e, fpmDir, out var fpm))
            {
                if (!VisorOn) fpm = Clamp(fpm, 0.9f);       // the visor shows it beyond the glass: held at the edge there would be two
                LastFlightPathMarker = fpm;
                Circle(fpm, 0.004f * k1, 14);
                Seg(fpm + new Vector2(-0.011f, 0) * k1, fpm + new Vector2(-0.004f, 0) * k1);
                Seg(fpm + new Vector2(0.004f, 0) * k1, fpm + new Vector2(0.011f, 0) * k1);
                Seg(fpm + new Vector2(0, 0.004f) * k1, fpm + new Vector2(0, 0.008f) * k1);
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
                if (Mathf.Abs(mid.y) > Reach.y || Mathf.Abs(mid.x) > Reach.x) continue;
                for (int side = -1; side <= 1; side += 2)
                {
                    if (!Project(e, c + rh * side * inner, out var a) || !Project(e, c + rh * side * outer, out var b)) continue;
                    if (deg > 0) Seg(a, b, true);
                    else { Seg(a, Vector2.Lerp(a, b, 0.4f), true); Seg(Vector2.Lerp(a, b, 0.6f), b, true); }
                    // end tick points toward the horizon
                    Vector2 tick = (deg > 0 ? -1f : 1f) * Perp(b - a) * 0.003f * k1 * side;
                    Seg(b, b + tick, true);
                    if (side == 1) Label(ref ladderUsed, ladderLabels, b + (b - a).normalized * 0.0085f * k1 * textScale, Numbers[Mathf.Min(Mathf.Abs(deg), Numbers.Length - 1)]);
                }
            }
            for (int i = ladderUsed; i < ladderLabels.Length; i++) if (ladderLabels[i] != null) ladderLabels[i].enabled = false;

            // Heading tape (non-conformal), top of the glass.
            float yTop = halfExtents.y * headingTapeHeight, perDeg = 0.0028f * k1;
            headingUsed = 0;
            float hdg = s.headingDegrees;
            for (int k = -15; k <= 15; k++)
            {
                float mark = Mathf.Round(hdg / 5f) * 5f + k * 5f;
                float x = (mark - hdg) * perDeg;
                if (Mathf.Abs(x) > halfExtents.x * 0.55f) continue;
                bool major = Mathf.RoundToInt(mark) % 10 == 0;
                Seg(new Vector2(x, yTop), new Vector2(x, yTop - (major ? 0.004f : 0.002f) * k1));
                if (major) Label(ref headingUsed, headingLabels, new Vector2(x, yTop + 0.004f * k1 * textScale), HeadingMarks[((Mathf.RoundToInt(mark) % 360) + 360) % 360 / 10]);
            }
            for (int i = headingUsed; i < headingLabels.Length; i++) if (headingLabels[i] != null) headingLabels[i].enabled = false;
            Seg(new Vector2(0, yTop - 0.0065f * k1), new Vector2(-0.0015f * k1, yTop - 0.0085f * k1));
            Seg(new Vector2(0, yTop - 0.0065f * k1), new Vector2(0.0015f * k1, yTop - 0.0085f * k1));

            // Airspeed (left) and altitude (right) boxes.
            float wide = k1 * Mathf.Lerp(1f, textScale, 0.5f), high = k1 * Mathf.Lerp(1f, textScale, 0.8f);     // the first boxes had room to spare
            Box(BoxCentre(speedText, -1f), new Vector2(0.0125f * wide, 0.0045f * high));
            Box(BoxCentre(altitudeText, 1f), new Vector2(0.0145f * wide, 0.0045f * high));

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
                string sb = s.speedBrake > 0.02f ? (s.speedBrake < 0.98f ? "SB TRANS" : "SPD BRK") : "";
                SetText(configText, string.Join("\n", System.Array.FindAll(new[] { gear, flaps, sb, brk, nws, wing, flight.PostStall ? "HI ALPHA" : "" }, x => x.Length > 0)));
                if (damage == null) damage = flight.GetComponent<AircraftDamage>();
                string warn = !string.IsNullOrEmpty(PriorityWarning) ? PriorityWarning : damage != null && damage.Notice.Length > 0 ? damage.Notice : s.stallWarning ? "STALL" : s.loadFactor > (flight.config != null ? flight.config.positiveGLimit : 7.5f) ? "OVER G" :
                              damage != null && damage.AnyDamage ? "DAMAGE" : s.afterburner ? "AB" : "";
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
            fixedTexts = new[] { speedText, altitudeText, headingText, infoText, configText, warningText, weaponText, cueText };
            fixedGlassPos = new Vector3[fixedTexts.Length]; fixedGlassScale = new Vector3[fixedTexts.Length];
            for (int i = 0; i < fixedTexts.Length; i++)
                if (fixedTexts[i] != null) { fixedGlassPos[i] = fixedTexts[i].transform.localPosition; fixedGlassScale[i] = fixedTexts[i].transform.localScale; }
        }

        /// <summary>Where a boxed number stands on the glass (as authored, before it is pushed out to the collimation distance).</summary>
        Vector2 BoxCentre(TMP_Text t, float side)
        {
            if (t != null && fixedTexts != null) for (int i = 0; i < fixedTexts.Length; i++) if (fixedTexts[i] == t) return fixedGlassPos[i];
            return t != null ? (Vector2)t.transform.localPosition : new Vector2(side * halfExtents.x * 0.78f, 0f);
        }

        static Vector2 Perp(Vector2 d) { d.Normalize(); return new Vector2(-d.y, d.x); }

        public Vector2 Clamp(Vector2 p, float f) =>
            new(Mathf.Clamp(p.x, -halfExtents.x * f, halfExtents.x * f), Mathf.Clamp(p.y, -halfExtents.y * f, halfExtents.y * f));

        void Label(ref int used, TMP_Text[] pool, Vector2 pos, string text)
        {
            if (used >= pool.Length || pool[used] == null) return;
            Vector2 lim = Reach;
            if (Mathf.Abs(pos.x) > lim.x || Mathf.Abs(pos.y) > lim.y) return;
            var l = pool[used++];
            var glassPos = new Vector3(pos.x, pos.y, -0.0005f);
            if (collimationDistance > 0f) { l.rectTransform.localPosition = Far(glassPos, out float k); l.rectTransform.localScale = Vector3.one * k; }
            else l.rectTransform.localPosition = glassPos;
            if (l.text != text) l.text = text;
            Show(l, true);
        }

        /// <summary>How far from the middle symbols are still laid out: with the window well past the glass, so that nothing pops up
        /// or disappears inside it when the head moves; the shaders cut at the edge.</summary>
        Vector2 Reach => WindowActive ? windowHalfExtents * 1.8f : halfExtents;

        static void SetEnabled(TMP_Text t, bool on) { if (t != null && t.enabled != on) t.enabled = on; }

        void SetText(TMP_Text t, string value) { if (t != null && t.text != value) t.text = value; }

        // Per-frame label text without allocating (ladder degrees, heading tape "00".."35").
        static readonly string[] Numbers = System.Linq.Enumerable.Range(0, 91).Select(i => i.ToString()).ToArray();
        static readonly string[] HeadingMarks = System.Linq.Enumerable.Range(0, 36).Select(i => i.ToString("00")).ToArray();

        void SetTextVisible(bool on)
        {
            SetEnabled(speedText, on); SetEnabled(altitudeText, on); SetEnabled(headingText, on);
            SetEnabled(infoText, on); SetEnabled(configText, on); SetEnabled(warningText, on);
            SetEnabled(weaponText, on); SetEnabled(cueText, on);
            if (!on)
            {
                foreach (var t in ladderLabels) if (t != null) t.enabled = false;
                foreach (var t in headingLabels) if (t != null) t.enabled = false;
            }
        }

        public void Box(Vector2 c, Vector2 h)
        {
            Seg(c + new Vector2(-h.x, -h.y), c + new Vector2(h.x, -h.y));
            Seg(c + new Vector2(h.x, -h.y), c + new Vector2(h.x, h.y));
            Seg(c + new Vector2(h.x, h.y), c + new Vector2(-h.x, h.y));
            Seg(c + new Vector2(-h.x, h.y), c + new Vector2(-h.x, -h.y));
        }

        public void Circle(Vector2 c, float r, int n)
        {
            for (int i = 0; i < n; i++)
            {
                float a0 = i * Mathf.PI * 2f / n, a1 = (i + 1) * Mathf.PI * 2f / n;
                Seg(c + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * r, c + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * r);
            }
        }

        /// <summary>Adds a thin quad, clipped to the glass rectangle (Liang–Barsky).</summary>
        public void Seg(Vector2 a, Vector2 b, bool clip = true)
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
            // With the window on, conformal lines run out past the glass and the overlay shader cuts them exactly at the glass
            // edge for each eye; without it, clip to the layout area.
            Vector2 h = Reach;
            if (!ClipEdge(-d.x, a.x + h.x, ref t0, ref t1) || !ClipEdge(d.x, h.x - a.x, ref t0, ref t1) ||
                !ClipEdge(-d.y, a.y + h.y, ref t0, ref t1) || !ClipEdge(d.y, h.y - a.y, ref t0, ref t1)) return false;
            Vector2 a0 = a;
            a = a0 + d * t0; b = a0 + d * t1;
            return true;
        }

        // One Liang–Barsky edge test (no per-segment allocations: this runs for every HUD line every frame).
        static bool ClipEdge(float p, float q, ref float t0, ref float t1)
        {
            if (Mathf.Approximately(p, 0f)) return q >= 0f;
            float r = q / p;
            if (p < 0f) { if (r > t1) return false; if (r > t0) t0 = r; }
            else { if (r < t0) return false; if (r < t1) t1 = r; }
            return true;
        }
    }
}
