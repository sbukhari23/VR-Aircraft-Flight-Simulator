"""AeroSim VR airframe v2 (2026-11-24): scripted rebuild of the F/A-18E-inspired airframe.
Live use (preferred): in the open FA18Inspired_Airframe.blend through the Blender MCP add-on, exec this file and call
rebuild(). Headless from scratch: run on FA18Inspired_Airframe_before_v2.blend (rebuild(fresh=True) moves gear/rails). Replaces the Lab 08 fuselage/wing mesh and the control surfaces,
keeps the gear legs and wingtip rails (moved), rebuilds windscreen and canopy, moves PilotEye, writes
canopy_profile.json (read by Cockpit_Components/build_cockpit_v5.py) and airframe_layout.json (physics points).

Proportions follow a top-view photo of the real type measured against the published 18.31 m length: longer nose,
3.9 m canopy, wing about 1.3 m further aft (root trailing edge 13.55 m from the nose), about 1 m between wing and
stabilator roots, nozzles ending 0.85 m ahead of the stabilator tips, intakes attached to the fuselage under the LEX.
2026-12-25 (user reference): all tables re-measured from a dimensioned three-view line drawing of the F/A-18E/F
(18.31 m long, 13.62 m span over the tip missiles, 4.88 m high): fuller LEX, wing 0.2 m forward, intakes 1.2 m further aft,
larger tailplanes, lower fins, drooped nose, nose wheel below the cockpit, centre-line tank, three pylons a side.
No game data was used. Blender coords: nose -Y, up +Z, pilot's left +X, metres.

Materials: one paint material (Jet_Paint, the existing atlas) and Jet_Glass. Intake interiors and nozzles use the
atlas's dark and brown texels through UVs, so the airframe stays one draw call plus glass."""
import bpy, bmesh, json, math
from mathutils import Vector, Matrix

DIR = r"D:\AeroSimVR\02_Models\Aircraft_B_Fighter"
D0 = -9.40                                   # nose tip y


def Y(d): return D0 + d


# ------------------------------------------------------------------ helpers
def catmull(pts, x):
    xs = [p[0] for p in pts]
    if x <= xs[0]: return pts[0][1]
    if x >= xs[-1]: return pts[-1][1]
    i = max(j for j in range(len(xs) - 1) if xs[j] <= x)
    p0 = pts[max(i - 1, 0)][1]; p1 = pts[i][1]; p2 = pts[i + 1][1]; p3 = pts[min(i + 2, len(pts) - 1)][1]
    t = (x - xs[i]) / (xs[i + 1] - xs[i])
    return 0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (-p0 + 3 * p1 - 3 * p2 + p3) * t ** 3)


def lerp_tab(tab, x):
    if x <= tab[0][0]: return tab[0][1]
    if x >= tab[-1][0]: return tab[-1][1]
    for a, b in zip(tab, tab[1:]):
        if a[0] <= x <= b[0]:
            t = (x - a[0]) / (b[0] - a[0]); return a[1] + (b[1] - a[1]) * t


# body keys: d, wu (upper half-width at the chine), wl (lower half-width), zc (chine), zt (top), zb (bottom), pu, pl
KEYS = [
    # radome and forebody hang below the wing: the nose tip is 0.35 m under the datum
    (0.25, 0.150, 0.144, -0.33, -0.21, -0.45, 2.0, 2.0),
    (0.70, 0.315, 0.307, -0.28, 0.00, -0.535, 2.0, 2.0),
    (1.30, 0.450, 0.442, -0.21, 0.175, -0.610, 2.0, 2.0),
    (2.00, 0.550, 0.542, -0.11, 0.335, -0.640, 2.05, 2.05),
    (2.60, 0.600, 0.592, -0.02, 0.44, -0.655, 2.2, 2.1),
    (3.40, 0.620, 0.610, 0.08, 0.53, -0.665, 2.6, 2.15),
    (4.40, 0.62, 0.59, 0.19, 0.57, -0.67, 3.0, 2.2),
    (5.40, 0.62, 0.60, 0.25, 0.60, -0.68, 3.2, 2.5),
    (6.40, 0.80, 0.60, 0.29, 0.62, -0.70, 2.8, 2.8),
    (7.30, 1.00, 0.59, 0.30, 0.54, -0.72, 2.7, 3.0),
    (8.30, 1.20, 0.58, 0.28, 0.46, -0.76, 2.7, 3.2),
    (9.20, 1.32, 0.80, 0.24, 0.43, -0.86, 2.7, 3.2),
    (10.2, 1.38, 1.15, 0.21, 0.42, -0.93, 2.7, 3.4),
    (11.2, 1.40, 1.30, 0.19, 0.42, -0.96, 2.7, 3.4),
    (12.5, 1.40, 1.32, 0.15, 0.42, -0.96, 2.7, 3.2),
    (14.0, 1.37, 1.30, 0.08, 0.41, -0.90, 2.6, 2.8),
    (15.5, 1.33, 1.26, -0.02, 0.37, -0.81, 2.5, 2.5),
    (16.6, 1.24, 1.18, -0.12, 0.33, -0.73, 2.5, 2.4),
    (17.05, 1.18, 1.12, -0.16, 0.30, -0.68, 2.5, 2.4),
]

# dorsal spine: d, half-width, top z. Starts under the canopy tail, carries the canopy line aft and dies out between
# the fins (top view: narrow ridge down the middle of the body; side view: raised above the main body line).
# 2026-12-25 (modernised): wider at the foot and flat-sided, it carries the avionics and runs into the shoulder tanks.
SPINE = [(7.75, 0.50, 0.93), (8.20, 0.55, 0.89), (9.50, 0.56, 0.81), (10.5, 0.52, 0.76), (12.0, 0.44, 0.69),
         (13.0, 0.37, 0.63), (14.3, 0.25, 0.53), (15.2, 0.15, 0.45), (15.8, 0.06, 0.38)]


def body(d):
    if d < KEYS[0][0]:          # nose cone: shrink the first key toward the tip
        k = max(d / KEYS[0][0], 1e-3) ** 0.7; b = KEYS[0]
        return (b[1] * k, b[2] * k, b[3], b[3] + (b[4] - b[3]) * k, b[3] + (b[5] - b[3]) * k, b[6], b[7])
    return tuple(catmull([(kk[0], kk[i]) for kk in KEYS], d) for i in range(1, 8))


def upper_z(x, d):
    wu, wl, zc, zt, zb, pu, pl = body(d)
    r = min(abs(x) / wu, 1.0)
    return zc + (zt - zc) * (1 - r ** pu) ** (1 / pu)


# canopy (single seat, long faired canopy)
EYE_D = 5.30
EY = Y(EYE_D); EZ = 0.95     # pilot eye 0.95 m above the datum (was 1.21): the cockpit sits down in the body
CAN_F_D, CAN_S_D, CAN_B_D = 3.10, 4.35, 8.20     # glass front (3.60 -> 3.10 on 2026-11-25b: longer glass, shorter-looking nose), (station density only), glass end on the spine
Y_F, Y_SPLIT, Y_B = Y(CAN_F_D), Y(CAN_S_D), Y(CAN_B_D)
# one-piece frameless bubble: 0.96 m wide at the pilot (1.18 m before the 3/4-width cockpit), tail narrowing onto the spine
W_PTS = [(Y_F, 0.26), (Y_F + 0.5, 0.39), (Y_F + 1.0, 0.45), (EY, 0.48), (EY + 0.9, 0.47), (EY + 1.9, 0.42), (Y_B - 0.4, 0.36), (Y_B, 0.30)]
# the fuselage skin under the glass is only cut over the cockpit tub (firewall .. aft bulkhead of the cockpit)
COCKPIT_SCALE = 1.0                     # build_cockpit_v5.py COCKPIT_SCALE (real-dimension cockpit since 2026-11-25)
TUB_FRONT_D, TUB_BACK_D = EYE_D - 1.10 * COCKPIT_SCALE, EYE_D + 0.80 * COCKPIT_SCALE


def zt_body(y): return body(y - D0)[3]


def spine_at(d): return lerp_tab([(s[0], s[1]) for s in SPINE], d), lerp_tab([(s[0], s[2]) for s in SPINE], d)


# side profile: raked windscreen rising in one smooth curve to the peak over the head, then easing down onto the spine
T_PTS = [(Y_F, zt_body(Y_F) + 0.005), (Y_F + 0.50, 0.77), (Y_F + 1.00, 1.01), (Y_F + 1.45, 1.165), (EY + 0.05, 1.265), (EY + 0.65, 1.305),
         (EY + 1.4, 1.255), (EY + 2.2, 1.09), (Y_B, spine_at(CAN_B_D)[1] - 0.04)]     # tail tucks just inside the spine


def half_width(y): return catmull(W_PTS, y)
def top_z(y): return catmull(T_PTS, y)
def sill_z(y): return upper_z(half_width(y), y - D0)


def in_canopy(y): return Y_F - 1e-6 <= y <= Y_B + 1e-6


# ------------------------------------------------------------------ UV regions on the existing paint atlas
# Paint UV layout for FA18Inspired_BaseColor.png (made by paint_texture.py, 2026-11-25): four planar quadrants at
# 1/40 UV per metre — top (faces facing up), underside, sides (facing ±X), front/back (facing ±Y) — plus small solid
# dark and brown patches for intake ducts and nozzles.
PAINT_S = 1.0 / 40.0
QUAD = {"top": (0.25, 0.75), "bottom": (0.75, 0.75), "side": (0.25, 0.25), "front": (0.75, 0.25)}
REGION = {"dark": ((0.975, 0.025), 0.0004), "brown": ((0.975, 0.075), 0.0004)}


def box_uv(bm, region_of_face):
    uv = bm.loops.layers.uv.active or bm.loops.layers.uv.new("UVMap")
    for f in bm.faces:
        region = region_of_face(f)
        n = f.normal; ax = max(range(3), key=lambda i: abs(n[i]))
        if region == "paint":
            q = ("top" if n.z > 0 else "bottom") if ax == 2 else ("side" if ax == 0 else "front")
            (cu, cv), s = QUAD[q], PAINT_S
        else:
            (cu, cv), s = REGION[region]
        for l in f.loops:
            p = l.vert.co
            if ax == 2: a, b = p.y, p.x
            elif ax == 0: a, b = p.y, p.z
            else: a, b = p.x, p.z
            l[uv].uv = (cu + a * s, cv + b * s)


PARTS = []      # (name, bmesh) joined into Jet_Fuselage


def new_part(name):
    bm = bmesh.new(); PARTS.append((name, bm)); return bm


def ring_faces(bm, rings, closed=True, skip=None):
    out = []
    n = len(rings[0])
    for i in range(len(rings) - 1):
        a, b = rings[i], rings[i + 1]
        for k in range(n if closed else n - 1):
            k2 = (k + 1) % n
            if skip and skip(i, k): continue
            out.append(bm.faces.new((a[k], a[k2], b[k2], b[k])))
    return out


def cap(bm, ring, reverse=False):
    try:
        return bm.faces.new(list(reversed(ring)) if reverse else ring)
    except ValueError:
        return None


def finish_part(bm, region="paint", region_fn=None, recalc=True):
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    if recalc: bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()
    box_uv(bm, region_fn or (lambda f: region))


# ------------------------------------------------------------------ fuselage
NT, NS, NL = 5, 7, 8


def body_ring(d):
    """Closed ring: top centre, +x half (top zone, shoulder, chine shelf, lower), bottom centre, -x half reversed."""
    wu, wl, zc, zt, zb, pu, pl = body(d)
    y = Y(d)
    xs = half_width(y) if in_canopy(y) else min(0.40, 0.55 * wu)
    xs = min(xs, wu - 0.03)
    th_s = math.acos(min(1.0, (xs / wu) ** (pu / 2)))
    half = []
    for k in range(1, NT + 1):                   # top zone (deleted under the canopy)
        th = math.pi / 2 - (math.pi / 2 - th_s) * k / NT
        half.append((wu * math.cos(th) ** (2 / pu), zc + (zt - zc) * math.sin(th) ** (2 / pu)))
    for k in range(1, NS + 1):                   # shoulder down to the chine
        th = th_s * (1 - k / NS)
        half.append((wu * max(math.cos(th), 0) ** (2 / pu), zc + (zt - zc) * max(math.sin(th), 0) ** (2 / pu)))
    wl = min(wl, wu - 0.006); zs = zc - (0.003 if d < 4.4 else 0.015)
    half.append((wl, zs))                        # chine shelf
    for k in range(1, NL):
        ph = math.pi / 2 * k / NL
        half.append((wl * math.cos(ph) ** (2 / pl), zs - (zs - zb) * math.sin(ph) ** (2 / pl)))
    pts = [(0.0, zt)] + half + [(0.0, zb)] + [(-x, z) for (x, z) in reversed(half)]
    return [Vector((x, y, z)) for x, z in pts]


def stations():
    s = [0.05, 0.14, 0.27, 0.45, 0.70, 1.0, 1.35, 1.75, 2.2, 2.65, 3.1, 3.35]
    s += [CAN_F_D + (CAN_S_D - CAN_F_D) * i / 6 for i in range(7)]
    s += [CAN_S_D + (CAN_B_D - CAN_S_D) * i / 13 for i in range(1, 14)]
    s += [TUB_FRONT_D, TUB_BACK_D]
    s = sorted(set(round(v, 4) for v in s))
    out = []
    for v in s:                                   # drop stations closer than 4 cm to a tub station
        if out and v - out[-1] < 0.04:
            if v in (round(TUB_FRONT_D, 4), round(TUB_BACK_D, 4)): out[-1] = v
            continue
        out.append(v)
    s = out
    s += [8.6, 9.0, 9.5, 10.1, 10.7, 11.3, 11.9, 12.5, 13.1, 13.7, 14.3, 14.9, 15.5, 16.0, 16.4, 16.75, 17.05]
    return s


def build_body():
    bm = new_part("body")
    ds = stations()
    rings = [[bm.verts.new(p) for p in body_ring(d)] for d in ds]
    n = len(rings[0])
    ring_faces(bm, rings, True)
    tip = bm.verts.new((0, Y(0), -0.345))
    for k in range(n):
        bm.faces.new((tip, rings[0][(k + 1) % n], rings[0][k]))
    cap(bm, rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    kill = [f for f in bm.faces if len(f.verts) == 4 and all(Y(TUB_FRONT_D) - 1e-4 <= v.co.y <= Y(TUB_BACK_D) + 1e-4 for v in f.verts)
            and all(abs(v.co.x) <= half_width(v.co.y) + 1e-4 and v.co.z >= sill_z(v.co.y) - 1e-3 for v in f.verts)]
    bmesh.ops.delete(bm, geom=kill, context="FACES")
    finish_part(bm, recalc=False)
    return len(kill)


# ------------------------------------------------------------------ dorsal spine
SPINE_P = 1.7        # section superellipse exponent (rounded ridge)
SPINE_N = 10         # points across the ridge


def build_spine():
    """Raised ridge on the body top from under the canopy tail to between the fins. Open shell whose edges sit 3 cm
    inside the body skin; capped at the front (seen through the canopy glass), tapers to nothing at the back."""
    bm = new_part("spine")
    ds = [SPINE[0][0] + (SPINE[-1][0] - SPINE[0][0]) * i / 10 for i in range(11)]
    rings = []
    for d in ds:
        w, top = spine_at(d)
        ring = []
        for k in range(SPINE_N + 1):
            th = math.pi * k / SPINE_N
            c, si = math.cos(th), math.sin(th)
            x = math.copysign(abs(c) ** (2 / SPINE_P), c) * w
            zb = upper_z(x, d) - 0.03
            ring.append(bm.verts.new((x, Y(d), zb + (top - zb) * abs(si) ** (2 / SPINE_P))))
        rings.append(ring)
    ring_faces(bm, rings, closed=False)
    front = rings[0]
    c0 = bm.verts.new((0.0, Y(ds[0]), upper_z(0.0, ds[0]) - 0.03))
    for k in range(SPINE_N):
        bm.faces.new((c0, front[k + 1], front[k]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces:                                   # open shell: make sure the faces point up/out
        if f.normal.z < -0.2 and f.calc_center_median().z > 0.3: f.normal_flip()
    finish_part(bm, recalc=False)


# ------------------------------------------------------------------ LEX
LEX_EDGE = [(4.40, 0.69), (5.0, 0.98), (5.5, 1.21), (6.0, 1.41), (7.0, 1.70), (8.0, 1.88), (9.1, 1.975), (9.7, 1.98)]


def build_lex():
    for s in (1, -1):
        bm = new_part("lex")
        rings = []
        ds = [4.40 + i * 0.25 for i in range(22)]          # to 9.65 (ends inside the wing root)
        for d in ds:
            wu, wl, zc, zt, zb, pu, pl = body(d)
            xi = wu - 0.08; xo = max(catmull(LEX_EDGE, d), wu + 0.004)
            zl = zc + 0.01; t0 = 0.045
            pts = []
            for k, f in enumerate((0.0, 0.45, 0.8, 1.0)):
                x = xi + (xo - xi) * f; t = t0 * (1 - f) + 0.004
                pts.append((x, zl + t))
            for k, f in enumerate((0.8, 0.45, 0.0)):
                x = xi + (xo - xi) * f; t = t0 * (1 - f) + 0.004
                pts.append((x, zl - t))
            rings.append([bm.verts.new((s * x, Y(d), z)) for x, z in pts])
        ring_faces(bm, rings, True)
        cap(bm, rings[0]); cap(bm, rings[-1])
        finish_part(bm)


# ------------------------------------------------------------------ wing, flaps, ailerons
def naca(u, t):
    return 5 * t * (0.2969 * math.sqrt(max(u, 0)) - 0.126 * u - 0.3516 * u ** 2 + 0.2843 * u ** 3 - 0.1036 * u ** 4)


W_ROOT, W_KINK, W_TIP = 1.15, 1.98, 6.28
FLAP0, FLAP1, AIL1 = 1.70, 4.65, 6.17
CF = 0.29                                     # control-surface chord fraction (hinge at 71 % chord)
ANHED = math.tan(math.radians(4.5))


DOGTOOTH = 0.13                               # the outer panel's leading edge sits this much further forward
def w_le(x): return 9.10 + max(0.0, x - W_KINK) * math.tan(math.radians(29)) - (DOGTOOTH if x > FLAP1 + 0.0005 else 0.0)
def w_te(x): return 13.45 - max(0.0, x - W_KINK) * (0.33 / (W_TIP - W_KINK))
WING_Z = 0.21                                 # root height (was 0.15; raised 2026-11-25b to meet the higher LEX)


def w_z(x): return WING_Z - max(0.0, x - W_ROOT) * ANHED
def w_t(x): return 0.05 - 0.012 * max(0.0, x - W_ROOT) / (W_TIP - W_ROOT)


US = [0.0, 0.015, 0.05, 0.11, 0.2, 0.32, 0.46, 0.62, 0.8, 1.0]


def section(x, u0, u1, le, te, z, t, s, sign=1):
    """Closed airfoil ring at span station x (side s): upper u0->u1 then lower u1->u0."""
    c = te - le
    up, lo = [], []
    for f in US:
        u = u0 + (u1 - u0) * f
        h = max(naca(u, t) * c, 0.0012)
        up.append(Vector((s * x, Y(le + u * c), z + h)))
        lo.append(Vector((s * x, Y(le + u * c), z - h)))
    if u0 == 0.0:
        return up + list(reversed(lo[1:]))
    return up + list(reversed(lo))


FOLD_X = FLAP1                    # wing-fold hinge line at the flap/aileron break; outer panel folds up


def wing_rear(x): return 1.0 if (x < FLAP0 or x > AIL1) else 1.0 - CF


def build_wing():
    span = sorted([W_ROOT, W_KINK, FLAP0 - 0.001, FLAP0, 3.1, FOLD_X])
    for s in (1, -1):
        bm = new_part("wing")
        rings = []
        for x in span:
            rings.append([bm.verts.new(p) for p in section(x, 0.0, wing_rear(x), w_le(x), w_te(x), w_z(x), w_t(x), s)])
        ring_faces(bm, rings, True)
        cap(bm, rings[0]); cap(bm, rings[-1])
        finish_part(bm)


def build_fold_panels():
    """Outer wing panels (fold line to tip) as WingFold_L/R, origin on the upper-surface hinge along the chord."""
    out = {}
    span = [FOLD_X + 0.004, 5.4, AIL1, AIL1 + 0.001, W_TIP]
    for s, tag in ((1, "L"), (-1, "R")):
        rings = [section(x, 0.0, wing_rear(x), w_le(x), w_te(x), w_z(x), w_t(x), s) for x in span]
        x = FOLD_X; c = w_te(x) - w_le(x); top = w_z(x) + naca(0.3, w_t(x)) * c
        p0 = Vector((s * x, Y(w_le(x) + 0.05 * c), top)); p1 = Vector((s * x, Y(w_le(x) + (1 - CF) * c), top))
        o = out["WingFold_" + tag] = surface_object("WingFold_" + tag, rings, (p0 + p1) / 2, hinge_frame(p0, p1))
        bpy.context.view_layer.update(); bm = bmesh.new(); pylon(bm, s, OUTER_PYLON, .8); add_mesh(o, bm)
    return out


def hinge_frame(p0, p1, up=Vector((0, 0, 1))):
    xa = (p1 - p0).normalized()
    za = (up - xa * up.dot(xa)).normalized()
    ya = za.cross(xa)
    return Matrix((xa, ya, za)).transposed()


def surface_object(name, rings, pivot, basis3):
    bm = bmesh.new()
    vr = [[bm.verts.new(p) for p in r] for r in rings]
    ring_faces(bm, vr, True); cap(bm, vr[0]); cap(bm, vr[-1])
    finish_part(bm)
    inv = basis3.inverted()
    for v in bm.verts:
        v.co = inv @ (v.co - pivot)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    for p in me.polygons: p.use_smooth = True
    me.set_sharp_from_angle(angle=math.radians(35))
    o = bpy.data.objects.new(name, me)
    FUS.users_collection[0].objects.link(o)
    o.matrix_world = Matrix.Translation(pivot) @ basis3.to_4x4()
    o.parent = FUS; o.matrix_parent_inverse = FUS.matrix_world.inverted()
    me.materials.append(PAINT)
    return o


STAB_Z = -0.16


def build_controls():
    out = {}
    for s, tag in ((1, "L"), (-1, "R")):
        for name, x0, x1 in (("Flap_" + tag, FLAP0 + 0.008, FLAP1 - 0.006), ("Aileron_" + tag, FLAP1 + 0.006, AIL1 - 0.008)):
            xs = [x0, (x0 + x1) / 2, x1]
            rings = [section(x, 1 - CF + 0.012, 1.0, w_le(x), w_te(x), w_z(x), w_t(x), s) for x in xs]
            hp = [Vector((s * x, Y(w_le(x) + (1 - CF) * (w_te(x) - w_le(x))), w_z(x))) for x in (x0, x1)]
            out[name] = surface_object(name, rings, (hp[0] + hp[1]) / 2, hinge_frame(hp[0], hp[1]))
        # all-moving stabilator, trunnion at 40 % root chord
        def st_le(x): return lerp_tab([(1.0, 14.12), (2.45, 15.15), (4.12, 17.05)], x)
        def st_te(x): return lerp_tab([(1.0, 16.86), (3.57, 18.31), (4.12, 17.98)], x)
        xs = [1.0, 2.45, 3.57, 4.12]
        rings = [section(x, 0.0, 1.0, st_le(x), st_te(x), STAB_Z, 0.045 - 0.01 * (x - 1.0) / 3.12, s) for x in xs]
        piv = Vector((s * 1.0, Y(st_le(1.0) + 0.45 * (st_te(1.0) - st_le(1.0))), STAB_Z))
        out["Stabilator_" + tag] = surface_object("Stabilator_" + tag, rings, piv, Matrix.Identity(3))
    return out


# ------------------------------------------------------------------ vertical fins and rudders
FIN_CANT = math.radians(20)
FIN_X, FIN_Z, FIN_H = 1.02, 0.40, 2.52
RUD_H0, RUD_H1, RUD_CF = 0.05, 0.74, 0.27


def fin_le(h): return 12.90 + h * (15.25 - 12.90)
def fin_te(h): return 15.90 + h * (16.45 - 15.90)


def fin_point(s, h, d, n_off):
    up = Vector((s * math.sin(FIN_CANT), 0, math.cos(FIN_CANT)))
    nrm = Vector((s * math.cos(FIN_CANT), 0, -math.sin(FIN_CANT)))
    base = Vector((s * FIN_X, Y(d), FIN_Z))
    return base + up * (h * FIN_H) + nrm * n_off


def fin_section(s, h, u0, u1, t=0.058):
    le, te = fin_le(h), fin_te(h); c = te - le
    up, lo = [], []
    for f in US:
        u = u0 + (u1 - u0) * f
        th = max(naca(u, t) * c, 0.0012)
        up.append(fin_point(s, h, le + u * c, th)); lo.append(fin_point(s, h, le + u * c, -th))
    if u0 == 0.0:
        return up + list(reversed(lo[1:]))
    return up + list(reversed(lo))


def build_fins():
    out = {}
    for s, tag in ((1, "L"), (-1, "R")):
        bm = new_part("fin")
        hs = [-0.12, RUD_H0 - 0.001, RUD_H0, 0.5, RUD_H1, RUD_H1 + 0.001, 1.0]
        rings = [[bm.verts.new(p) for p in fin_section(s, h, 0.0, 1.0 if (h < RUD_H0 or h > RUD_H1) else 1 - RUD_CF)] for h in hs]
        ring_faces(bm, rings, True); cap(bm, rings[0]); cap(bm, rings[-1])
        for h, l in ((0.955, 0.70), (0.885, 0.50), (0.80, 0.78)):                     # fairings at the fin tip, trailing
            c0 = fin_point(s, h, fin_te(h) - l + 0.06, 0); rod(bm, c0, [(0, .012), (.12, .040), (l - .10, .040), (l, .015)], 6)
        finish_part(bm)
        hs = [RUD_H0 + 0.006, 0.5, RUD_H1 - 0.006]
        rings = [fin_section(s, h, 1 - RUD_CF + 0.012, 1.0) for h in hs]
        hp = [fin_point(s, h, fin_le(h) + (1 - RUD_CF) * (fin_te(h) - fin_le(h)), 0) for h in (RUD_H0, RUD_H1)]
        xa = (hp[1] - hp[0]).normalized()                      # local Z along the hinge
        nrm = Vector((s * math.cos(FIN_CANT), 0, -math.sin(FIN_CANT)))
        xx = (nrm - xa * nrm.dot(xa)).normalized(); yy = xa.cross(xx)
        out["Rudder_" + tag] = surface_object("Rudder_" + tag, rings, (hp[0] + hp[1]) / 2, Matrix((xx, yy, xa)).transposed())
    return out


# ------------------------------------------------------------------ intakes (raked, attached under the LEX)
def intake_outline(xi, xot, xob, zt, zb, radii=(0.05, 0.10, 0.22, 0.07), n=4):
    """Rounded quadrilateral (inner-top, outer-top, outer-bottom, inner-bottom), each corner a quadratic arc."""
    pts = []
    quad = [(xi, zt), (xot, zt - 0.05), (xob, zb), (xi, zb)]          # top edge droops outboard under the LEX
    for i in range(4):
        p = Vector(quad[i]); a = Vector(quad[i - 1]); b = Vector(quad[(i + 1) % 4])
        r = radii[i]
        pa = p + (a - p).normalized() * r; pb = p + (b - p).normalized() * r
        for k in range(n + 1):
            t = k / n
            q = (1 - t) ** 2 * pa + 2 * (1 - t) * t * p + t ** 2 * pb
            pts.append((q.x, q.y))
    return pts


INLET_D = 8.15
DUCT = [  # d, inner x, outer-top x, outer-bottom x, top z, bottom z  (caret inlet: outer wall leans in at the bottom)
    # tops raised 2026-11-25b so the inlets sit directly under the (higher) LEX
    (INLET_D, 0.64, 1.52, 1.33, 0.22, -0.84),
    (9.0, 0.64, 1.55, 1.36, 0.21, -0.88),
    (9.8, 0.70, 1.50, 1.36, 0.18, -0.92),
    (10.6, 0.80, 1.45, 1.35, 0.15, -0.95),
    (11.6, 0.92, 1.39, 1.33, 0.13, -0.95),
    (12.3, 0.98, 1.33, 1.29, 0.10, -0.92),
]
RAKE_Z, RAKE_X = 0.62, 0.22          # side-view rake (bottom aft) and plan-view sweep (outer edge aft)
SPLITTER_X = 0.622                   # boundary-layer splitter plate, standing off the fuselage (diverter gap behind it)


def build_intakes():
    for s in (1, -1):
        bm = new_part("intake")
        def outline(row, inset=0.0):
            d, xi, xt, xb, zt, zb = row
            return intake_outline(xi + inset, xt - inset, xb - inset, zt - inset, zb + inset)
        def rake(x, z, row):
            d, xi, xt, xb, zt, zb = row
            return RAKE_Z * (zt - z) / (zt - zb) + RAKE_X * (x - xi) / (xt - xi)
        rings = []
        for i, row in enumerate(DUCT):
            ol = outline(row)
            rings.append([bm.verts.new((s * x, Y(row[0] + (rake(x, z, row) if i == 0 else 0.0)), z)) for x, z in ol])
        outer = ring_faces(bm, rings, True)
        cap(bm, rings[-1])
        il = outline(DUCT[0], 0.045)
        inner = []
        for depth in (0.0, 0.9):
            inner.append([bm.verts.new((s * x, Y(INLET_D + depth + rake(x, z, DUCT[0]) + 0.01), z)) for x, z in il])
        lip = ring_faces(bm, [rings[0], inner[0]], True)
        tube = ring_faces(bm, inner, True)
        fan = cap(bm, inner[-1])
        dark = set(tube) | {fan}
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        finish_part(bm, region_fn=lambda f: "dark" if f in dark else "paint")
        # splitter plate: swept leading edge ahead of the inlet, ends inside the duct's inner wall
        bm = new_part("splitter")
        d0, zt0, zb0 = INLET_D, DUCT[0][4], DUCT[0][5]
        prof = [(d0 - 0.32, zt0 - 0.02), (d0 + 0.75, zt0 - 0.02), (d0 + 0.75 + RAKE_Z, zb0 + 0.03), (d0 - 0.05 + RAKE_Z * 0.7, zb0 + 0.03)]
        a = [bm.verts.new((s * SPLITTER_X, Y(d), z)) for d, z in prof]
        b = [bm.verts.new((s * (SPLITTER_X + 0.014), Y(d), z)) for d, z in prof]
        bm.faces.new(a); bm.faces.new(list(reversed(b)))
        for k in range(4):
            bm.faces.new((a[k], a[(k + 1) % 4], b[(k + 1) % 4], b[k]))
        finish_part(bm)


# ------------------------------------------------------------------ nacelles and nozzles
NOZ_X, NOZ_Z = 0.60, -0.19
NOZZLE_EXIT_D = 17.55


def build_nozzles():
    n = 20
    for s in (1, -1):
        bm = new_part("nozzle")
        def ring(d, r, serr=0.0):
            out = []
            for k in range(n):
                a = 2 * math.pi * k / n
                rr = r + (serr if k % 2 else 0.0)
                out.append(bm.verts.new((s * NOZ_X + rr * math.cos(a), Y(d), NOZ_Z + rr * math.sin(a))))
            return out
        # petals with a sawtooth trailing edge (2026-12-25): a step behind the skin, two breaks, every second point aft
        def saw(r, off):
            return [bm.verts.new((s * NOZ_X + r * math.cos(2 * math.pi * k / n), Y(NOZZLE_EXIT_D + off - (0.075 if k % 2 else 0.0)), NOZ_Z + r * math.sin(2 * math.pi * k / n))) for k in range(n)]
        outer = [ring(12.6, 0.42), ring(13.6, 0.50), ring(16.0, 0.53), ring(16.88, 0.525), ring(16.89, 0.495), ring(17.12, 0.49, 0.008), saw(0.375, 0.10)]
        inner = [saw(0.355, 0.095), ring(17.05, 0.43), ring(16.70, 0.34)]
        f_body = ring_faces(bm, outer[:4], True)
        f_noz = ring_faces(bm, outer[3:], True)
        f_lip = ring_faces(bm, [outer[-1], inner[0]], True)
        f_in = ring_faces(bm, inner, True)
        c0 = cap(bm, outer[0], True); c1 = cap(bm, inner[-1])
        brown = set(f_noz) | set(f_lip); dark = set(f_in) | {c1}
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        finish_part(bm, region_fn=lambda f: "dark" if f in dark else ("brown" if f in brown else "paint"))


# ------------------------------------------------------------------ modern kit (2026-12-25)
def rod(bm, c0, prof, n=10, side=1.0):
    """Body of revolution along y: prof = (distance aft of c0, radius)."""
    rings = [[bm.verts.new((c0[0] + r * math.cos(2 * math.pi * k / n), c0[1] + a, c0[2] + r * math.sin(2 * math.pi * k / n))) for k in range(n)] for a, r in prof]
    ring_faces(bm, rings, True); cap(bm, rings[0]); cap(bm, rings[-1])


def blade(bm, base, tip, chord0, chord1, sweep, t=0.008):
    """Thin fin from base to tip (Vectors at the leading edge foot), chords along +y."""
    up = (tip - base).normalized(); w = up.cross(Vector((0, 1, 0))).normalized() * t
    q = []
    for p, c, dy in ((base, chord0, 0.0), (tip, chord1, sweep)):
        o = p + Vector((0, dy, 0)); q.append([bm.verts.new(v) for v in (o, o + Vector((0, c * .5, 0)) + w, o + Vector((0, c, 0)), o + Vector((0, c * .5, 0)) - w)])
    ring_faces(bm, q, True); cap(bm, q[0]); cap(bm, q[1])


def missile(bm, c0, length, r, fins, n=10):
    rod(bm, c0, [(0, .004), (.10, r * .55), (.26, r * .92), (.36, r), (length, r)], n)
    for at, h, c in fins:
        for k in range(4):
            a = math.pi / 4 + k * math.pi / 2; d = Vector((math.cos(a), 0, math.sin(a))); b = Vector(c0) + Vector((0, at, 0)) + d * r * .8
            blade(bm, b, b + d * h, c, c * .45, c * .5, .006)


PYLONS = (2.35, 3.50)                          # inner wing; the third (OUTER_PYLON) hangs on the folding panel
OUTER_PYLON = 4.78
PYL_DROP = 0.33


def pylon(bm, s, x, slim=1.0):
    z = w_z(x) - 0.03; d = w_le(x); L = min(2.35, (w_te(x) - d) * .72)
    pr = [[bm.verts.new((s * (x + ox * slim), Y(d + od * L * k + sh), zz)) for ox, od in ((0, .05), (.05, .28), (.05, .75), (0, 1), (-.05, .75), (-.05, .28))] for zz, k, sh in ((z, 1, 0), (z - PYL_DROP, .90, -.20))]
    ring_faces(bm, pr, True); cap(bm, pr[0]); cap(bm, pr[1])


def build_modern():
    # centre-line tank and its pylon
    bm = new_part("tank"); d0 = 6.60
    rod(bm, (0, Y(d0), -1.32), [(0, .015), (.25, .14), (.70, .27), (1.30, .355), (1.8, .375), (3.7, .375), (4.6, .28), (5.35, .06)], 12); finish_part(bm)
    bm = new_part("tank_pylon"); pr = [[bm.verts.new((x, Y(d), z)) for x, d in ((0, 8.3), (.07, 8.8), (.07, 11.0), (0, 11.6), (-.07, 11.0), (-.07, 8.8))] for z in (-.72, -1.02)]
    ring_faces(bm, pr, True); cap(bm, pr[0]); cap(bm, pr[1]); finish_part(bm)
    # gun fairing on the nose
    bm = new_part("gun"); q = [[bm.verts.new((x, Y(d), upper_z(abs(x), d) + h)) for x, d in ((-.19, a), (.19, a), (.19, b), (-.19, b))] for h, a, b in ((-.03, 2.28, 2.86), (.035, 2.42, 2.78))]
    ring_faces(bm, q, True); cap(bm, q[0]); cap(bm, q[1]); finish_part(bm)
    for s in (1, -1):
        for x in PYLONS:
            bm = new_part("pylon"); pylon(bm, s, x); finish_part(bm)
    # blade antennas
    bm = new_part("antenna")
    for x, d, z, h in ((0, 10.35, spine_at(10.35)[1] - .01, .30), (0, 4.75, body(4.75)[4] + .01, -.22), (0, 14.9, body(14.9)[4] + .01, -.10)):
        blade(bm, Vector((x, Y(d), z)), Vector((x, Y(d), z + h)), .22, .12, .15 if h > 0 else .10, .012)
    finish_part(bm)


STORES = ("Store_TipL", "Store_TipR") + tuple("Store_" + k + t + n for t in "LR" for k, n in (("Rad", "1"), ("Rad", "2"), ("Agm", "1"), ("Agm", "2")))


def add_mesh(o, bm_world):
    """Adds world-space geometry to an existing object."""
    finish_part(bm_world); bm_world.transform(o.matrix_world.inverted()); bm = bmesh.new(); bm.from_mesh(o.data)
    t = bpy.data.meshes.new("t"); bm_world.to_mesh(t); bm.from_mesh(t); bm.to_mesh(o.data); bm.free(); bm_world.free(); bpy.data.meshes.remove(t)
    for p in o.data.polygons: p.use_smooth = True
    o.data.set_sharp_from_angle(angle=math.radians(35))


def build_stores():
    """Missiles are objects of their own: Unity hides one when it is fired. Tip and outer ones fold with the wing."""
    for n in STORES:
        o = bpy.data.objects.get(n)
        if o: bpy.data.objects.remove(o)
    def store(n, c0, length, r, fins, nose=None):
        bm = bmesh.new(); missile(bm, c0, length, r, fins, 8)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.normal_update(); box_uv(bm, lambda f: "paint")
        me = bpy.data.meshes.new(n); bm.to_mesh(me); bm.free(); me.materials.append(PAINT)
        o = bpy.data.objects.new(n, me); FUS.users_collection[0].objects.link(o); o.parent = FUS
        for p in me.polygons: p.use_smooth = True
        me.set_sharp_from_angle(angle=math.radians(35))
    for s, tag in ((1, "L"), (-1, "R")):
        store("Store_Tip" + tag, (s * 6.51, Y(9.85), w_z(W_TIP) - .01), 3.0, .064, ((.42, .15, .22), (2.55, .24, .40)))
        for k, x in (("1", OUTER_PYLON), ("2", PYLONS[1])):
            store("Store_Rad" + tag + k, (s * x, Y(w_le(x) - 1.25), w_z(x) - PYL_DROP - .13), 3.4, .089, ((1.45, .17, .34), (3.02, .20, .36)))
        x = PYLONS[0]; z = w_z(x) - PYL_DROP - .15
        for k, dx in (("1", .21), ("2", -.21)):
            store("Store_Agm" + tag + k, (s * (x + dx), Y(w_le(x) - .55), z), 2.45, .115, ((1.05, .13, .50), (2.08, .13, .32)))
        rk = bmesh.new()                                                                      # twin rack: a flat beam
        q = [[rk.verts.new((s * (x + a * .24), Y(w_le(x) + b), z + h)) for a, b in ((-1, .35), (1, .35), (1, 1.35), (-1, 1.35))] for h in (.10, .17)]
        ring_faces(rk, q, True); cap(rk, q[0]); cap(rk, q[1]); add_mesh(FUS, rk)


# ------------------------------------------------------------------ canopy (windscreen + rear-hinged canopy)
E = 2 / 2.0          # near-elliptical bubble section (was 2/2.6, which read as a boxy bubble)
NTH = 32             # canopy section points (32 since 2026-12-25c: with 16 flat facets the reflections broke into visible lines)


def can_section(y, inflate=0.0):
    w = half_width(y) + inflate; zs = sill_z(y); h = max(top_z(y) - zs, 0.03) + inflate
    pts = []
    for k in range(NTH + 1):
        th = math.pi * k / NTH
        c, si = math.cos(th), math.sin(th)
        pts.append(Vector((math.copysign(abs(c) ** E, c) * w, y, zs + (abs(si) ** E) * h)))
    return pts


def loft_glass(name, y0, y1, n, cap0, cap1, origin):
    bm = bmesh.new()
    rings = [[bm.verts.new(p) for p in can_section(y0 + (y1 - y0) * i / n)] for i in range(n + 1)]
    for a, b in zip(rings, rings[1:]):
        for k in range(NTH):
            bm.faces.new((a[k], a[k + 1], b[k + 1], b[k]))
    if cap0: bm.faces.new(list(reversed(rings[0])))
    if cap1: bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces: f.material_index = 0
    uv = bm.loops.layers.uv.new("UVMap")
    for f in bm.faces:
        for l in f.loops: l[uv].uv = (0.25, 0.75)
    m = bpy.data.meshes.new(name); bm.to_mesh(m); bm.free()
    o = bpy.data.objects.new(name, m)
    FUS.users_collection[0].objects.link(o)
    m.materials.append(GLASS); m.materials.append(PAINT)
    m.transform(Matrix.Translation(-origin)); o.location = origin
    sol = o.modifiers.new("Solidify", "SOLIDIFY"); sol.thickness = GLASS_T; sol.offset = -1.0; sol.use_even_offset = True
    bpy.context.view_layer.objects.active = o
    for so in bpy.context.selected_objects: so.select_set(False)
    o.select_set(True)
    bpy.ops.object.modifier_apply(modifier="Solidify")
    for p in o.data.polygons: p.use_smooth = True          # one continuous highlight; only the rim stays a hard edge
    o.data.set_sharp_from_angle(angle=math.radians(35))
    o.parent = FUS; o.matrix_parent_inverse = FUS.matrix_world.inverted()
    bpy.context.view_layer.update()
    return o


def band(o, pts_world, tangent_axis, half_len, out, inn):
    me2 = o.data; bm = bmesh.new(); bm.from_mesh(me2)
    inv = o.matrix_world.inverted()
    loops = []
    for i, p in enumerate(pts_world):
        a = pts_world[max(i - 1, 0)]; b = pts_world[min(i + 1, len(pts_world) - 1)]
        t = (b - a).normalized()
        n = t.cross(tangent_axis).normalized()
        if n.dot(p - Vector((0, p.y, sill_z(p.y)))) < 0: n = -n
        ring = [p + n * out + tangent_axis * half_len, p + n * out - tangent_axis * half_len,
                p - n * inn - tangent_axis * half_len, p - n * inn + tangent_axis * half_len]
        loops.append([bm.verts.new(inv @ q) for q in ring])
    new_faces = []
    for a, b in zip(loops, loops[1:]):
        for k in range(4):
            new_faces.append(bm.faces.new((a[k], a[(k + 1) % 4], b[(k + 1) % 4], b[k])))
    new_faces.append(bm.faces.new(list(reversed(loops[0])))); new_faces.append(bm.faces.new(loops[-1]))
    uv = bm.loops.layers.uv.active or bm.loops.layers.uv.new("UVMap")
    for f in new_faces:
        f.material_index = 1
        for l in f.loops: l[uv].uv = (0.25, 0.75)
    bmesh.ops.recalc_face_normals(bm, faces=new_faces)
    bm.to_mesh(me2); bm.free()


CANOPY_BOW_D = EYE_D + 0.62         # the only frame bow: behind the headrest, out of the forward view
GLASS_T = 0.008


def build_canopy():
    """One-piece frameless bubble (2026-11-25b, user: "just do a bubble canopy"): no windscreen arch in the forward
    view; slim sill rails and one bow behind the seat. Rear-hinged (the whole bubble lifts)."""
    for n in ("Jet_Canopy", "Jet_Windscreen", "Jet_Cockpit"):
        o = bpy.data.objects.get(n)
        if o: bpy.data.objects.remove(o)
    hinge = Vector((0.0, Y_B - 0.05, sill_z(Y_B - 0.05) + 0.06))
    cn = loft_glass("Jet_Canopy", Y_F, Y_B, 30, True, True, hinge)
    X = Vector((0, 1, 0))
    band(cn, can_section(Y(CANOPY_BOW_D), 0.002)[::2], X, 0.016, 0.010, 0.006)
    for side in (0, NTH):
        band(cn, [can_section(Y_F + (Y_B - Y_F) * i / 16)[side] for i in range(17)], Vector((0, 0, 1)), 0.012, 0.007, 0.007)
    return cn


# ------------------------------------------------------------------ main
FUS = PAINT = GLASS = None
SURFACES = ("Aileron_L", "Aileron_R", "Flap_L", "Flap_R", "Stabilator_L", "Stabilator_R", "Rudder_L", "Rudder_R",
            "WingFold_L", "WingFold_R")
# Breakable panels split out of Jet_Fuselage by split_breakables.py (2026-12-10). rebuild() deletes them first and
# regenerates the joined fuselage; run split_breakables.py again after the paint bake, before exporting.
BREAKABLE_PARTS = ("Jet_Wing_L", "Jet_Wing_R", "Jet_Fin_L", "Jet_Fin_R", "Drop_Tank")


def areas():
    """Areas (m^2, one side) and quarter-chord mean points for the flight model."""
    def strip(x0, x1, le, te, n=200):
        A = Mx = Mq = 0.0
        for i in range(n):
            x = x0 + (x1 - x0) * (i + .5) / n; c = te(x) - le(x); a = c * (x1 - x0) / n
            A += a; Mx += a * x; Mq += a * (le(x) + .25 * c)
        return [round(A, 2), round(Mx / A, 3), round(Y(Mq / A), 3)]
    st_le = lambda x: lerp_tab([(1.0, 14.12), (2.45, 15.15), (4.12, 17.05)], x); st_te = lambda x: lerp_tab([(1.0, 16.86), (3.57, 18.31), (4.12, 17.98)], x)
    f = strip(0, 1, fin_le, fin_te); f[0] = round(f[0] * FIN_H, 2)
    return {"inboard": strip(1.35, FOLD_X, w_le, w_te), "outboard": strip(FOLD_X, W_TIP, w_le, w_te), "stab": strip(1.2, 4.12, st_le, st_te), "fin": f,
            "lex": strip(4.4, 9.6, lambda d: 0, lambda d: max(catmull(LEX_EDGE, d) - .62, 0))}


def move(name, d):
    o = bpy.data.objects[name]; o.matrix_world = Matrix.Translation(Vector(d)) @ o.matrix_world


GROUND_Z = -2.10


def place(name, axle_d=None, x=None, radius=0.0, hinge_z=None):
    """Moves a gear leg fore and aft and stretches it to the ground (GROUND_Z); works on already placed legs too."""
    o = bpy.data.objects[name]; M = o.matrix_world.copy(); vs = [M @ v.co for v in o.data.vertices]
    low = min(v.z for v in vs); wheel = [v for v in vs if v.z < low + 0.12]; cy = sum(v.y for v in wheel) / len(wheel)
    dy = Y(axle_d) - cy if axle_d else 0.0; hz = M.translation.z; top = low + 2 * radius; drop = GROUND_Z - low
    nz = hinge_z if hinge_z is not None else hz; up = nz - hz
    for v in vs:
        t = 1.0 if v.z <= top else max(0.0, (hz - v.z) / (hz - top)) if v.z < hz else 0.0
        v.y += dy; v.z += drop * t + up * (1 - t)
    M.translation = Vector((M.translation.x, M.translation.y + dy, nz)); o.matrix_world = M; inv = M.inverted()
    for v, w in zip(o.data.vertices, vs): v.co = inv @ w
    o.data.update()


def place_rail(tag, s):
    o = bpy.data.objects["WingtipRail_" + tag]; vs = [o.matrix_world @ v.co for v in o.data.vertices]
    cx = (min(v.x for v in vs) + max(v.x for v in vs)) / 2; cz = (min(v.z for v in vs) + max(v.z for v in vs)) / 2; y0 = min(v.y for v in vs)
    o.matrix_world = Matrix.Translation(Vector((s * 6.35 - cx, Y(10.35) - y0, w_z(W_TIP) - cz))) @ o.matrix_world


def rebuild(fresh=False):
    """Regenerates the fuselage mesh, control surfaces, fold panels and canopy in the open file.
    fresh=True only on FA18Inspired_Airframe_before_v2.blend: also moves the Lab 08 gear legs, tip rails and PilotEye.
    In the live session (Blender MCP add-on) call rebuild() after editing the tables above."""
    global FUS, PAINT, GLASS
    PARTS.clear()
    FUS = bpy.data.objects["Jet_Fuselage"]
    PAINT = bpy.data.materials["Jet_Paint"]; GLASS = bpy.data.materials["Jet_Glass"]
    assert FUS.matrix_world == Matrix.Identity(4)
    for n in SURFACES + BREAKABLE_PARTS:
        o = bpy.data.objects.get(n)
        if o: bpy.data.objects.remove(o)
    if fresh:
        move("Gear_Nose", (0, 0.40, 0))
        move("Gear_Main_L", (0, 0.80, 0)); move("Gear_Main_R", (0, 0.80, 0))
        move("WingtipRail_L", (-0.015, 0.99, -0.16)); move("WingtipRail_R", (0.015, 0.99, -0.16))
    place("Gear_Nose", 5.25, radius=0.30, hinge_z=-0.42); place("Gear_Main_L", 11.62, radius=0.41); place("Gear_Main_R", 11.62, radius=0.41)
    place_rail("L", 1); place_rail("R", -1)
    pe = bpy.data.objects["PilotEye"]; m = pe.matrix_world.copy(); m.translation = Vector((0, EY, EZ)); pe.matrix_world = m
    bpy.context.view_layer.update()

    for n in ("Gear_Nose", "Gear_Main_L", "Gear_Main_R", "WingtipRail_L", "WingtipRail_R"):
        o = bpy.data.objects.get(n)
        if o is None or o.type != "MESH": continue
        bm = bmesh.new(); bm.from_mesh(o.data); bm.transform(o.matrix_world); bm.normal_update()
        box_uv(bm, lambda f: "paint")
        bm.transform(o.matrix_world.inverted()); bm.to_mesh(o.data); bm.free()
    deleted = build_body()
    build_spine(); build_lex(); build_wing(); build_intakes(); build_nozzles(); build_modern()
    controls = build_fins(); controls.update(build_controls()); controls.update(build_fold_panels())

    bm = bmesh.new()
    for name, part in PARTS:
        tmp = bpy.data.meshes.new("tmp_" + name); part.to_mesh(tmp); part.free()
        bm.from_mesh(tmp); bpy.data.meshes.remove(tmp)
    PARTS.clear()
    old = FUS.data
    me = bpy.data.meshes.new("Jet_Fuselage"); bm.to_mesh(me); bm.free()
    me.materials.append(PAINT)
    for p in me.polygons: p.use_smooth = True
    me.set_sharp_from_angle(angle=math.radians(35))
    FUS.data = me
    for md in list(FUS.modifiers): FUS.modifiers.remove(md)
    if old.users == 0: bpy.data.meshes.remove(old)
    build_canopy(); build_stores()

    # ---- profile for the cockpit and physics layout for the Unity import ----
    st = []
    for i in range(41):
        y = Y_F + (Y_B - Y_F) * i / 40
        st.append({"y": round(y, 4), "w": round(half_width(y), 4), "zs": round(sill_z(y), 4), "zt": round(top_z(y), 4)})
    json.dump({"eye": [0.0, round(EY, 4), EZ], "y_front": Y_F, "y_split": Y_SPLIT, "y_back": Y_B,
               "superellipse_exponent": E, "stations": st}, open(DIR + r"\canopy_profile.json", "w"), indent=1)
    layout = {
        "note": "Blender coords (nose -Y, up +Z, left +X). Unity aircraft-local = (-x, z, -y).",
        "nose_y": D0, "eye": [0, round(EY, 3), EZ],
        "wing": {"root_x": W_KINK, "tip_x": W_TIP, "fold_x": FOLD_X, "le_root_y": round(Y(w_le(W_KINK)), 3),
                 "te_root_y": round(Y(w_te(W_KINK)), 3), "le_tip_y": round(Y(w_le(W_TIP)), 3), "te_tip_y": round(Y(w_te(W_TIP)), 3),
                 "z_root": round(w_z(W_KINK), 3), "z_tip": round(w_z(W_TIP), 3)},
        "areas": areas(), "nozzle_exit_y": round(Y(NOZZLE_EXIT_D), 3), "nozzle_x": NOZ_X, "nozzle_z": NOZ_Z,
        "tub_cut_y": [round(Y(TUB_FRONT_D), 3), round(Y(TUB_BACK_D), 3)],
        "gear": {n: [round(v, 3) for v in bpy.data.objects[n].matrix_world.translation] for n in ("Gear_Nose", "Gear_Main_L", "Gear_Main_R")},
        "pivots": {n: [round(v, 3) for v in o.matrix_world.translation] for n, o in controls.items()},
    }
    json.dump(layout, open(DIR + r"\airframe_layout.json", "w"), indent=1)
    me.calc_loop_triangles()
    tris = len(me.loop_triangles) + sum(len(o.data.polygons) * 2 for o in controls.values())
    info = {"deleted_top_faces": deleted, "fus_tris": len(me.loop_triangles), "approx_total_tris": tris,
            "eye": [0, round(EY, 3), EZ], "sill_eye": round(sill_z(EY), 3)}
    print("AIRFRAME_V2", json.dumps(info))
    return info


if __name__ == "__main__":       # blender -b FA18Inspired_Airframe_before_v2.blend --python build_airframe_v2.py
    rebuild(fresh=True)
