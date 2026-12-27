"""AeroSim VR cockpit of the F-22A (original model, 2026-12-22). Run live in Aircraft_C_F22/F22Inspired_Airframe.blend, or
    blender.exe -b F22Inspired_Airframe.blend --python build_cockpit_f22.py
Layout and display sizes follow public descriptions of the real aircraft: an 8 x 8 inch primary display in the centre,
three 6.25 inch secondary displays (left, right and below), two 4 x 3 inch up-front displays either side of the
integrated control panel, a wide HUD on the glare shield, side stick on the right console, throttles on the left.
No round instruments. Switch panels, shapes and materials are our own.
HUD after photographs of the real aircraft (2026-12-22d). Second pass (2026-12-22c, user's reference picture): chunky display keys, data
readout beside the keypad, finned vents by the lower display, canopy-sill frames with lightening holes, grab rails,
fuller consoles, near-black finish.

The helper functions, tub, glare shield and panel housing logic come from build_cockpit_v5.py (its functions are executed
into this namespace, without its build), and the names of moving parts are the same (SW_*, GRD_*, LVR_Gear, IND_*,
Stick_Grip, Throttle_Lever, Face_*), so the Unity import wires both cockpits with one piece of code.
Exports Art/Aircraft/F22Inspired/Cockpit/F22_Cockpit.fbx.
"""
import bpy, json, math, os
from mathutils import Vector, Matrix

HERE = r"D:\AeroSimVR\02_Models\Cockpit_Components"
V5 = os.path.join(HERE, "build_cockpit_v5.py")
OUT = r"C:\Users\Mustafa\VRFS\Assets\AeroSimVR\Art\Aircraft\F22Inspired\Cockpit\F22_Cockpit.fbx"
src = open(V5, encoding="utf-8").read()
head, tail = src[:src.index("\nbuild()\n")], None
# 2026-12-24 (user: "the cockpit is too high", with a reference picture): seat, eye and the whole cockpit sit SINK lower in
# the body, and the side walls rise inside the glass (wall_h), so the panel stands between them.
SINK = 0.06
for a, b in (('EYE = Vector(PROFILE["eye"])', f'EYE = Vector(PROFILE["eye"]) - Vector((0, 0, {SINK}))'), (r"Aircraft_B_Fighter\canopy_profile.json", r"Aircraft_C_F22\canopy_profile.json"),
             ("WALL_X = 0.41 ", "WALL_X = 0.415 "), ("CONSOLE_X0, CONSOLE_X1 = 0.245, 0.405", "CONSOLE_X0, CONSOLE_X1 = 0.240, 0.410"),
             ("MAIN_HW = 0.29 ", "MAIN_HW = 0.290 "), ("PANEL_Z = EZ - 0.42 ", "PANEL_Z = EZ - 0.425 "), ("GLARE_Z = PANEL_Z + 0.245", "GLARE_Z = PANEL_Z + 0.238"),
             ("mat(\"Cockpit_", "mat(\"F22Pit_")):
    assert a in head, a
    head = head.replace(a, b)
# 2026-12-25c (user: "the cockpit is too wide"): walls 0.455 -> 0.415 m, consoles 20 -> 17 cm, main panel 0.65 -> 0.58 m,
# displays 10 % smaller, glass 1.11 -> 1.04 m wide at the pilot.
# structure shared with v5's build(): from the tub to the end of the panel housing
b0 = head.index("    # ---------- tub: floor, side walls"); b1 = head.index("    # ---------- main instrument panel ----------")
structure = head[b0:b1]
c = {"__name__": "f22pit"}
exec(compile(head, V5, "exec"), c)
exec(compile("def structure(statics):\n" + structure, V5, "exec"), c)
globals().update({k: v for k, v in c.items() if not k.startswith("__")})

INCH = 0.0254
for k, rgb, rough in (("shell", (.020, .021, .025), .8), ("panel", (.036, .038, .045), .65), ("light", (.12, .125, .14), .6), ("pad", (.012, .012, .014), .95), ("cushion", (.040, .045, .038), .95), ("dark", (.012, .012, .014), .6)):
    m = M[k]; b = m.node_tree.nodes["Principled BSDF"]; b.inputs["Base Color"].default_value = (*rgb, 1); b.inputs["Roughness"].default_value = rough; m.diffuse_color = (*rgb, 1)
b = M["screen"].node_tree.nodes["Principled BSDF"]; b.inputs["Base Color"].default_value = (.004, .005, .007, 1); b.inputs["Emission Strength"].default_value = 0.0; M["screen"].diffuse_color = (.004, .005, .007, 1)
M["key"] = mat("F22Pit_Key", (.135, .142, .162), .55)
M["shellgrey"] = mat("F22Pit_SeatShell", (.10, .105, .112), .6)

def wall_h(y):
    """Height of the side wall above the canopy sill: 17 cm beside the panel, falling to 9 cm behind the seat."""
    P = [(-.80, .170), (-.55, .165), (-.10, .120), (.54, .090)]; d = y - EY
    if d <= P[0][0]: return P[0][1]
    for (a, ha), (b, hb) in zip(P, P[1:]):
        if d <= b: return ha + (hb - ha) * (d - a) / (b - a)
    return P[-1][1]


MAIN_BOT = -0.150                                            # main panel ends above the knees; the lower display hangs below it
LOW_T = math.radians(38)
_low_top = pt(MAIN, 0, MAIN_BOT + .004, -.004)
_lv = Vector((0, -math.sin(LOW_T), math.cos(LOW_T)))
LOW_H, LOW_HW = 0.205, 0.095
LOW = frame(_low_top - _lv * (LOW_H / 2), (-1, 0, 0), _lv)


def display(name, fr, u, v, w, h, plate, keys=True, rim=.017):
    """Flat glass display in a dark bezel with five chunky keys along each side."""
    plate.append(pbox(name + "_bezel", fr, u, v, 0.004, (w + 2 * rim, h + 2 * rim, 0.010), M["shell"], 0.004))
    if keys:
        a, b = .0165, .0115
        for i in range(5):
            t = (i - 2) * w / 5.6
            for du, dv, s in ((t, h / 2 + rim * .52, (a, b)), (t, -h / 2 - rim * .52, (a, b)), (w / 2 + rim * .52, t, (b, a)), (-w / 2 - rim * .52, t, (b, a))):
                plate.append(key(f"{name}_k{i}{du:.3f}{dv:.3f}", fr, u + du, v + dv, 0.009, *s, 0.006))
    return pquad(name + "_Screen", fr, u, v, 0.0094, w, h, M["screen"])


def key(name, fr, u, v, n, w, h, d, m="key"):
    """Push key: a block with a chamfered cap and no hidden bottom (10 faces, 18 triangles)."""
    c = min(w, h) * .16
    vs = [pt(fr, u + su * (w / 2 - i), v + sv * (h / 2 - i), n + z) for z, i in ((0, 0), (d - c, 0), (d, c)) for su, sv in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    f = [(k * 4 + i, k * 4 + (i + 1) % 4, k * 4 + 4 + (i + 1) % 4, k * 4 + 4 + i) for k in (0, 1) for i in range(4)] + [(8, 9, 10, 11)]
    return mesh_raw(name, vs, f, m)


def mesh_raw(name, vs, f, m):
    """Open mesh whose faces are already wound outward."""
    me = bpy.data.meshes.new(name); me.from_pydata([tuple(p) for p in vs], [], f); me.update(); me.materials.append(M[m])
    o = bpy.data.objects.new(name, me); coll().objects.link(o)
    return o


def dial(name, fr, u, v, r, plate, h=.013):
    """Rotary knob with a white pointer line."""
    plate.append(pcyl(name, fr, u, v, h / 2, r, h, M["dark"], 8, bevel=0))
    plate.append(pbox(name + "_p", fr, u, v + r * .45, h, (r * .22, r * .95, .0012), M["white"], 0))


def bat(name, fr, u, v, plate, up=1):
    """Small fixed bat switch (dressing: it has no function)."""
    plate.append(pcyl(name + "_r", fr, u, v, .0025, .0065, .005, M["metal"], 6, bevel=0))
    plate.append(mesh_obj(name, [pt(fr, u + a, v + b + up * (.006 if n > .01 else 0), n) for n in (.004, .021) for a, b in ((-.002, -.002), (.002, -.002), (.002, .002), (-.002, .002))],
                          [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], M["metal"]))


def disc(name, c, r, xn, m, n=12):
    """Flat disc on a side wall, facing the cabin (normal along x)."""
    ps = [Vector((c[0], c[1] + r * math.cos(2 * math.pi * i / n), c[2] + r * math.sin(2 * math.pi * i / n))) for i in range(n)]
    return mesh_raw(name, ps if xn > 0 else ps[::-1], [tuple(range(n))], m)


def tube(name, path, r, m, sides=6):
    """Bent tube along a list of points, closed at the ends."""
    P = [Vector(p) for p in path]; vs = []; f = []
    for i, p in enumerate(P):
        d = (P[min(i + 1, len(P) - 1)] - P[max(i - 1, 0)]).normalized(); a = d.cross(Vector((0, 0, 1)));  a = (a if a.length > .1 else d.cross(Vector((0, 1, 0)))).normalized(); b = d.cross(a)
        vs += [p + (a * math.cos(2 * math.pi * k / sides) + b * math.sin(2 * math.pi * k / sides)) * r for k in range(sides)]
    for i in range(len(P) - 1): f += [(i * sides + k, i * sides + (k + 1) % sides, (i + 1) * sides + (k + 1) % sides, (i + 1) * sides + k) for k in range(sides)]
    f += [tuple(range(sides)), tuple(range((len(P) - 1) * sides, len(P) * sides))]
    o = mesh_obj(name, vs, f, M[m])
    for q in o.data.polygons: q.use_smooth = len(q.vertices) == 4
    return o


def build():
    for o in list(coll().objects): bpy.data.objects.remove(o)
    root = bpy.data.objects.new("CockpitAssembly", None); coll().objects.link(root)
    movers, statics, faces, lamps, screens = [], [], [], [], []
    structure(statics)

    # ---------- main panel: PMFD in the middle, a secondary display each side, up-front row above ----------
    ph = MAIN_VT - MAIN_BOT; vc = (MAIN_VT + MAIN_BOT) / 2
    ip = [pbox("ip_body", MAIN, 0, vc, -0.035, (2 * MAIN_HW, ph, 0.07), M["panel"], 0.005)]
    faces.append(pquad("Face_Main", MAIN, 0, vc, 0.0008, 2 * MAIN_HW, ph, M["panel"]))
    P, Q = 7.2 * INCH, 5.6 * INCH                              # real glass 8 and 6.25 in, taken in with the narrower panel
    screens.append(display("PMFD", MAIN, 0, -0.027, P, P, ip))
    for tag, s in (("L", -1), ("R", 1)): screens.append(display("SMFD_" + tag, MAIN, s * .1985, -0.027, Q, Q, ip))
    # up-front row: UFD | integrated control panel | UFD
    for tag, s in (("L", -1), ("R", 1)):
        screens.append(display("UFD_" + tag, MAIN, s * .1985, 0.148, 4 * INCH, 3 * INCH, ip, keys=False, rim=.010))
        dial("ufd_knob" + tag, MAIN, s * .2740, 0.118, .0085, ip)
        ip.append(key("ufd_key" + tag, MAIN, s * .2740, 0.150, 0, .022, .013, .007, "stripe" if s > 0 else "key"))
        ip.append(key("ufd_key2" + tag, MAIN, s * .2740, 0.172, 0, .022, .013, .007))
    for s in (-1, 1):                                          # screw heads and a seam under the side displays
        for u in (.126, .272): ip.append(pcyl(f"screw{s}{u}", MAIN, s * u, -0.138, .001, .004, .003, M["metal"], 6, bevel=0))
        ip.append(pbox(f"seam{s}", MAIN, s * .1985, -0.138, .0005, (.120, .002, .002), M["dark"], 0))
    statics.append(join("Cockpit_InstrumentPanel", ip))

    # ---------- integrated control panel: keypad, option keys, power switches ----------
    ICP = frame(pt(MAIN, 0, 0.150, 0.026), (-1, 0, 0), (0, -math.sin(math.radians(28)), math.cos(math.radians(28))))
    up = [pbox("icp_body", ICP, 0, 0, -0.022, (0.262, 0.108, 0.044), M["panel"], 0.006)]
    faces.append(pquad("Face_Upfront", ICP, 0, 0, 0.0008, 0.262, 0.108, M["panel"]))
    for k in range(9): up.append(key(f"icp_t{k}", ICP, (k - 4) * .0178, 0.0455, 0, .0145, .0100, .006))
    for r in range(4):
        for k in range(3): up.append(key(f"icp_n{r}{k}", ICP, -0.066 + k * .0185, 0.0265 - r * .0178, 0, .0155, .0145, .007, "light"))
    up.append(pbox("icp_readout", ICP, 0.0345, 0.000, 0.001, (.090, .076, .004), M["shell"], 0.002))
    screens.append(pquad("Readout_Screen", ICP, 0.0345, 0.000, 0.0034, .082, .068, M["screen"]))
    movers.append(ptoggle("SW_HudPower", ICP, -0.100, 0.010, up, M["white"], .85)); movers.append(ptoggle("SW_MfdPower", ICP, 0.100, 0.010, up, M["white"], .85))
    lamps += [plamp("IND_HudPower", ICP, -0.100, 0.040, 0.0045), plamp("IND_MfdPower", ICP, 0.100, 0.040, 0.0045)]
    statics.append(join("Panel_Upfront", up)); statics += screens

    # ---------- lower secondary display between the knees ----------
    lp = [pbox("low_body", LOW, 0, 0, -0.03, (2 * LOW_HW, LOW_H, 0.06), M["panel"], 0.006)]
    faces.append(pquad("Face_Pedestal", LOW, 0, 0, 0.0008, 2 * LOW_HW, LOW_H, M["panel"]))
    screens.append(display("SMFD_C", LOW, 0, 0.004, Q, Q, lp)); statics.append(screens[-1])
    foot = pt(LOW, 0, -LOW_H / 2, -0.03)
    for s in (-1, 1):                                          # finned cooling vents either side of the lower display
        u = s * (LOW_HW + .024); lp.append(pbox(f"vent{s}", LOW, u, .040, -.030, (.040, .130, .030), M["dark"], 0.003))
        for k in range(8): lp.append(pbox(f"fin{s}{k}", LOW, u, -.016 + k * .016, -.013, (.036, .0055, .010), M["panel"], 0))
    lp.append(box("ped_foot", (0, foot.y - .05, (foot.z + FLOOR_Z) / 2), (.15, .09, foot.z - FLOOR_Z + .02), M["shell"], 0.01))
    statics.append(join("Panel_Pedestal", lp))

    # ---------- HUD, after photographs of the real aircraft (2026-12-22d) ----------
    # One barrel-shaped combiner leaning back toward the pilot, held between two deep side brackets (long foot on the deck,
    # pinched neck), with a thick rubber buffer strip wrapped over its top. The projector lens lies in the deck behind it.
    GHW, TILT_H = 0.138, math.radians(63); yb, z0 = EY - 0.862, GLARE_Z + 0.003; H = EZ + 0.062 - z0      # foot of the glass, its height
    GY = lambda h: yb + H * h / math.tan(TILT_H)
    SIDE = [(.77, 0), (.86, .08), (.905, .13), (.945, .20), (.972, .28), (.995, .42), (1, .54), (.985, .66), (.96, .74), (.932, .80), (.90, .86)]     # glass edge: x / GHW, height / H
    CROWN = [(.83, .912), (.69, .950), (.48, .977), (.24, .993), (0, 1)]
    ring0 = SIDE + CROWN; ext = [ring0[0]] + ring0 + [(-CROWN[-2][0], CROWN[-2][1])]; dense = []           # round the upper corners off with curve midpoints
    for i, q in enumerate(ring0[:-1]):
        a0, b0, c0, d0 = ext[i:i + 4]; dense.append(q)
        if q[1] >= .66: dense.append(tuple((9 * (b0[k] + c0[k]) - a0[k] - d0[k]) / 16 for k in (0, 1)))
    dense.append(ring0[-1]); SIDE = [q for q in dense if q[1] <= .861]; CROWN = [q for q in dense if q[1] > .861]
    PROF = [(0, .164, .012), (.05, .138, .012), (.11, .114, .014), (.20, .090, .022), (.28, .076, .028), (.45, .052, .033), (.62, .039, .033), (.66, .038, .035), (.74, .035, .046), (.80, .032, .056), (.86, .030, .058), (.95, .027, .045), (1, .025, .034)]   # height, depth behind and ahead of the glass
    def depth(h):
        for (a, b0, f0), (b, b1, f1) in zip(PROF, PROF[1:]):
            if h <= b: t = (h - a) / (b - a); return b0 + (b1 - b0) * t, f0 + (f1 - f0) * t
        return PROF[-1][1:]
    def edge_x(h):
        for (x0, a), (x1, b) in zip(SIDE, SIDE[1:]):
            if h <= b: return x0 + (x1 - x0) * (h - a) / (b - a)
        return SIDE[-1][0]
    def section(x, h, s, grow, rim):
        """Cross-section of bracket or strip at one point of the glass edge: five points from the front inner lip round the outside."""
        back, fwd = depth(h); xg, zg, y = x * GHW, z0 + H * h, GY(h)
        k = max(0, min(1, (h - .74) / .26))                      # 0 on the sides, 1 at the crown: which way "outward" points
        a = k * math.pi / 2 if x > 0 else math.pi / 2
        xo = max(xg + rim * math.cos(a), (GHW + .012) * (1 if h < .60 else 0)) + grow * math.cos(a); zo = zg + (rim * .8 + grow) * math.sin(a)
        back += grow * 1.5; fwd += grow * 1.5; drop = .45 * fwd * k
        thin = lambda t: (xo + (xg - xo) * t, zo + (zg - zo) * t)
        d = thin(min(.9, .010 / max(.010, math.hypot(xo - xg, zo - zg))) if h < .60 else .55)
        xg -= grow * .45 * math.cos(a); zg -= grow * .45 * math.sin(a)          # the strip laps over the bracket's inner face too
        return [Vector((s * xg, y - fwd * .30, zg)), Vector((s * (xo - .002), y - fwd, zo - drop)), Vector((s * xo, y + back, zo)), Vector((s * d[0], y + back, d[1])), Vector((s * xg, y + .006, zg))]
    def loft(name, secs, m):
        n = len(secs[0]); vs = [v for q in secs for v in q]
        f = [(i * n + k, i * n + (k + 1) % n, (i + 1) * n + (k + 1) % n, (i + 1) * n + k) for i in range(len(secs) - 1) for k in range(n)] + [tuple(range(n)), tuple(range((len(secs) - 1) * n, len(secs) * n))]
        o = mesh_obj(name, vs, f, M[m]); o.data.polygons.foreach_set("use_smooth", [True] * len(o.data.polygons)); o.data.set_sharp_from_angle(angle=math.radians(35)); return o
    ya, yf = EY - 0.694, EY - 0.900; zt = GLARE_Z + 0.004
    hv = [Vector(q) for q in ((-GHW - .028, ya, zt - .03), (GHW + .028, ya, zt - .03), (GHW + .028, ya, zt), (-GHW - .028, ya, zt), (-GHW - .018, yf, zt - .04), (GHW + .018, yf, zt - .04), (GHW + .018, yf, zt), (-GHW - .018, yf, zt))]
    parts = [finish(mesh_obj("hud_housing", hv, [(0, 1, 2, 3), (5, 4, 7, 6), (4, 0, 3, 7), (1, 5, 6, 2), (3, 2, 6, 7), (4, 5, 1, 0)], M["shell"]), M["shell"], 0.004)]
    ly = (EY - .838 + EY - .712) / 2                            # projector lens in a shallow tray between the brackets
    LW = GHW - .027; parts.append(box("hud_lens", (0, ly, zt + .0006), (2 * LW, .112, .002), M["lens"], 0))
    for q, d in (((0, ly - .060, zt + .003), (2 * LW + .020, .008, .008)), ((0, ly + .060, zt + .003), (2 * LW + .020, .008, .008)), ((LW + .006, ly, zt + .003), (.010, .112, .008)), ((-LW - .006, ly, zt + .003), (.010, .112, .008))): parts.append(box("hud_tray", q, d, M["pad"], 0))
    for s in (-1, 1):
        hs = [(h, h) for h in (0, .025, .05, .08, .11, .155, .20, .28, .36)] + [(.41, .45), (.45, .54), (.48, .61), (.50, .665)]      # top cut on the same slant as the strip
        parts.append(loft(f"hud_bracket{s}", [section(edge_x(a), a, s, 0, .012)[:2] + section(edge_x(b), b, s, 0, .012)[2:] for a, b in hs], "panel"))
        parts.append(box(f"hud_foot{s}", (s * (GHW * .77 + .008), yb + .026, z0 + .008), (.020, .050, .020), M["pad"], 0.003))      # clamp block at the foot of the glass
        for q in (.030, .125): parts.append(cyl(f"hud_bolt{s}{q}", (s * (GHW + .0125), yb + q, z0 + .016), .0045, .004, M["metal"], axis="X", verts=6, bevel=0))
    # the strip's lower end is cut on a slant: front edge lower than the back edge
    def strip_sec(hf, hb, s): return section(edge_x(hf), hf, s, .0022, .0115)[:2] + section(edge_x(hb), hb, s, .0022, .0115)[2:]
    low = [(.43, .64), (.52, .67), (.61, .705), (.70, .75), (.78, .80), (.82, .83), (.86, .86)]
    parts.append(loft("hud_strip", [strip_sec(a, b, 1) for a, b in low] + [section(x, h, 1, .0022, .0115) for x, h in CROWN] + [section(x, h, -1, .0022, .0115) for x, h in CROWN[-2::-1]] + [strip_sec(a, b, -1) for a, b in low[::-1]], "pad"))
    statics.append(join("HUD_Frame", parts))
    ring = SIDE + CROWN; ring = [(x, h) for x, h in ring] + [(-x, h) for x, h in ring[-2::-1]]
    GP = lambda off: [Vector((x * GHW, GY(h) - off, z0 + H * h)) for x, h in ring]
    face = tuple(range(len(ring))); nrm = (GP(0)[5] - GP(0)[0]).cross(GP(0)[12] - GP(0)[0]); face = face if nrm.y < 0 else face[::-1]      # faces the nose
    statics.append(mesh_raw("HUD_Glass", GP(0), [face], "glass")); statics.append(mesh_raw("HUD_Coating", GP(.0012), [face], "glass"))
    gc = Vector((0, GY(.5), z0 + H * .5)); GHH = H / 2 / math.sin(TILT_H)

    # ---------- left side face: landing gear handle and its lights, park brake, nose-wheel steering ----------
    lw = [wing_body("lw_body", WING_L, M["panel"])]
    faces.append(pquad("Face_LeftWing", WING_L, 0, WING_V0, 0.0008, 2 * WING_HW, WING_H, M["panel"]))
    # FLAPS (outboard: UP / 1/2 / FULL; the gear handle also moves it) and LDG GEAR, side by side (2026-12-25)
    GU, FU = 0.029, -0.033
    for nm, u in (("gear", GU), ("flap", FU)):
        lw.append(pbox(nm + "_plate", WING_L, u, 0.055, 0.002, (0.034, 0.150, 0.003), M["shell"], 0.001))
        lw.append(pbox(nm + "_slot", WING_L, u, 0.055, 0.004, (0.014, 0.126, 0.004), M["dark"], 0.001))
    flap = join("LVR_Flaps", [pbox("fl_arm", WING_L, FU, 0.110, 0.018, (0.010, 0.010, 0.034), M["metal"], 0.002),
                              pbox("fl_knob", WING_L, FU, 0.110, 0.041, (0.032, 0.014, 0.020), M["stripe"], 0.004)])
    movers.append(origin_at(flap, pt(WING_L, FU, 0.110, 0.004)))
    gear = join("LVR_Gear", [pbox("gl_arm", WING_L, GU, -0.005, 0.018, (0.010, 0.010, 0.034), M["metal"], 0.002),
                             pcyl("gl_wheel", WING_L, GU, -0.005, 0.046, 0.0165, 0.015, M["white"], 16, axis="V")])
    movers.append(origin_at(gear, pt(WING_L, GU, -0.005, 0.004)))
    lamps += [psquare("IND_GearNose", WING_L, GU, 0.168, .012), psquare("IND_GearLeft", WING_L, GU - 0.016, 0.151, .012), psquare("IND_GearRight", WING_L, GU + 0.016, 0.151, .012)]
    lv0 = WING_VB + .050
    movers.append(ptoggle("SW_BrakeLock", WING_L, 0.024, lv0, lw, M["stripe"], .85)); lamps.append(plamp("IND_BrakeLock", WING_L, 0.024, lv0 + .036, .0045))
    nws = pcyl("BTN_NWS", WING_L, -0.024, lv0, 0.010, 0.011, 0.012, M["key"], 12); lw.append(pcyl("nws_ring", WING_L, -0.024, lv0, 0.003, 0.016, 0.005, M["metal"], 12))
    movers.append(origin_at(nws, pt(WING_L, -0.024, lv0, 0.004))); lamps.append(plamp("IND_NWS", WING_L, -0.024, lv0 + .036, .0045))
    statics.append(join("Panel_LeftWing", lw))

    # ---------- right side face: engines under covers, battery, APU ----------
    rw = [wing_body("rw_body", WING_R, M["panel"])]
    faces.append(pquad("Face_RightWing", WING_R, 0, WING_V0, 0.0008, 2 * WING_HW, WING_H, M["panel"]))
    ve, vb = 0.118, 0.012
    for nm, u in (("Eng1", -0.027), ("Eng2", 0.027)):
        movers.append(ptoggle("SW_" + nm, WING_R, u, ve, rw, M["metal"], 0.9)); movers.append(pguard("GRD_" + nm, WING_R, u, ve, True))
        lamps.append(plamp("IND_" + nm, WING_R, u, ve - .062))
    rw.append(pbox("batt_plate", WING_R, -0.027, vb, 0.003, (0.038, 0.040, 0.003), M["stripe"], 0.001))
    movers.append(ptoggle("SW_Battery", WING_R, -0.027, vb, rw, M["white"], 0.85)); movers.append(ptoggle("SW_APU", WING_R, 0.027, vb, rw, M["metal"], 0.85))
    lamps += [plamp("IND_Battery", WING_R, -0.027, vb - .045), plamp("IND_APU", WING_R, 0.027, vb - .045)]
    statics.append(join("Panel_RightWing", rw))

    # ---------- right side wall: canopy switch ----------
    SR = frame((-(WALL_X - 0.026), EY - 0.50, CONSOLE_Z + 0.075), (0, 1, 0), (0, 0, 1))
    sp = [pbox("side_body", SR, 0, 0, -0.008, (SIDE_W, SIDE_H, 0.016), M["panel"], 0.003)]
    faces.append(pquad("Face_RightSide", SR, 0, 0, 0.0008, SIDE_W, SIDE_H, M["panel"]))
    movers.append(ptoggle("SW_Canopy", SR, -0.025, 0.0, sp, M["stripe"], 0.8)); lamps.append(plamp("IND_Canopy", SR, 0.02, -0.018))
    statics.append(join("Panel_RightSide", sp))

    # ---------- consoles ----------
    cw = CONSOLE_X1 - CONSOLE_X0
    for side, sx in (("L", 1), ("R", -1)):
        cx = sx * (CONSOLE_X0 + CONSOLE_X1) / 2
        ps = [box("body", (cx, (CONSOLE_Y0 + CONSOLE_Y1) / 2, (FLOOR_Z + CONSOLE_Z) / 2), (cw, CONSOLE_Y1 - CONSOLE_Y0, CONSOLE_Z - FLOOR_Z), M["shell"], 0.008),
              box("top", (cx, (CONSOLE_Y0 + CONSOLE_Y1) / 2, CONSOLE_Z + 0.004), (cw + .003, CONSOLE_Y1 - CONSOLE_Y0, 0.008), M["panel"], 0.002)]
        CT = lambda x, y: frame((x, y, CONSOLE_Z + .008), (-1, 0, 0), (0, -1, 0))       # u = pilot's right, v = forward
        for j, (y0, ln) in enumerate(((.24, .10), (.36, .10), (.48, .10))):                 # aft panels
            if side == "L" and j == 0: continue                                              # seat rockers, PAUSE and VIEW sit here
            y = EY + y0; ps.append(box(f"plate{j}", (cx, y, CONSOLE_Z + .0095), (cw - .02, ln, .005), M["shell"], 0.002)); F = CT(cx, y); F = (F[0] + F[3] * .004, *F[1:])
            if side == "R" and j == 0: continue                                              # under the armrest
            for k in range(3): dial(f"kn{j}{k}", F, (k - 1) * .048, .022, .0105, ps)
            for k in range(5): (bat if (j + k) % 2 else lambda n, fr, u, v, p: p.append(key(n, fr, u, v, 0, .018, .014, .006)))(f"sw{j}{k}", F, (k - 2) * .030, -.022, ps)
        # sloping panel at the front of the console: keys, dials and bats
        y0, y1 = CONSOLE_Y0 + .004, CONSOLE_Y0 + (.150 if side == "L" else .088); za = CONSOLE_Z + .006; rise = .050 if side == "L" else .034
        x0, x1 = cx - cw / 2 + .006, cx + cw / 2 - .006
        ps.append(finish(mesh_obj("slope", [(x0, y0, za), (x1, y0, za), (x1, y1, za), (x0, y1, za), (x0, y0, za + rise), (x1, y0, za + rise), (x1, y1, za + .004), (x0, y1, za + .004)],
                                  [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], M["panel"]), M["panel"], 0.002))
        SL = frame((cx, (y0 + y1) / 2, za + rise / 2 + .002), (-1, 0, 0), (0, y0 - y1, rise - .004))
        if side == "L":
            ps.append(pbox("s_plate", SL, -.034, .010, .001, (.084, .096, .003), M["shell"], 0.001))
            for r in range(3):
                for k in range(4): ps.append(key(f"s_k{r}{k}", SL, -.061 + k * .018, .040 - r * .017, .002, .0145, .0125, .006))
            # exterior, landing and cockpit light switches (2026-12-22e; three dressing bats before)
            for k, nm in enumerate(("SW_ExtLights", "SW_LandingLight", "SW_CockpitLights")): movers.append(ptoggle(nm, SL, -.062 + k * .034, -.020, ps, M["white"], .75))
            faces.append(pquad("Face_LightPanel", SL, -.028, -.020, .003, .102, .036, M["shell"]))
            for k in range(2): dial(f"s_d{k}", SL, .034, .030 - k * .044, .0145, ps, .016)
            for k in range(3): ps.append(key(f"s_s{k}", SL, .067, .036 - k * .024, 0, .016, .016, .006, "light"))
        else:
            for k in range(4): dial(f"s_d{k}", SL, -.057 + k * .038, .012, .011, ps)
            for k in range(6): ps.append(key(f"s_k{k}", SL, -.058 + k * .0232, -.018, 0, .018, .012, .006))
        statics.append(join("Cockpit_Console" + side, ps))

    # ---------- side stick (right): short force stick with a tall grip, swing-out armrest ----------
    sx, sy, sz = -(CONSOLE_X0 + CONSOLE_X1) / 2, EY - 0.27, CONSOLE_Z
    statics.append(join("Stick_Base", [box("sb", (sx, sy, sz + 0.010), (0.11, 0.13, 0.020), M["shell"], 0.006), cyl("boot", (sx, sy, sz + 0.030), 0.030, 0.026, M["dark"], verts=12, bevel=0.005),
                                       box("arm_pad", (sx, sy + 0.29, sz + 0.042), (0.085, 0.27, 0.034), M["cushion"], 0.012), box("arm_post", (sx - .045, sy + .36, sz + .018), (.018, .05, .036), M["metal"], 0.003)]))
    g0 = 10
    grip = join("Stick_Grip", [cyl("shaft", (sx, sy, sz + 0.055), 0.013, 0.04, M["metal"], verts=10),
        box("palm", (sx, sy + .002, sz + 0.118), (0.040, 0.050, 0.098), M["dark"], 0.015, rot=(-g0, 0, 0)), box("shelf", (sx, sy + .002, sz + 0.074), (0.056, 0.064, 0.010), M["dark"], 0.004, rot=(-g0, 0, 0)),
        box("head", (sx, sy - 0.014, sz + 0.184), (0.056, 0.054, 0.042), M["dark"], 0.013, rot=(-g0 - 8, 0, 0)), box("trigger", (sx, sy - 0.036, sz + 0.138), (0.012, 0.010, 0.030), M["metal"], 0.003, rot=(14, 0, 0)),
        cyl("trim", (sx + .012, sy - 0.006, sz + 0.211), 0.0075, 0.010, M["metal"], verts=8, bevel=0), cyl("pickle", (sx - .014, sy - 0.002, sz + 0.209), 0.006, 0.010, M["red"], verts=8, bevel=0),
        cyl("tms", (sx, sy - .026, sz + 0.212), 0.007, 0.010, M["metal"], verts=8, bevel=0)])
    movers.append(origin_at(grip, (sx, sy, sz + 0.04)))
    # weapon bay switch, ahead of the stick
    rc = [box("rc_plate", (sx, sy - 0.17, CONSOLE_Z + 0.0095), (0.13, 0.085, 0.005), M["shell"], 0.002)]
    x, y = sx, sy - .17
    rc.append(cyl("SW_Wings_ring", (x, y, CONSOLE_Z + 0.014), 0.013, 0.007, M["metal"], verts=12, bevel=0))
    lv = join("SW_Wings", [cyl("w_arm", (x, y, CONSOLE_Z + 0.032), 0.0042, 0.036, M["metal"], verts=8), box("w_cap", (x, y, CONSOLE_Z + 0.053), (0.014, 0.014, 0.011), M["red"], 0.003)])
    origin_at(lv, (x, y, CONSOLE_Z + 0.014)); lv.data.transform(Matrix.Rotation(math.radians(-TOGGLE_REST), 4, "X")); movers.append(lv)
    lamps.append(lamp_flat("IND_Wings", x + .035, y)); statics.append(join("Panel_RightConsole", rc))

    # ---------- throttles (left): two tall slab grips side by side on one lever, 0.24 m travel ----------
    tx, ty, tz = (CONSOLE_X0 + CONSOLE_X1) / 2, EY - 0.10, CONSOLE_Z
    statics.append(join("Throttle_Rail", [box("housing", (tx, ty - 0.115, tz + 0.016), (0.114, 0.40, 0.030), M["shell"], 0.008), box("slot", (tx, ty - 0.12, tz + 0.032), (0.050, 0.34, 0.004), M["dark"], 0.001),
        box("abstop", (tx + .045, ty - 0.215, tz + 0.034), (0.022, 0.004, 0.006), M["stripe"], 0), box("idlestop", (tx + .045, ty + 0.002, tz + 0.034), (0.022, 0.004, 0.006), M["white"], 0)]))
    tp = [box("arm", (tx, ty, tz + 0.058), (0.040, 0.030, 0.056), M["metal"], 0.004, rot=(-6, 0, 0))]
    for k, s in (("L", 1), ("R", -1)):
        tp += [box("grip" + k, (tx + s * .025, ty - 0.010, tz + 0.128), (0.046, 0.074, 0.098), M["dark"], 0.017, rot=(-16, 0, 0)), box("crown" + k, (tx + s * .025, ty - .028, tz + 0.180), (0.044, 0.058, 0.018), M["dark"], 0.008, rot=(-16, 0, 0))]
    tp += [cyl("cursor", (tx - .024, ty - .050, tz + .194), .009, .012, M["metal"], verts=10, bevel=0), box("comm", (tx - .049, ty - .012, tz + .150), (.006, .020, .012), M["key"], 0.001),
           box("flare", (tx - .049, ty - .034, tz + .166), (.006, .014, .012), M["red"], 0.001), box("sb", (tx + .020, ty - .054, tz + .194), (.014, .014, .010), M["key"], 0.002)]
    movers.append(origin_at(join("Throttle_Lever", tp), (tx, ty, tz + 0.04)))

    strip = []
    for k in range(7):                                          # keys and dials either side of the throttle quadrant
        F = frame((tx, EY + .035 - k * .050, CONSOLE_Z + .008), (-1, 0, 0), (0, -1, 0))
        if k % 3 == 1: dial(f"o_d{k}", F, -.068, 0, .009, strip)
        else: strip.append(key(f"o_k{k}", F, -.068, 0, 0, .018, .026, .006))
        strip.append(key(f"i_k{k}", F, .073, 0, 0, .018, .022, .006, "light" if k in (2, 5) else "key"))
    statics.append(join("Panel_ThrottleStrips", strip))

    # ---------- canopy sill: a raised frame with lightening holes on each side, grab rail on its inner face ----------
    SZ0 = .008                                                  # foot of the frame above the sill
    for side, s in (("L", 1), ("R", -1)):
        ysl = [EY - .80 + 1.34 * i / 18 for i in range(19)]; vs, f, ps = [], [], []
        X = lambda y, z, off: s * (canopy_x(y, z) - off)
        for i, y in enumerate(ysl):
            zs = prof(y)[1]; zt_ = zs + wall_h(y)
            vs += [(X(y, zt_, .024), y, zs + SZ0), (X(y, zt_, .026), y, zt_ - .008), (X(y, zt_, .021), y, zt_), (X(y, zt_, .008), y, zt_), (X(y, zt_, .008), y, zs + SZ0)]
        for i in range(len(ysl) - 1): f += [(5 * i + k, 5 * i + (k + 1) % 5, 5 * i + 5 + (k + 1) % 5, 5 * i + 5 + k) for k in range(5)]
        f += [(0, 1, 2, 3, 4), tuple(5 * len(ysl) - 5 + k for k in range(5))]
        ps.append(mesh_obj("sill", vs, f, M["panel"]))
        for k in range(9):
            y = EY - .52 + k * .118; zs = prof(y)[1]; h = wall_h(y); z = zs + SZ0 + (h - SZ0) * .5; x = X(y, zs + h, .0255); r0 = h * .30
            ps.append(disc(f"rim{k}", (x - s * .0008, y, z), r0 + .004, -s, "light", 18)); ps.append(disc(f"hole{k}", (x - s * .0016, y, z), r0, -s, "dark", 18))
        y0, y1 = (EY - .42, EY + .02) if side == "R" else (EY - .46, EY - .12)
        r_ = lambda y, off, dz: (X(y, prof(y)[1] + wall_h(y), .024 + off), y, prof(y)[1] + wall_h(y) + dz)
        ps.append(tube("rail", [r_(y0, -.008, -.020), r_(y0 + .015, .022, -.014), r_(y0 + .045, .040, -.004), r_((y0 + y1) / 2, .044, .002), r_(y1 - .045, .040, -.004), r_(y1 - .015, .022, -.014), r_(y1, -.008, -.020)], .0085, "dark"))
        statics.append(join("Cockpit_Sill" + side, ps))

    # ---------- side walls below the sill: ribs, two cable runs with clips, oxygen hose to the seat (2026-12-24) ----------
    for side, s in (("L", 1), ("R", -1)):
        wx = WALL_X - .001; ps = []
        for k in range(9):
            y = EY - .40 + k * .115; zt_ = prof(y)[1] - .034; zb = CONSOLE_Z + .004
            if side == "R" and abs(y - (EY - .50)) < SIDE_W / 2 + .02: continue
            ps.append(box(f"rib{k}", (s * (wx - .005), y, (zt_ + zb) / 2), (.010, .016, zt_ - zb), M["panel"], .002))
        for j, (z, r) in enumerate(((.030, .0065), (.052, .0045))):
            ps.append(tube(f"cable{j}", [(s * (wx - .012), EY - .36 + i * .148, CONSOLE_Z + z + .002 * (i % 2)) for i in range(7)], r, "dark" if j else "key", 8))
        for k in range(4): ps.append(box(f"clip{k}", (s * (wx - .011), EY - .34 + k * .23, CONSOLE_Z + .041), (.022, .012, .044), M["metal"], .002))
        statics.append(join("Cockpit_Wall" + side, ps))
    hose = [(.330, EY + .47, CONSOLE_Z + .012), (.325, EY + .45, CONSOLE_Z + .075), (.300, EY + .40, CONSOLE_Z + .115), (.262, EY + .34, CONSOLE_Z + .110), (.232, EY + .28, CONSOLE_Z + .070), (.222, EY + .24, CONSOLE_Z + .010)]
    fine = [Vector(hose[i]).lerp(Vector(hose[i + 1]), t / 4) for i in range(len(hose) - 1) for t in range(4)] + [Vector(hose[-1])]
    for _ in range(3): fine = [fine[0]] + [(fine[i - 1] + fine[i] * 2 + fine[i + 1]) / 4 for i in range(1, len(fine) - 1)] + [fine[-1]]
    statics.append(tube("Cockpit_OxygenHose", fine, .0125, "light", 8))

    # ---------- seat adjustment ----------
    SP = frame((tx, EY + 0.115, CONSOLE_Z + 0.008), (-1, 0, 0), (0, -1, 0))
    sp_ = [pbox("seat_plate", SP, 0, 0, 0.002, (0.12, 0.075, 0.004), M["shell"], 0.002)]; faces.append(pquad("Face_SeatPanel", SP, 0, 0, 0.0048, 0.12, 0.075, M["shell"]))
    for nm, u in (("RKR_SeatV", 0.028), ("RKR_SeatH", -0.028)):
        sp_.append(pbox(nm + "_bezel", SP, u, 0.0, 0.006, (0.032, 0.054, 0.006), M["metal"], 0.002))
        movers.append(origin_at(pbox(nm, SP, u, 0.0, 0.015, (0.022, 0.044, 0.012), M["dark"], 0.003), pt(SP, u, 0.0, 0.007)))
    # behind the seat rockers: PAUSE and outside VIEW (2026-12-25)
    sp_.append(pbox("session_plate", SP, 0, -.079, 0.002, (0.12, 0.066, 0.004), M["shell"], 0.002))
    for nm, u, m in (("BTN_Pause", 0.028, "stripe"), ("BTN_View", -0.028, "light")):
        sp_.append(pcyl(nm + "_ring", SP, u, -.070, 0.006, 0.0165, 0.006, M["metal"], 14))
        movers.append(origin_at(pcyl(nm, SP, u, -.070, 0.013, 0.0125, 0.012, M[m], 14), pt(SP, u, -.070, 0.007)))
    statics.append(join("Panel_Seat", sp_))

    # ---------- ejection seat: tall narrow back, box headrest between two sensor booms, handles on the pan sides ----------
    rec = 15; srp = Vector((0, EY - 0.09, SEAT_Z)); upv = Vector((0, math.sin(math.radians(rec)), math.cos(math.radians(rec))))
    B = lambda d, off=0.0, x=0.0: tuple(srp + upv * d + Vector((x, off, 0)))
    R = (-rec, 0, 0)
    statics.append(join("Cockpit_Seat", [
        box("pan", (0, srp.y - 0.22, SEAT_Z - 0.035), (0.40, 0.44, 0.07), M["cushion"], 0.018), box("lumbar", B(.17, .015), (0.36, 0.07, 0.24), M["cushion"], 0.02, rot=R), box("back", B(.46, .03), (0.34, 0.06, 0.38), M["cushion"], 0.02, rot=R),
        box("shell", B(.42, .100), (0.42, 0.09, 0.88), M["shellgrey"], 0.012, rot=R), box("headrest", B(.83, .012), (0.27, 0.12, 0.20), M["shellgrey"], 0.02, rot=R), box("headpad", B(.82, -.052), (0.20, 0.03, 0.15), M["cushion"], 0.012, rot=R),
        box("boomL", B(.90, .04, .150), (0.03, 0.05, 0.14), M["shellgrey"], 0.006, rot=R), box("boomR", B(.90, .04, -.150), (0.03, 0.05, 0.14), M["shellgrey"], 0.006, rot=R),
        box("strapL", B(.50, -.004, .085), (0.045, 0.012, 0.40), M["key"], 0, rot=R), box("strapR", B(.50, -.004, -.085), (0.045, 0.012, 0.40), M["key"], 0, rot=R), box("buckle", B(.20, -.028), (0.07, 0.014, 0.06), M["metal"], 0.004, rot=R),
        box("bucketL", (.215, srp.y - .22, SEAT_Z - .07), (0.03, 0.46, 0.20), M["shellgrey"], 0.008), box("bucketR", (-.215, srp.y - .22, SEAT_Z - .07), (0.03, 0.46, 0.20), M["shellgrey"], 0.008),
        box("bucket", (0, srp.y - 0.16, (FLOOR_Z + SEAT_Z) / 2 - 0.05), (0.42, 0.54, SEAT_Z - FLOOR_Z - 0.10), M["shell"], 0.01),
        cyl("ejectL", (.215, srp.y - .37, SEAT_Z + .055), .010, .11, M["stripe"], axis="Y", verts=8, bevel=0), cyl("ejectR", (-.215, srp.y - .37, SEAT_Z + .055), .010, .11, M["stripe"], axis="Y", verts=8, bevel=0)]))
    statics.append(join("Cockpit_Pedals", [box("pedL", (0.15, EY - 1.00, FLOOR_Z + 0.15), (0.10, 0.025, 0.17), M["metal"], 0.005, rot=(-20, 0, 0)), box("pedR", (-0.15, EY - 1.00, FLOOR_Z + 0.15), (0.10, 0.025, 0.17), M["metal"], 0.005, rot=(-20, 0, 0)),
                                             box("pedbar", (0, EY - 1.03, FLOOR_Z + 0.05), (0.42, 0.04, 0.03), M["shell"], 0.004)]))
    for o in statics + movers + faces + lamps:
        mw = o.matrix_world.copy(); o.parent = root; o.matrix_parent_inverse = root.matrix_world.inverted(); o.matrix_world = mw
    return gc, GHW, GHH, TILT_H


def overlaps():
    """All-pairs mesh intersection between cockpit objects that should not touch (moving parts against everything else)."""
    from mathutils.bvhtree import BVHTree
    obs = [o for o in coll().all_objects if o.type == "MESH" and not o.name.startswith("Face_")]
    dg = bpy.context.evaluated_depsgraph_get(); trees = {}
    for o in obs:
        e = o.evaluated_get(dg); me = e.to_mesh(); trees[o.name] = BVHTree.FromPolygons([o.matrix_world @ v.co for v in me.vertices], [tuple(p.vertices) for p in me.polygons]); e.to_mesh_clear()
    bad = []; own = {"SW_": "Panel", "BTN": "Panel", "LVR": "Panel", "GRD": "Panel", "RKR": "Panel", "IND": "Panel", "Sti": "Stick", "Thr": "Throttle"}
    names = sorted(trees)
    for i, a in enumerate(names):
        for b in names[i + 1:]:
            n = len(trees[a].overlap(trees[b]))
            if not n: continue
            if any((p.startswith(k) and q.startswith(v)) for p, q in ((a, b), (b, a)) for k, v in own.items()): continue
            bad.append(f"{a}|{b}:{n}")
    return bad


gc, GHW, GHH, TILT_H = build()
_pe = bpy.data.objects["PilotEye"]; _m = _pe.matrix_world.copy(); _m.translation = EYE; _pe.matrix_world = _m      # exported with the airframe
bpy.context.view_layer.update()
frame_v = [o.matrix_world @ v.co for o in [bpy.data.objects["HUD_Frame"]] for v in o.data.vertices]
fit = {"hud_top_clear": round(min(canopy_z(v.x, v.y) - v.z for v in frame_v), 3), "hud_top_above_eye": round(max(v.z for v in frame_v) - EZ, 3), "hud_glass": [round(2 * GHW, 3), round(2 * GHH, 3)], "head_clear": round(canopy_z(0, EY + .05) - (EZ + .15), 3), "over_nose_deg": round(math.degrees(math.atan2(EZ - GLARE_Z, .67)), 1),
       "wing_hw": round(WING_HW, 3), "wing_vb": round(WING_VB, 3), "low_bottom_above_seat": round(pt(LOW, 0, -LOW_H / 2, 0).z - SEAT_Z, 3), "low_y_from_eye": round(EY - pt(LOW, 0, -LOW_H / 2, 0).y, 3)}
tris = 0; per = {}
for o in coll().all_objects:
    if o.type == "MESH" and not o.name.startswith("Face_"):
        e = o.evaluated_get(bpy.context.evaluated_depsgraph_get()); m = e.to_mesh(); m.calc_loop_triangles(); per[o.name] = len(m.loop_triangles); tris += per[o.name]; e.to_mesh_clear()
result = {"tris": tris, "top": sorted(per.items(), key=lambda t: -t[1])[:10], "fit": fit, "poke_through": poke_through(), "overlaps": overlaps()}


def export():
    os.makedirs(os.path.dirname(OUT), exist_ok=True); bpy.ops.object.select_all(action="DESELECT")
    objs = list(coll().all_objects)
    for o in objs: o.hide_set(False); o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=OUT, use_selection=True, object_types={"MESH", "EMPTY"}, axis_forward="-Z", axis_up="Y", bake_space_transform=True, apply_unit_scale=True, apply_scale_options="FBX_SCALE_NONE",
                             use_mesh_modifiers=True, mesh_smooth_type="OFF", add_leaf_bones=False, path_mode="AUTO", embed_textures=False)
    return len(objs)
