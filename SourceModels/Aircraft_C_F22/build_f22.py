"""AeroSim VR aircraft 2 (2026-12-22): scripted F-22-inspired airframe, one-seat twin-engine stealth fighter.

Reuses the lofting helpers, canopy and export conventions of Aircraft_B_Fighter/build_airframe_v2.py (executed into this
namespace, then its tables and part builders are overridden), and the same pilot eye and canopy outline, so the finished
cockpit (Cockpit_Components) fits without a second cockpit model.

Proportions follow published dimensions of the real type: 18.92 m long, 13.56 m span, leading edges swept 42 degrees,
trailing edges swept 17 degrees forward, fins canted 28 degrees, diamond-section forebody with a chine, side inlets with
swept lips, two-dimensional nozzles. Original geometry: no scan, game model or manufacturer data was used.
Blender coordinates: nose -Y (tip y -8.45 since v3), up +Z, pilot's left +X, metres.

Run:  blender.exe -b <FA18Inspired_Airframe.blend> --python build_f22.py
It never saves over the source file: the result is Aircraft_C_F22/F22Inspired_Airframe.blend.
"""
import bpy, bmesh, json, math, os
from mathutils import Vector, Matrix

HERE = r"D:\AeroSimVR\02_Models\Aircraft_C_F22"
V2 = r"D:\AeroSimVR\02_Models\Aircraft_B_Fighter\build_airframe_v2.py"
g = {"__name__": "aerosim_v2"}
exec(compile(open(V2, encoding="utf-8").read(), V2, "exec"), g)
Y, catmull, lerp_tab, section = g["Y"], g["catmull"], g["lerp_tab"], g["section"]
new_part, ring_faces, cap, finish_part = g["new_part"], g["ring_faces"], g["cap"], g["finish_part"]
surface_object, hinge_frame, fin_point = g["surface_object"], g["hinge_frame"], g["fin_point"]
T42, T17 = math.tan(math.radians(42)), math.tan(math.radians(17))

# ------------------------------------------------------------------ body (v2, 2026-12-22b)
# One continuous skin. The forebody is a chined diamond; at the intake station the same back and belly run on into the
# wide centre body and the intakes are openings in that skin: upper lip on the chine line, raked in plan and side view,
# with a boundary-layer gap to the forebody. No dorsal ridge: behind the canopy the back is a wide fairing that
# melts into the engine deck.
EY, EZ = g["EY"], g["EZ"]
# v3 (2026-12-25): every station measured from a three-view drawing (18.92 m = 377 px): the pilot sits 0.95 m closer to the
# nose, wings and gear 0.4 m further aft, fins 1.4 m further aft and shorter, nozzles 1.2 m shorter, legs 0.42 m longer.
NOSE_Y = -8.45; g["D0"] = NOSE_Y                             # the eye keeps its place, the airframe moves around it
CAN_F, CAN_B = 2.50, 5.80
g["CAN_F_D"], g["CAN_S_D"], g["CAN_B_D"] = CAN_F, 3.50, CAN_B
Y_F, Y_B = Y(CAN_F), Y(CAN_B)
g["Y_F"], g["Y_SPLIT"], g["Y_B"] = Y_F, Y(3.50), Y_B
g["TUB_FRONT_D"], g["TUB_BACK_D"] = EY - 1.10 - NOSE_Y, EY + 0.80 - NOSE_Y
INLET = 4.80                                               # upper inner lip
LIP_SWEEP, LIP_RAKE = 0.95, 0.75                             # aft shift of the outer edge (42 degrees) and of the lower lip
CUT_NOSE = 2.05                                              # break-up section Jet_Nose (Jet_Tail: CUT_TAIL below)
# wing planform first: the body edge takes over the exact wing root profile, so the panels sit flush
W_ROOT, FLAP0, FOLD_X, AIL1, W_CUT, W_TIP, CF = 2.15, 2.62, 4.30, 5.85, 5.92, 6.78, 0.23
W_SIDE = W_ROOT
WING_Z, ANHED = 0.115, math.tan(math.radians(3.25))
def w_le(x): return 8.49 + (x - W_ROOT) * T42
def w_te(x):
    te = 15.70 - (x - W_ROOT) * T17
    return te if x <= W_CUT else te - (x - W_CUT) / (W_TIP - W_CUT) * 0.48        # tip rake
def w_z(x): return WING_Z - (x - W_ROOT) * ANHED
def w_t(x): return 0.046 - 0.011 * (x - W_ROOT) / (W_TIP - W_ROOT)
def rear(x): return 1.0 if (x < FLAP0 or x > AIL1) else 1.0 - CF
ROOT_D = [w_le(W_ROOT) + u * (w_te(W_ROOT) - w_le(W_ROOT)) for u in g["US"]]              # chord points of the root section
ROOT_H = [max(g["naca"](u, w_t(W_ROOT)) * (w_te(W_ROOT) - w_le(W_ROOT)), 0.0012) for u in g["US"]]
CUT_TAIL, BODY_END = ROOT_D[7], 14.85                         # 12.96: just ahead of the fins; aft bulkhead behind which the nozzles start
def root_h(d): return lerp_tab(list(zip(ROOT_D, ROOT_H)), d) if ROOT_D[0] <= d <= ROOT_D[-1] else .0012
# forebody: d, half width at the chine, chine z, top z (without the back fairing), bottom z, upper exponent, keel fullness
FORE = [(0.0, .012, -.155, -.145, -.165, 1.35, .60), (.30, .205, -.135, -.005, -.290, 1.45, .62), (.80, .390, -.105, .130, -.425, 1.50, .63), (1.5, .545, -.060, .270, -.560, 1.60, .64),
        (2.05, .635, -.020, .385, -.640, 1.65, .65), (2.5, .695, .015, .480, -.700, 1.72, .66), (3.05, .765, .060, .565, -.770, 1.82, .67), (4.05, .830, .110, .605, -.840, 2.0, .66),
        (4.8, .860, .125, .615, -.880, 2.0, .64), (5.6, .920, .130, .610, -.900, 2.0, .64), (7.4, 1.0, .130, .600, -.900, 2.0, .70)]
# centre body: d, half width (wing root), edge z, deck z (centre line, without fairing), belly half width, side foot z, belly z
MID = [(4.8, 1.86, .115, .610, 1.26, -.860, -.900), (5.8, 1.90, .115, .605, 1.30, -.870, -.910), (6.6, 1.97, .115, .600, 1.33, -.875, -.915), (7.5, 2.07, .115, .590, 1.36, -.875, -.915),
       (8.49, 2.15, .115, .575, 1.38, -.870, -.910), (10.8, 2.15, .115, .545, 1.40, -.850, -.890), (12.96, 2.15, .115, .500, 1.42, -.800, -.840), (14.26, 2.15, .115, .450, 1.46, -.720, -.755),
       (14.85, 2.15, .115, .420, 1.50, -.670, -.700), (15.72, 2.15, .100, .330, 1.60, -.500, -.520), (16.4, 1.93, .050, .220, 1.60, -.340, -.360), (17.2, 1.93, .000, .040, 1.60, -.045, -.050)]
# back fairing: d, extra height on the centre line, half width of the bell
BACK = [(4.95, 0.0, .66), (5.35, .13, .68), (5.8, .365, .70), (6.3, .360, .76), (7.05, .215, .88), (7.8, .125, 1.00), (8.6, .055, 1.12), (9.6, 0.0, 1.25)]


def tab(t, d): return [catmull([(r[0], r[i]) for r in t], d) for i in range(1, len(t[0]))]
def ease(a, b, v): t = min(1.0, max(0.0, (v - a) / (b - a))); return t * t * (3 - 2 * t)


def fairing(x, d):
    if d <= BACK[0][0] or d >= BACK[-1][0]: return 0.0
    h, b = max(lerp_tab([(r[0], r[1]) for r in BACK], d), catmull([(r[0], r[1]) for r in BACK], d), 0.0), lerp_tab([(r[0], r[2]) for r in BACK], d)
    u = min(abs(x) / b, 1.0); return h * (1 - u * u) ** 2


def mid(d):
    r = tab(MID, d); r[0] = lerp_tab([(m[0], m[1]) for m in MID], d); return r


def deck(u):
    """Cross profile of the back: level between the fins, then an S-curve that runs out level into the wing."""
    return 1 - ease(.42, 1.0, u) - .06 * math.sin(math.pi * min(u, 1.0)) ** 2 * (u < 1)


def upper_z(x, d):
    """Upper skin height: forebody crown up to its chine, then the centre body's back out to the wing root."""
    ax = abs(x)
    if d < INLET + 1e-6:
        w, zc, zt, zb, pu, fl = tab(FORE, d)
        return zc + (zt - zc) * (1 - min(ax / w, 1.0) ** pu) + fairing(x, d)
    w, zc, zt, zb, pu, fl = tab(FORE, min(d, 7.4)); W, Zc, Zt, B, Zs, Zb = mid(d); Ze = Zc + root_h(d)
    near = zc + (zt - zc) * (1 - (ax / w) ** pu) if ax <= w else zc + (Ze - zc) * (ax - w) / max(W - w, 1e-3)
    far = Ze + (Zt - Ze) * deck(min(ax / W, 1.0))
    k = ease(INLET, 7.0, d); return near * (1 - k) + far * k + fairing(x, d)


def low_pts(d):
    """Lower contour of the centre body from the wing root inwards: edge, slab side, rounded belly corner."""
    W, Zc, Zt, B, Zs, Zb = mid(d); e = (W, Zc - root_h(d)); r = .16
    dx, dz = B - W, Zs - e[1]; L = math.hypot(dx, dz); r1 = min(r, L * .4); p1 = (B - dx / L * r1, Zs - dz / L * r1); p2 = (B - r, lower_z(B - r, d))
    return [e] + [(W + (p1[0] - W) * k / 3, e[1] + (p1[1] - e[1]) * k / 3) for k in (1, 2, 3)] + [(.25 * p1[0] + .5 * B + .25 * p2[0], .25 * p1[1] + .5 * Zs + .25 * p2[1]), p2]


def skin_low(x, d):
    P = low_pts(d)
    if x <= P[-1][0]: return lower_z(x, d)
    return lerp_tab([p for p in reversed(P)], x)


def lower_z(x, d):
    W, Zc, Zt, B, Zs, Zb = mid(d); u = min(abs(x) / B, 1.0)
    return Zb + (Zs - Zb) * u ** 3


g["upper_z"] = upper_z
g["W_PTS"] = [(Y_F, 0.18), (Y_F + .35, 0.335), (Y_F + .85, 0.452), (EY - .45, .505), (EY + .05, 0.522), (EY + .7, 0.505), (EY + 1.15, .45), (Y_B, 0.34)]
g["T_PTS"] = [(Y_F, upper_z(0, CAN_F) + .004), (Y_F + .45, .755), (Y_F + .95, .975), (Y_F + 1.45, 1.125), (EY + .15, 1.215), (EY + .75, 1.180), (EY + 1.15, 1.095), (Y_B, upper_z(0, CAN_B) - .012)]
NTC, NTO, NLO, NBO, NSH = 4, 5, 9, 2, 8                       # points: over the canopy width, to the chine, below; belly, shelf


def fore_half(d):
    """Half section of the forebody: centre top .. chine .. centre bottom."""
    y = Y(d); w, zc, zt, zb, pu, fl = tab(FORE, d)
    xs = g["half_width"](y) if CAN_F - 1e-6 <= d <= CAN_B + 1e-6 else min(.42, .5 * w)
    xs = min(xs, w * .86)
    top = [(xs * k / NTC, upper_z(xs * k / NTC, d)) for k in range(NTC + 1)]
    top += [(xs + (w - xs) * k / NTO, upper_z(xs + (w - xs) * k / NTO, d)) for k in range(1, NTO + 1)]
    low = []
    for k in range(1, NLO + 1):                              # quadratic curve: chine -> keel, flat across the belly
        t = k / NLO; cx, cz = w * fl, zb
        low.append(((1 - t) ** 2 * w + 2 * (1 - t) * t * cx, (1 - t) ** 2 * zc + 2 * (1 - t) * t * cz + t * t * zb))
    return top, low


def mid_outer(d):
    """Outer part of the centre body half section: forebody chine -> wing root edge -> slab side -> belly corner."""
    W = mid(d)[0]; w = tab(FORE, min(d, 7.4))[0]
    return [(w + (W - w) * k / NSH, upper_z(w + (W - w) * k / NSH, d)) for k in range(1, NSH + 1)], low_pts(d)


def lip_shift(x, z, d=INLET):
    W, Zc, Zt, B, Zs, Zb = mid(d); w, zc = tab(FORE, d)[:2]
    return LIP_SWEEP * min(1.0, max(0.0, (x - w) / (W - w))) + LIP_RAKE * min(1.0, max(0.0, (zc - z) / (zc - Zb)))


def build_body():
    bm = new_part("body"); layer = bm.faces.layers.int.new("dark"); bm.loops.layers.uv.new("UVMap"); V = lambda x, d, z: bm.verts.new((x, Y(d), z)); rings = []
    TF, TB = g["TUB_FRONT_D"], g["TUB_BACK_D"]
    ds = [.10, .22, .38, .58, .80, 1.10, 1.42, 1.75, CUT_NOSE, 2.28, CAN_F, 2.72, 2.98, TF, 3.5, 3.75, 4.0, 4.25, 4.5, INLET]
    for d in ds:
        top, low = fore_half(d); half = top + low
        rings.append([V(x, d, z) for x, z in half] + [V(-x, d, z) for x, z in reversed(half[1:-1])])
    n = len(rings[0]); ring_faces(bm, rings, True); tip = V(0, 0, -.155)
    for k in range(n): bm.faces.new((tip, rings[0][(k + 1) % n], rings[0][k]))
    front = rings[-1]; nt, nl = NTC + NTO + 1, NLO; dark, plate = set(), set()
    # centre body: shares the back (centre .. chine) and the belly (chine line's lowest third) with the forebody ring
    KB = 5                                                   # forebody belly points kept as belly (from the centre line)
    md = [INLET, TB, 5.46, CAN_B, 6.15, 6.55, 7.0, 7.5, 8.0] + ROOT_D[:-1] + [BODY_END]
    mids = []
    for i, d in enumerate(md):
        if i == 0:
            R = [front[k] for k in range(nt)]; L = [front[(n - k) % n] for k in range(nt)]
            shelf, side = mid_outer(d); fb = [front[nt + nl - KB + k] for k in range(KB)]; fbl = [front[(n - (nt + nl - KB + k)) % n] for k in range(KB)]
            xe, ze = fb[0].co.x, fb[0].co.z
            belly = [(side[-1][0] + (xe - side[-1][0]) * k / NBO, side[-1][1] + (ze - side[-1][1]) * k / NBO) for k in range(1, NBO)]
            out = shelf + side + belly; low0 = belly + [(v.co.x, v.co.z) for v in fb] + [(0.0, front[nt + nl - 1].co.z)] * 0
            ro = [V(x, d + lip_shift(x, z), z) for x, z in out]; lo = [V(-x, d + lip_shift(x, z), z) for x, z in out]
            lipR, lipL = [R[-1]] + ro + [fb[0]], [L[-1]] + lo + [fbl[0]]
            half_r, half_l = R + ro + fb, L + lo + fbl
        else:
            w = tab(FORE, min(d, 7.4))[0]; xs = min(.42, .5 * w) if d > CAN_B + 1e-6 else g["half_width"](Y(d))
            top = [xs * k / NTC for k in range(NTC + 1)] + [xs + (w - xs) * k / NTO for k in range(1, NTO + 1)]
            shelf, side = mid_outer(d); x0 = side[-1][0]
            low = [x0 * (1 - k / (NBO + KB - 1)) for k in range(1, NBO + KB)]
            k = ease(INLET, 7.0, d)                          # the belly grows out of the forebody contour: no ledge, no slot
            low = [((1 - k) * p[0] + k * x, (1 - k) * p[1] + k * lower_z(x, d)) for x, p in zip(low, low0)]
            pts = [(x, upper_z(x, d)) for x in top] + shelf + side + low
            # the first rings follow the raked lip so the skin does not fold behind it
            sh = (lambda x, z: d + lip_shift(x, z) * max(0.0, 1 - (d - INLET) / 2.6) ** 1.3 * (ease(w * .72, w, x) if z > 0 else 1.0))
            half_r = [V(x, sh(x, z), z) for x, z in pts]; half_l = [half_r[0]] + [V(-x, sh(x, z), z) for x, z in pts[1:-1]] + [half_r[-1]]
        mids.append((half_r, half_l))
    for (ar, al), (br, bl) in zip(mids, mids[1:]):
        for k in range(len(ar) - 1):
            bm.faces.new((ar[k], ar[k + 1], br[k + 1], br[k])); bm.faces.new((al[k], bl[k], bl[k + 1], al[k + 1]))
    r, l = mids[-1]; dark_end = bm.faces.new(r + list(reversed(l[1:-1])))
    # inlet ducts: thin lip, dark tunnel; the inner wall follows the forebody flank at 9 cm (boundary-layer gap)
    for lip, s in ((lipR, 1), (lipL, -1)):
        flank = [front[k] if s > 0 else front[(n - k) % n] for k in range(nt - 1, nt + nl - KB + 1)]   # chine .. belly
        wall = [Vector((v.co.x + s * .09, 0, v.co.z - .02)) for v in reversed(flank[1:-1])]
        c = Vector((s * 1.28, 0, -.38)); inner = []
        for depth, shrink in ((.02, .035), (.40, .12), (1.7, .16)):
            ring = []
            for i, v in enumerate(lip):
                q = Vector((v.co.x - c.x, 0, v.co.z - c.z)); m = max(q.length, 1e-3); p = c + q * (1 - shrink / m)
                if i in (0, len(lip) - 1): p = Vector((v.co.x + s * .09, 0, v.co.z + (-.045 if i == 0 else .03)))
                ring.append(V(p.x, v.co.y - Y(0) + depth, p.z))
            inner.append(ring + [V(p.x, INLET + depth, p.z) for p in wall])
        m = len(lip); start = [bm.verts.new(v.co) for v in lip]
        for k in range(m - 1): bm.faces.new((start[k], start[k + 1], inner[0][k + 1], inner[0][k]))
        M = len(inner[0])
        for a, b in zip(inner, inner[1:]):
            for k in range(M): dark.add(bm.faces.new((a[k], a[(k + 1) % M], b[(k + 1) % M], b[k])))
        dark.add(bm.faces.new(inner[-1]))
        back = [V(v.co.x * 1.02, INLET + 1.7, v.co.z) for v in flank]                                # the flank runs on inside
        for k in range(len(flank) - 1): dark.add(bm.faces.new((flank[k], flank[k + 1], back[k + 1], back[k])))
    bm.normal_update()
    for f in bm.faces:                                       # outward faces: compare with the direction from the local axis
        cc = f.calc_center_median(); d = cc.y - Y(0)
        if f in dark: continue
        ref = Vector((cc.x, 0, cc.z - (tab(FORE, max(d, .1))[1] if d < 1.6 else .0 if d < INLET else -.2)))   # the nose axis droops
        if d > BODY_END - .1 and abs(f.normal.y) > .9: ref = Vector((0, 1, 0))
        if d < .11: ref = Vector((cc.x, -.3, cc.z + .155))
        if (len(f.verts) == 4 or d < .11) and f.normal.dot(ref) < 0 and abs(f.normal.y) < .95: f.normal_flip()
    for f in dark:                                           # tunnel: visible from inside
        cc = f.calc_center_median(); s = 1 if cc.x > 0 else -1; ref = Vector((s * 1.28, cc.y - .8, -.38)) - cc
        if f.normal.dot(ref) < 0: f.normal_flip()
    kill = [f for f in bm.faces if f not in dark and len(f.verts) == 4 and all(Y(TF) - 1e-4 <= v.co.y <= Y(TB) + 1e-4 for v in f.verts)
            and all(abs(v.co.x) <= g["half_width"](v.co.y) + 1e-4 and v.co.z >= g["sill_z"](v.co.y) - 1e-3 for v in f.verts)]
    for f in dark | {dark_end}: f[layer] = 1
    count = len(kill); bmesh.ops.delete(bm, geom=kill, context="FACES")
    bmesh.ops.remove_doubles(bm, verts=[v for v in bm.verts if abs(v.co.x) < 1e-6], dist=1e-5)
    bm.normal_update(); layer = bm.faces.layers.int["dark"]
    g["box_uv"](bm, lambda f: "dark" if f[layer] else "paint")
    return count


g["build_body"] = build_body

# ------------------------------------------------------------------ panels
def wing_rings(span, s): return [section(x, 0.0, rear(x), w_le(x), w_te(x), w_z(x), w_t(x), s) for x in span]


# stabilators: swept 42 at the front, notched behind the wing trailing edge, pointed trailing edge that ends the aircraft
ST_X0, ST_X1, ST_TIP = 1.97, 2.83, 4.42
def st_le(x): return max(17.19 - (4.42 - x) * .92, w_te(max(x, W_ROOT)) + .10)
def st_te(x): return 18.92 - (ST_X1 - x) * .90 if x < ST_X1 else 18.92 - (x - ST_X1) * .34


# fins
g["FIN_CANT"] = math.radians(28)
g["FIN_X"], g["FIN_Z"], g["FIN_H"] = 1.50, 0.36, 2.89      # tip 5.08 m above the wheels
RUD_H0, RUD_H1, RUD_CF = 0.12, 0.91, 0.29
def fin_le(h): return 12.98 + h * 1.35      # both edges swept about 23 degrees in the fin plane
def fin_te(h): return 17.07 - h * 1.30
g["fin_le"], g["fin_te"] = fin_le, fin_te
g["RUD_H0"], g["RUD_H1"], g["RUD_CF"] = RUD_H0, RUD_H1, RUD_CF

NOZ_X, NOZ_Z, NOZ_HINGE_D, NOZZLE_EXIT_D = 0.715, -0.11, 14.93, 16.72
I3 = Matrix.Identity(3)


def build_panels():
    """Every hinged or breakable panel as its own object, named like aircraft 1 so the Unity tooling is shared."""
    out = {}
    fin_section = g["fin_section"]
    for s, tag in ((1, "L"), (-1, "R")):
        out["Jet_Wing_" + tag] = surface_object("Jet_Wing_" + tag, wing_rings([W_ROOT, FLAP0 - .001, FLAP0, 3.4, FOLD_X], s), Vector(), I3)
        x = FOLD_X; c = w_te(x) - w_le(x)
        top = w_z(x) + g["naca"](0.3, w_t(x)) * c
        p0, p1 = Vector((s * x, Y(w_le(x) + .05 * c), top)), Vector((s * x, Y(w_le(x) + (1 - CF) * c), top))
        out["WingFold_" + tag] = surface_object("WingFold_" + tag, wing_rings([FOLD_X + .003, 5.1, AIL1, AIL1 + .001, W_CUT, W_TIP], s), (p0 + p1) / 2, hinge_frame(p0, p1))
        for name, x0, x1 in (("Flap_" + tag, FLAP0 + .008, FOLD_X - .006), ("Aileron_" + tag, FOLD_X + .008, AIL1 - .008)):
            rings = [section(x, 1 - CF + .010, 1.0, w_le(x), w_te(x), w_z(x), w_t(x), s) for x in (x0, (x0 + x1) / 2, x1)]
            hp = [Vector((s * x, Y(w_le(x) + (1 - CF) * (w_te(x) - w_le(x))), w_z(x))) for x in (x0, x1)]
            out[name] = surface_object(name, rings, (hp[0] + hp[1]) / 2, hinge_frame(hp[0], hp[1]))
        xs = [ST_X0, 2.42, 2.76, ST_X1, 3.6, ST_TIP]
        rings = [section(x, 0.0, 1.0, st_le(x), st_te(x), -0.02, 0.042 - .012 * (x - ST_X0) / 2.44, s) for x in xs]
        out["Stabilator_" + tag] = surface_object("Stabilator_" + tag, rings, Vector((s * ST_X0, Y(17.05), -0.02)), I3)
        hs = [-0.13, RUD_H0 - .001, RUD_H0, 0.5, RUD_H1, RUD_H1 + .001, 1.0]
        rings = [fin_section(s, h, 0.0, 1.0 if (h < RUD_H0 or h > RUD_H1) else 1 - RUD_CF) for h in hs]
        out["Jet_Fin_" + tag] = surface_object("Jet_Fin_" + tag, rings, Vector(), I3)
        rings = [fin_section(s, h, 1 - RUD_CF + .010, 1.0) for h in (RUD_H0 + .005, 0.5, RUD_H1 - .005)]
        hp = [fin_point(s, h, fin_le(h) + (1 - RUD_CF) * (fin_te(h) - fin_le(h)), 0) for h in (RUD_H0, RUD_H1)]
        xa = (hp[1] - hp[0]).normalized(); nrm = Vector((s * math.cos(g["FIN_CANT"]), 0, -math.sin(g["FIN_CANT"])))
        xx = (nrm - xa * nrm.dot(xa)).normalized(); yy = xa.cross(xx)
        out["Rudder_" + tag] = surface_object("Rudder_" + tag, rings, (hp[0] + hp[1]) / 2, Matrix((xx, yy, xa)).transposed())
        out["Nozzle_" + tag] = build_nozzle(s, tag)
    return out


def rect(x, d, z, hw, hh, r=0.05, vee=0.0):
    """Rounded-rectangle ring; vee pushes the middle of the top and bottom edges aft (pointed nozzle flaps)."""
    pts = []
    for sx, sz in ((1, 1), (-1, 1), (-1, -1), (1, -1)):
        a, b = (hw - r, hh), (hw, hh - r)
        if sx * sz > 0: a, b = b, a
        for px, pz in (a, b): pts.append((sx * px, sz * pz))
        if (sx, sz) in ((1, 1), (-1, -1)): pts.append((0.0, sz * hh))
    return [Vector((x + px, Y(d + vee * (1 - abs(px) / hw)), z + pz)) for px, pz in pts]


def region_uv(bm, dark, brown):
    g["box_uv"](bm, lambda f: "dark" if f in dark else ("brown" if f in brown else "paint"))


def build_nozzle(s, tag):
    """Two-dimensional vectoring nozzle: moves as one part about a lateral hinge (pitch thrust vectoring)."""
    bm = bmesh.new(); x = s * NOZ_X
    outer = [rect(x, NOZ_HINGE_D - .03, NOZ_Z, .54, .465, .05, -.16), rect(x, 15.70, NOZ_Z, .54, .385), rect(x, NOZZLE_EXIT_D - .34, NOZ_Z, .525, .215, .02, .34)]
    inner = [rect(x, NOZZLE_EXIT_D - .345, NOZ_Z, .50, .190, .02, .32), rect(x, 15.75, NOZ_Z, .48, .27, .03), rect(x, NOZ_HINGE_D + .06, NOZ_Z, .44, .32, .05)]
    vo = [[bm.verts.new(p) for p in r] for r in outer]; vi = [[bm.verts.new(p) for p in r] for r in inner]
    fo = ring_faces(bm, vo, True); lip = ring_faces(bm, [vo[-1], vi[0]], True); fi = ring_faces(bm, vi, True)
    c0 = cap(bm, vo[0]); c1 = cap(bm, vi[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.normal_update()
    piv = Vector((x, Y(NOZ_HINGE_D), NOZ_Z))
    region_uv(bm, set(fi) | {c0, c1}, set(fo) | set(lip))
    for v in bm.verts: v.co -= piv
    me = bpy.data.meshes.new("Nozzle_" + tag); bm.to_mesh(me); bm.free()
    for p in me.polygons: p.use_smooth = True
    me.set_sharp_from_angle(angle=math.radians(30)); me.materials.append(g["PAINT"])
    o = bpy.data.objects.new("Nozzle_" + tag, me); g["FUS"].users_collection[0].objects.link(o)
    o.location = piv; o.parent = g["FUS"]; o.matrix_parent_inverse = g["FUS"].matrix_world.inverted()
    return o


BOOM_X, BOOM_D = 1.285, [BODY_END, 15.30, 15.719, 15.72, 16.4, 16.9, 17.2]


def build_static_aft():
    for s in (1, -1):
        bm = new_part("boom")                             # tail boom: the outer body runs on beside the nozzle and carries fin and stabilator
        rings = []
        for i, d in enumerate(BOOM_D):
            W = 1.93 if i >= 3 else 2.15; xs = [BOOM_X + (W - BOOM_X) * k / 5 for k in range(6)]; k = ease(15.8, 17.2, d) * .83
            f = 1 if i < 3 else 2.15 / 1.93 if i == 3 else 1
            up = [(x, upper_z(min(x * f, 2.15) if i == 3 else x, d)) for x in xs]; lo = [(x, min(skin_low(min(x * f, 2.15) if i == 3 else x, d), upper_z(x, d) - .012)) for x in reversed(xs)]
            rings.append([bm.verts.new((s * x, Y(d + k * (x - BOOM_X)), z)) for x, z in up + lo])
        ring_faces(bm, rings, True); cap(bm, rings[-1]); finish_part(bm)
    bm = new_part("stinger")                              # narrow beam between the nozzles
    P = lambda d, hw, z0, z1: [bm.verts.new((x, Y(d), z)) for x, z in ((-hw, z0), (hw, z0), (hw, z1), (-hw, z1))]
    r = [P(BODY_END - .05, .13, -.40, .40), P(15.5, .13, -.32, .30), P(17.25, .12, -.12, .02), P(17.5, .012, -.07, -.03)]
    ring_faces(bm, r, True); cap(bm, r[-1]); finish_part(bm)


BAY_D0, BAY_D1, BAY_IN, BAY_MID, BAY_OUT = 7.25, 11.15, 0.05, 0.44, 0.84


def side_point(d, t, off):
    """Point on the slab side below the wing root (t 0 at the edge, 1 at the belly corner), off metres outward."""
    P = low_pts(d); a, b = P[0], P[3]; n = Vector((a[1] - b[1], 0, b[0] - a[0])).normalized()
    return Vector((a[0] + (b[0] - a[0]) * t, Y(d), a[1] + (b[1] - a[1]) * t)) + n * off


def build_bay():
    """Main weapon bay: two bays side by side, each with an inner and an outer door; one side bay per flank."""
    out, ds = {}, [BAY_D0 + (BAY_D1 - BAY_D0) * i / 4 for i in range(5)]
    bm = new_part("bay_lining")
    for s in (1, -1):
        v = [[bm.verts.new((s * x, Y(min(max(d, BAY_D0 + .05), BAY_D1 - .05)), lower_z(x, d) - .0015)) for x in (BAY_IN + .02, BAY_OUT - .02)] for d in ds]
        for a, b in zip(v, v[1:]):
            f = bm.faces.new((a[0], a[1], b[1], b[0])); f.normal_update()
            if f.normal.z > 0: f.normal_flip()
        v = [[bm.verts.new(Vector((s, 1, 1)) * side_point(d, t, .0015)) for t in (.30, .74)] for d in (7.75, 8.49, 9.3, 10.35)]
        for a, b in zip(v, v[1:]):
            f = bm.faces.new((a[0], a[1], b[1], b[0])); f.normal_update()
            if f.normal.x * s < 0: f.normal_flip()
    finish_part(bm, "dark", recalc=False)
    for s, tag in ((1, "L"), (-1, "R")):
        for nm, hinge, edge in (("O", BAY_OUT, BAY_MID + .004), ("I", BAY_IN, BAY_MID - .004)):
            rings = [[Vector((s * x, Y(d), lower_z(x, d) - o)) for x, o in ((hinge, .003), (edge, .003), (edge, .018), (hinge, .018))] for d in ds]
            p0, p1 = rings[0][0], rings[-1][0]
            out["BayDoor_" + tag + nm] = surface_object("BayDoor_" + tag + nm, rings, (p0 + p1) / 2, hinge_frame(p0, p1))
        M = Vector((s, 1, 1))
        rings = [[M * side_point(d, t, o) for t, o in ((.28, .003), (.76, .003), (.76, .018), (.28, .018))] for d in (7.7, 8.49, 9.3, 10.4)]
        p0, p1 = rings[0][0], rings[-1][0]
        out["SideBayDoor_" + tag] = surface_object("SideBayDoor_" + tag, rings, (p0 + p1) / 2, hinge_frame(p0, p1))
    return out


# ------------------------------------------------------------------ landing gear: single wheel on every leg, 6.04 m wheelbase, 3.23 m track
GROUND_Z = -2.17                                            # wheels on the ground (was -1.75)
NOSE_AXLE, MAIN_AXLE = Vector((0, Y(6.0), GROUND_Z + .302)), Vector((1.615, Y(12.02), GROUND_Z + .410))
NOSE_R, MAIN_R = .302, .410


def tube(bm, a, b, r0, r1, n=8):
    ax = (b - a).normalized(); u = ax.orthogonal().normalized(); v = ax.cross(u); rings = []
    for p, r in ((a, r0), (b, r1)): rings.append([bm.verts.new(p + (u * math.cos(2 * math.pi * k / n) + v * math.sin(2 * math.pi * k / n)) * r) for k in range(n)])
    f = ring_faces(bm, rings, True); return f + [cap(bm, rings[0]), cap(bm, rings[1])]


def build_gear():
    def leg(name, axle, pivot_z, r, width, side, door):
        o = bpy.data.objects.get(name)
        if o: bpy.data.objects.remove(o)
        bm = bmesh.new(); dark = []; piv = Vector((axle.x, axle.y, pivot_z)); w = Vector((side * (width / 2 + .055), 0, 0)) if side else Vector()
        knee = Vector((axle.x, axle.y, axle.z)) - w
        tube(bm, piv, knee + Vector((0, 0, .34)), .062, .056); tube(bm, knee + Vector((0, 0, .36)), knee + Vector((0, 0, .02)), .040, .040)
        if side: tube(bm, knee, axle, .036, .036)
        else:
            for k in (-1, 1):                                 # fork around the single nose wheel
                a = Vector((k * (width / 2 + .03), axle.y, axle.z)); tube(bm, a, Vector((k * .05, axle.y, axle.z + r + .05)), .022, .028, 6)
            tube(bm, Vector((-(width / 2 + .04), axle.y, axle.z)), Vector((width / 2 + .04, axle.y, axle.z)), .024, .024, 6)
        tube(bm, piv + Vector((0, .02, -.04)), knee + Vector((0, -.42 if not side else .40, .55)), .026, .026, 6)          # drag strut
        prof = [(-.5, .72), (-.5, .90), (-.36, 1.0), (.36, 1.0), (.5, .90), (.5, .72)]; n = 18; rings = []
        for px, pr in prof: rings.append([bm.verts.new((axle.x + px * width, axle.y + math.cos(2 * math.pi * k / n) * r * pr, axle.z + math.sin(2 * math.pi * k / n) * r * pr)) for k in range(n)])
        dark += ring_faces(bm, rings, True)
        for ring, px in ((rings[0], -.40), (rings[-1], .40)):
            hub = bm.verts.new((axle.x + px * width, axle.y, axle.z))
            for k in range(n): bm.faces.new((ring[k], ring[(k + 1) % n], hub))
        pts, t = door; a = [bm.verts.new(p) for p in pts]; b = [bm.verts.new(p + t) for p in pts]; bm.faces.new(a); bm.faces.new(list(reversed(b)))
        for k in range(len(a)): bm.faces.new((a[k], b[k], b[(k + 1) % len(a)], a[(k + 1) % len(a)]))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.normal_update(); D = set(dark)
        g["box_uv"](bm, lambda f: "dark" if f in D else "paint")
        for v in bm.verts: v.co -= piv
        me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
        for p in me.polygons: p.use_smooth = True
        me.set_sharp_from_angle(angle=math.radians(35)); me.materials.append(g["PAINT"])
        o = bpy.data.objects.new(name, me); g["FUS"].users_collection[0].objects.link(o); o.location = piv
        o.parent = g["FUS"]; o.matrix_parent_inverse = g["FUS"].matrix_world.inverted()
    y = NOSE_AXLE.y
    leg("Gear_Nose", NOSE_AXLE, -.47, NOSE_R, .20, 0, ([Vector((-.17, y - .55, -.90)), Vector((-.17, y + .30, -.90)), Vector((-.21, y + .12, -1.36)), Vector((-.21, y - .38, -1.36))], Vector((-.012, 0, 0))))
    for s, tag in ((1, "L"), (-1, "R")):
        ax = Vector((s * MAIN_AXLE.x, MAIN_AXLE.y, MAIN_AXLE.z)); x = ax.x + s * .20; y = ax.y
        leg("Gear_Main_" + tag, ax, -.42, MAIN_R, .27, s, ([Vector((x, y - .62, -.48)), Vector((x, y + .58, -.48)), Vector((x + s * .06, y + .34, -1.22)), Vector((x + s * .06, y, -1.36)), Vector((x + s * .06, y - .40, -1.22))], Vector((s * .012, 0, 0))))


def build_canopy():
    """One-piece frameless transparency: no bow, slim sill rail only."""
    for n in ("Jet_Canopy", "Jet_Windscreen", "Jet_Cockpit"):
        o = bpy.data.objects.get(n)
        if o: bpy.data.objects.remove(o)
    hinge = Vector((0.0, Y_B - 0.05, g["sill_z"](Y_B - 0.05) + 0.04))
    cn = g["loft_glass"]("Jet_Canopy", Y_F, Y_B, 36, False, False, hinge)
    for side in (0, g["NTH"]):
        g["band"](cn, [g["can_section"](Y_F + (Y_B - Y_F) * i / 18)[side] for i in range(19)], Vector((0, 0, 1)), 0.012, 0.007, 0.007)
    return cn


def split_sections():
    """Nose and tail become objects of their own (they can break off); dark torn bulkheads close both sides of a cut."""
    FUS = g["FUS"]
    for name, test, cut in (("Jet_Nose", lambda d: d < CUT_NOSE, CUT_NOSE), ("Jet_Tail", lambda d: d > CUT_TAIL, CUT_TAIL)):
        o = bpy.data.objects.get(name)
        if o: bpy.data.objects.remove(o)
        for keep in (True, False):
            bm = bmesh.new(); bm.from_mesh(FUS.data)
            sel = [f for f in bm.faces if test(f.calc_center_median().y - Y(0)) != keep]
            bmesh.ops.delete(bm, geom=sel, context="FACES")
            edges = [e for e in bm.edges if e.is_boundary and all(abs(v.co.y - Y(cut)) < 2e-3 for v in e.verts)]
            uv = bm.loops.layers.uv.active; r = bmesh.ops.holes_fill(bm, edges=edges, sides=0); (cu, cv), s = g["REGION"]["dark"]
            for f in r["faces"]:
                f.normal_update(); want = (1 if keep == (name == "Jet_Nose") else -1)
                if f.normal.y * want < 0: f.normal_flip()
                for l in f.loops: l[uv].uv = (cu, cv)
            me = bpy.data.meshes.new(name if keep else "Jet_Fuselage"); bm.to_mesh(me); bm.free(); me.materials.append(g["PAINT"])
            for p in me.polygons: p.use_smooth = True
            me.set_sharp_from_angle(angle=math.radians(24))
            if keep:
                o = bpy.data.objects.new(name, me); FUS.users_collection[0].objects.link(o); o.parent = FUS; o.matrix_parent_inverse = FUS.matrix_world.inverted()
            else: rest = me
        FUS.data = rest


def rebuild():
    PARTS = g["PARTS"]; PARTS.clear()
    FUS = g["FUS"] = bpy.data.objects["Jet_Fuselage"]
    g["PAINT"], g["GLASS"] = bpy.data.materials["Jet_Paint"], bpy.data.materials["Jet_Glass"]
    drop = set(g["SURFACES"]) | set(g["BREAKABLE_PARTS"]) | {"WingtipRail_L", "WingtipRail_R", "Nozzle_L", "Nozzle_R", "BayDoor_L", "BayDoor_R", "Jet_Cockpit", "Jet_Nose", "Jet_Tail"} | {k + t for t in "LR" for k in ("SideBayDoor_",)} | {"BayDoor_" + t + k for t in "LR" for k in "OI"}
    for n in drop:
        o = bpy.data.objects.get(n)
        if o: bpy.data.objects.remove(o)
    col = bpy.data.collections.get("CockpitAssembly")     # the cockpit is shared and exported from aircraft 1's file
    if col:
        for o in list(col.all_objects): bpy.data.objects.remove(o)
        bpy.data.collections.remove(col)
    deleted = build_body(); build_static_aft(); build_gear()
    panels = build_panels(); panels.update(build_bay())
    bm = bmesh.new()
    for name, part in PARTS:
        tmp = bpy.data.meshes.new("tmp"); part.to_mesh(tmp); part.free(); bm.from_mesh(tmp); bpy.data.meshes.remove(tmp)
    PARTS.clear()
    me = bpy.data.meshes.new("Jet_Fuselage"); bm.to_mesh(me); bm.free()
    me.materials.append(g["PAINT"])
    for p in me.polygons: p.use_smooth = True
    me.set_sharp_from_angle(angle=math.radians(28))
    FUS.data = me
    for md in list(FUS.modifiers): FUS.modifiers.remove(md)
    split_sections()
    build_canopy()
    bpy.context.view_layer.update()
    prof = [{"y": round(Y_F + (Y_B - Y_F) * i / 40, 4), "w": round(g["half_width"](Y_F + (Y_B - Y_F) * i / 40), 4),
             "zs": round(g["sill_z"](Y_F + (Y_B - Y_F) * i / 40), 4)} for i in range(41)]
    for p_ in prof: p_["zt"] = round(g["top_z"](p_["y"]), 4)
    json.dump({"eye": [0.0, EY, EZ], "superellipse_exponent": g["E"], "stations": prof}, open(os.path.join(HERE, "canopy_profile.json"), "w"), indent=1)
    sill_delta = 0.0
    tris = {}
    for o in bpy.data.objects:
        if o.type == "MESH": o.data.calc_loop_triangles(); tris[o.name] = len(o.data.loop_triangles)
    mac = lambda a, b, n=20: [sum(v) / n for v in zip(*[(x, w_le(x), w_te(x)) for x in [a + (b - a) * (i + .5) / n for i in range(n)]])]
    layout = {"note": "Blender coords; Unity aircraft-local = (-x, z, -y)", "length": 18.92, "span": 2 * W_TIP,
              "wing_inboard_area": round(sum((w_te(x) - w_le(x)) * (FOLD_X - W_ROOT) / 40 for x in [W_ROOT + (FOLD_X - W_ROOT) * (i + .5) / 40 for i in range(40)]), 2),
              "wing_outboard_area": round(sum((w_te(x) - w_le(x)) * (W_TIP - FOLD_X) / 40 for x in [FOLD_X + (W_TIP - FOLD_X) * (i + .5) / 40 for i in range(40)]), 2),
              "stab_area": round(sum((st_te(x) - st_le(x)) * (ST_TIP - ST_X0) / 40 for x in [ST_X0 + (ST_TIP - ST_X0) * (i + .5) / 40 for i in range(40)]), 2),
              "fin_area": round(sum((fin_te(h) - fin_le(h)) * g["FIN_H"] / 40 for h in [(i + .5) / 40 for i in range(40)]), 2),
              "inboard_mean": mac(W_ROOT, FOLD_X), "outboard_mean": mac(FOLD_X, W_TIP),
              "nozzle": [NOZ_X, round(Y(NOZZLE_EXIT_D), 3), NOZ_Z], "sill_delta_vs_aircraft1": round(sill_delta, 4),
              "tris": tris, "total_tris": sum(tris.values()), "deleted_top_faces": deleted}
    json.dump(layout, open(os.path.join(HERE, "airframe_layout.json"), "w"), indent=1)
    return layout


if __name__ == "__main__":
    info = rebuild()
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "F22Inspired_Airframe.blend"), copy=False)
    print("BUILD_F22", json.dumps(info))
    ns = {}
    os.environ["AEROSIM_RENDER_DIR"] = os.path.join(HERE, "renders")
    p = os.path.join(os.path.dirname(V2), "review_renders.py"); exec(compile(open(p).read(), p, "exec"), ns)
    bpy.context.scene.render.engine = "BLENDER_WORKBENCH"
    bpy.context.scene.display.shading.light = "STUDIO"; bpy.context.scene.display.shading.show_cavity = True
    print("SHOTS", ns["shots"]("geo", ["top", "side", "front", "front34", "rear34"], res=(1200, 675)))
