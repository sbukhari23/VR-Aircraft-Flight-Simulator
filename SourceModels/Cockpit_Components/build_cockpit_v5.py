"""AeroSim VR cockpit v5 (original design) for the airframe v2 (Aircraft_B_Fighter/build_airframe_v2.py).
Built around the pilot eye and the canopy profile that script writes, so the tub, coaming, glare shield and HUD conform
to the glass. Aircraft coords: nose -Y, up +Z, pilot's left +X, metres. v4 is superseded.

Layout (front panel, left to right): compact left wing panel (FLAPS 3-position, LDG GEAR) | left MFD | centre stack
(up-front control panel with HUD / MFD power; standby airspeed + altimeter below it; attitude) | right MFD | compact
right wing panel (RPM ENG 1 / ENG 2; ENG 1 / ENG 2 under slotted red covers that close over a running switch; MAIN BATT
and APU under a solid red cover, which turns the APU off when closed; APU RPM). Right side wall, below the sill: CANOPY.
Centre pedestal (short, clear of the main panel): HSI, jettison. Left console: throttle quadrant with a
twin-grip lever. Right console: NWS, BRAKE LOCK and WING FOLD ahead of the side stick, armrest aft.
Movable meshes keep their origin on their hinge/pivot; panel face plates (Face_*) are exported as separate quads so the
Unity import can read each panel's orientation. Nothing is parented under offset empties.
Run: blender -b Cockpit_FA18Inspired.blend --python build_cockpit_v5.py, then export_cockpit_fbx.py."""
import bpy, bmesh, json, math
from mathutils import Vector, Matrix

COL = "CockpitAssembly"
PROFILE = json.load(open(r"D:\AeroSimVR\02_Models\Aircraft_B_Fighter\canopy_profile.json"))
EYE = Vector(PROFILE["eye"])
EY, EZ = EYE.y, EYE.z
EXP = PROFILE["superellipse_exponent"]
ST_TRUE = PROFILE["stations"]
# Cockpit scale (2026-11-25, "everything feels huge in VR"): the cockpit is designed at full size against a canopy
# profile inflated by 1/COCKPIT_SCALE about the eye, then every cockpit object is scaled by COCKPIT_SCALE about the eye
# (baked into the meshes). The equipment ends up 15 % smaller and closer while the tub, coaming, glare shield and
# housing still meet the real canopy. Keep FA18InspiredImport.CockpitScale and TUB_*_D in build_airframe_v2.py in step.
COCKPIT_SCALE = 1.0      # real dimensions since 2026-11-25 (human-width seat, 25 cm consoles); was 0.85
ST = [{"y": round(EY + (s_["y"] - EY) / COCKPIT_SCALE, 4), "w": round(s_["w"] / COCKPIT_SCALE, 4),
       "zs": round(EZ + (s_["zs"] - EZ) / COCKPIT_SCALE, 4), "zt": round(EZ + (s_["zt"] - EZ) / COCKPIT_SCALE, 4)} for s_ in ST_TRUE]


def prof(y):
    """Canopy half-width, sill z and top z at station y (linear between stations, clamped)."""
    if y <= ST[0]["y"]: s = ST[0]; return s["w"], s["zs"], s["zt"]
    if y >= ST[-1]["y"]: s = ST[-1]; return s["w"], s["zs"], s["zt"]
    for a, b in zip(ST, ST[1:]):
        if a["y"] <= y <= b["y"]:
            t = (y - a["y"]) / (b["y"] - a["y"])
            return tuple(a[k] + (b[k] - a[k]) * t for k in ("w", "zs", "zt"))


def canopy_x(y, z):
    """Inner half-width of the glass at height z (0.012 m glass thickness)."""
    w, zs, zt = prof(y); h = max(zt - zs, 0.03)
    f = (z - zs) / h
    if f <= 0: return w - 0.012
    if f >= 1: return 0.0
    s = f ** (1 / EXP); c = math.sqrt(max(0.0, 1 - s * s))
    return w * c ** EXP - 0.012


def canopy_z(x, y):
    """Inner glass height above lateral position x."""
    w, zs, zt = prof(y); h = max(zt - zs, 0.03)
    r = min(abs(x) / max(w, 1e-3), 1.0)
    c = r ** (1 / EXP); s = math.sqrt(max(0.0, 1 - c * c))
    return zs + h * s ** EXP - 0.012


# ---------- key dimensions (all derived from the eye) ----------
SEAT_Z = EZ - 0.80             # seat cushion top
FLOOR_Z = EZ - 1.09
CONSOLE_Z = SEAT_Z + 0.18      # console top ≈ armrest height
PANEL_Y = EY - 0.70            # main instrument panel face, 0.70 m from the eye
PANEL_Z = EZ - 0.42            # low panel and glare shield: view over the nose
TUB_FRONT, TUB_BACK = EY - 1.10, EY + 0.80   # keep in step with TUB_FRONT_D in build_airframe_v2.py
WALL_X = 0.41                  # tub side wall (2026-11-25b: 3/4 of the 0.545 m before, user: "too wide"): 0.46 m seat + 16 cm consoles
CONSOLE_X0, CONSOLE_X1 = 0.245, 0.405
MAIN_HW = 0.29                 # half-width of the main instrument panel (0.35 before 2026-11-25b)
CONSOLE_Y0, CONSOLE_Y1 = EY - 0.58, EY + 0.55
GLARE_Z = PANEL_Z + 0.245
# HUD placement (2026-12-10c, from the user's move in Unity): 13.8 cm further forward and 1.8 cm lower than the first
# position (eye-0.62 m), housing flush in the glare shield, combiner 6.5° from vertical (was 10°).
HUD_FWD, HUD_DROP, HUD_TILT_DEG = 0.115, -0.012, 83.5      # 2026-12-25: glass 0.33 x 0.25 m (was 0.25 x 0.19), lower edge where it was
TILT = math.radians(20)


def frame(o, u, v):
    u = Vector(u).normalized(); v = Vector(v).normalized(); n = u.cross(v).normalized()
    return Vector(o), u, v, n


WING_ANG = math.radians(28)       # side faces fold back toward the pilot by this much about the main panel's edge
WING_X_OUT = WALL_X - 0.03         # outer edge of each side face: 3 cm inside the tub wall (the glass leans in above the sill)


def _wing_axes(side):
    """Side face = the main panel folded back about its own side edge (rotation about MAIN's V axis), so the shared
    edge coincides exactly and the side face keeps the 20° tilt (2026-11-25c redesign; the separate hinged boards
    before met the main panel at an angle and clipped walls, coaming and housing). side +1 = left (+X), -1 = right."""
    o, U, V, N = MAIN
    edge = o - U * side * MAIN_HW                                # point on the shared edge at v = 0
    best = None
    for s in (1.0, -1.0):
        R = Matrix.Rotation(s * WING_ANG, 3, V)
        Uw = R @ U
        out = -Uw * side                                         # along the face, away from the centre
        if best is None or out.y > best[1].y:                    # fold toward the pilot (+Y is aft)
            best = (Uw, out)
    Uw, out = best
    length = (WING_X_OUT - MAIN_HW) / abs(out.x)
    return edge, Uw, V, out, length


def wing_frame(side):
    edge, Uw, V, out, length = _wing_axes(side)
    return frame(edge + out * (length / 2), Uw, V)          # v measured like the main panel (v 0 = panel centre line)


def coaming_pad(y):
    """Inner width of the sill coaming: a thin lip beside the wing panels, the full pad from 0.15 m aft of the panel."""
    t = min(1.0, max(0.0, (y - (PANEL_Y + 0.15)) / 0.12))
    return 0.012 + (0.035 - 0.012) * t      # 3.5 cm pad (5 cm before): the throttle grips (outer edge x 0.369) cleared it by nothing


MAIN_VT, MAIN_VB = 0.22, -0.22                               # main panel face spans v -0.22 .. 0.22
MAIN = frame((0, PANEL_Y, PANEL_Z), (-1, 0, 0), (0, -math.sin(TILT), math.cos(TILT)))
# side faces: same top as the main panel; bottom 3.5 cm above the console tops (they sit over the consoles' x range)
WING_VB = max(-0.20, (CONSOLE_Z + 0.035 - PANEL_Z) / math.cos(TILT))
WING_H = MAIN_VT - WING_VB
WING_V0 = (MAIN_VT + WING_VB) / 2
WING_HW = _wing_axes(1)[4] / 2                                # half-width along the face (≈0.062 m)
WING_DROP = 0.0
WING_L = wing_frame(1)


def face_y(x, z):
    """y of the front panel face (centre face for |x| <= MAIN_HW, else that side's folded face) at lateral x, height z.
    The glare shield's aft edge and the housing behind the panel are built from this, so they match the faces."""
    x = max(-WING_X_OUT, min(WING_X_OUT, x))
    fr = MAIN if abs(x) <= MAIN_HW else (WING_L if x > 0 else wing_frame(-1))
    o, U, V, N = fr
    return o.y - (N.x * (x - o.x) + N.z * (z - o.z)) / N.y
WING_R = wing_frame(-1)
UFC_T = math.radians(35)
UFC = frame(MAIN[0] + MAIN[2] * 0.160 + MAIN[3] * 0.075, (-1, 0, 0), (0, -math.sin(UFC_T), math.cos(UFC_T)))
PED_T = math.radians(14)
PED_H = 0.44
PED = frame((0, PANEL_Y + 0.12, FLOOR_Z + 0.19), (-1, 0, 0), (0, -math.sin(PED_T), math.cos(PED_T)))
# seat panel: flat on the left console, aft of the throttle quadrant; U = pilot's right, V = forward (nose is -Y), N = up
SEATP = frame(((CONSOLE_X0 + CONSOLE_X1) / 2, EY + 0.125, CONSOLE_Z + 0.008), (-1, 0, 0), (0, -1, 0))
# right side wall strip between the console top and the coaming, beside the NWS (canopy switch); vertical, faces +X
SIDE_R = frame((-(WALL_X - 0.012), EY - 0.53, CONSOLE_Z + 0.075), (0, 1, 0), (0, 0, 1))   # 7.5 cm above the console top: the lever no longer swings into it
SIDE_W, SIDE_H = 0.12, 0.06


def mat(name, rgb, rough=0.6, metal=0.0, emit=None, strength=1.5):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*rgb, 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    m.diffuse_color = (*rgb, 1)
    if emit:
        b.inputs["Emission Color"].default_value = (*emit, 1)
        b.inputs["Emission Strength"].default_value = strength
    return m


M = {
    "shell": mat("Cockpit_Shell", (0.12, 0.125, 0.135), 0.75),
    "panel": mat("Cockpit_Panel", (0.30, 0.31, 0.33), 0.6),
    "light": mat("Cockpit_PanelLight", (0.55, 0.56, 0.58), 0.55),
    "dark": mat("Cockpit_Grip", (0.012, 0.012, 0.013), 0.85),
    "metal": mat("Cockpit_Metal", (0.62, 0.63, 0.64), 0.35, 0.8),
    "screen": mat("Cockpit_Screen", (0.01, 0.02, 0.015), 0.2, emit=(0.02, 0.06, 0.03)),
    "glass": mat("Cockpit_HUDGlass", (0.2, 0.35, 0.3), 0.05),
    "lens": mat("Cockpit_HUDLens", (0.02, 0.035, 0.045), 0.06, 0.7),     # HUD projector lens: dark, mirror-like
    "red": mat("Cockpit_Red", (0.72, 0.04, 0.03), 0.45),
    "stripe": mat("Cockpit_Stripe", (0.88, 0.72, 0.08), 0.55),
    "cushion": mat("Cockpit_Cushion", (0.09, 0.08, 0.06), 0.95),
    "white": mat("Cockpit_White", (0.88, 0.88, 0.85), 0.5),
    "gauge": mat("Cockpit_GaugeFace", (0.02, 0.02, 0.022), 0.4),
    "pad": mat("Cockpit_Coaming", (0.05, 0.05, 0.055), 0.9),
    "lamp": mat("Cockpit_Lamp", (0.06, 0.20, 0.08), 0.25, emit=(0.05, 0.35, 0.1), strength=1.0),
}


def coll():
    c = bpy.data.collections.get(COL)
    if c is None:
        c = bpy.data.collections.new(COL)
        bpy.context.scene.collection.children.link(c)
    return c


def finish(o, m, bevel=0.0):
    for c in list(o.users_collection):
        c.objects.unlink(o)
    coll().objects.link(o)
    o.data.materials.clear(); o.data.materials.append(m)
    if bevel > 0:
        md = o.modifiers.new("Bevel", "BEVEL"); md.width = bevel; md.segments = 1; md.limit_method = "ANGLE"
    for p in o.data.polygons:
        p.use_smooth = True
    o.data.set_sharp_from_angle(angle=math.radians(40))
    return o


def place(o, basis_m, pos):
    o.matrix_world = Matrix.Translation(pos) @ basis_m.to_4x4()


def basis(fr):
    _, u, v, n = fr
    return Matrix((u, v, n)).transposed()


def pt(fr, u=0.0, v=0.0, n=0.0):
    o, U, V, N = fr
    return o + U * u + V * v + N * n


def pbox(name, fr, u, v, n, size, m, bevel=0.003):
    bpy.ops.mesh.primitive_cube_add(size=1)
    o = bpy.context.active_object; o.name = o.data.name = name
    o.scale = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    place(o, basis(fr), pt(fr, u, v, n))
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
    return finish(o, m, bevel)


def pcyl(name, fr, u, v, n, r, d, m, verts=16, axis="N", bevel=0.0015):
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=r, depth=d)
    o = bpy.context.active_object; o.name = o.data.name = name
    if axis == "U":
        o.rotation_euler = (0, math.radians(90), 0)
    elif axis == "V":
        o.rotation_euler = (math.radians(90), 0, 0)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
    place(o, basis(fr), pt(fr, u, v, n))
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
    return finish(o, m, bevel)


def pquad(name, fr, u, v, n, w, h, m):
    bpy.ops.mesh.primitive_plane_add(size=1)
    o = bpy.context.active_object; o.name = o.data.name = name; o.scale = (w, h, 1)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    place(o, basis(fr), pt(fr, u, v, n))
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
    return finish(o, m)


def box(name, c, s, m, bevel=0.004, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=1, location=c, rotation=[math.radians(a) for a in rot])
    o = bpy.context.active_object; o.name = o.data.name = name; o.scale = s
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    return finish(o, m, bevel)


def cyl(name, c, r, d, m, axis="Z", verts=14, bevel=0.002, rot=None):
    rr = rot or {"Z": (0, 0, 0), "X": (0, 90, 0), "Y": (90, 0, 0)}[axis]
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=r, depth=d, location=c, rotation=[math.radians(a) for a in rr])
    o = bpy.context.active_object; o.name = o.data.name = name
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    return finish(o, m, bevel)


def mesh_obj(name, verts, faces, m):
    me = bpy.data.meshes.new(name); me.from_pydata([tuple(v) for v in verts], [], faces); me.update()
    bm = bmesh.new(); bm.from_mesh(me)                      # closed slabs: point every face outward
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); coll().objects.link(o)
    me.materials.append(m)
    for p in me.polygons: p.use_smooth = False
    return o


def wing_body(name, fr, m, depth=0.024):
    """Side-face body: a prism whose top edge is level with the main panel's top (z), not parallel to the folded
    frame — folding the 20°-tilted panel about its edge lifts the outer corner ~1.6 cm, which ran it up into the
    glare shield (2026-11-25c). Bottom edge stays at WING_VB; inner edge on the shared main-panel edge."""
    o, U, V, N = fr
    ztop = PANEL_Z + MAIN_VT * math.cos(TILT) - 0.003
    vs = []
    for n in (0.0, -depth):
        for u in (-WING_HW, WING_HW):
            vt = (ztop - (o + U * u + N * n).z) / V.z
            vs += [o + U * u + V * WING_VB + N * n, o + U * u + V * vt + N * n]
    # vs: per n-layer [u-,bottom], [u-,top], [u+,bottom], [u+,top]
    f = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (1, 5, 7, 3), (0, 2, 6, 4)]
    ob = mesh_obj(name, vs, f, m)
    return finish(ob, m, 0.004)


def wing_top_v(fr, u):
    """v of the side face's (level) top edge at u."""
    o, U, V, N = fr
    return (PANEL_Z + MAIN_VT * math.cos(TILT) - 0.003 - (o + U * u).z) / V.z


def join(name, parts):
    bpy.ops.object.select_all(action="DESELECT")
    for p in parts:
        p.select_set(True); bpy.context.view_layer.objects.active = p
        for md in list(p.modifiers):
            bpy.ops.object.modifier_apply(modifier=md.name)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    o = bpy.context.active_object; o.name = o.data.name = name
    return o


def origin_at(o, p):
    p = Vector(p)
    o.data.transform(Matrix.Translation(-(p - o.matrix_world.translation)))
    o.matrix_world.translation = p
    return o


TOGGLE_REST = 25.0     # every 2-position toggle is modelled in its OFF pose, tilted this far toward -V ("<" shape);
                       # Unity swings it 2 x TOGGLE_REST to ON (tilted up). No toggle ever rests straight out.


def ptoggle(name, fr, u, v, plate, cap_mat, scale=1.0):
    plate.append(pcyl(name + "_ring", fr, u, v, 0.004, 0.015 * scale, 0.008, M["metal"], 12))
    lever = join(name, [pcyl(name + "_arm", fr, u, v, 0.024 * scale, 0.0042 * scale, 0.036 * scale, M["metal"], 8),
                        pbox(name + "_cap", fr, u, v, 0.044 * scale, (0.014 * scale, 0.014 * scale, 0.011 * scale), cap_mat, 0.003)])
    origin_at(lever, pt(fr, u, v, 0.006))
    lever.data.transform(Matrix.Rotation(math.radians(TOGGLE_REST), 4, fr[1]))   # +angle about U tips N toward -V
    return lever


GW, GL = 0.032, 0.044          # cover width (U) and length (V)


GUARD_TOP, GUARD_BOT, GUARD_W = 0.016, -0.032, 0.032   # flap extent in v (hinge at the top) and width in u
GUARD_N_TOP, GUARD_N_BOT = 0.022, 0.060                 # face height above the panel just below the hinge / at the lip
GUARD_NOTCH_W, GUARD_NOTCH_V = 0.013, 0.003             # U-notch at the top of the face, down to v = GUARD_NOTCH_V


# ---- indicator lamps (2026-11-25f): separate IND_* objects that Unity lights from the aircraft systems (green = on,
# amber = in transit / caution). Kept very cheap for the 25k budget: 6-sided lens ≈ 20 tris, square lens 12 tris.
def plamp(name, fr, u, v, r=0.006):
    return pcyl(name, fr, u, v, 0.003, r, 0.006, M["lamp"], 6, bevel=0)


def psquare(name, fr, u, v, s=0.013):
    return pbox(name, fr, u, v, 0.003, (s, s, 0.006), M["lamp"], 0)


def lamp_flat(name, x, y, r=0.006):
    return cyl(name, (x, y, CONSOLE_Z + 0.011), r, 0.006, M["lamp"], verts=6, bevel=0)


def pguard(name, fr, u, v, slotted=True):
    """Sleek red flip cover over an engine switch (VTOL-style): a thin (2 mm) flap hinged on a pin along U at its top,
    face sloping out toward a rounded lower lip and slightly crowned across, with triangular side cheeks. Closed, it
    covers the lower part of the switch, so a lever in its OFF pose (tilted down) is hidden under it. Flipped up, it
    uncovers the switch. With the lever ON (tilted up) and the flap lowered again, the lever arm sits in the short
    U-notch at the top with its tip showing above the flap, and the flap stops it being flipped down."""
    hw = GUARD_W / 2
    top, bot = GUARD_TOP, GUARD_BOT
    # face profile (v, n) from just below the hinge to a short rounded lip; the underside is open (no end wall)
    prof = []
    for k in range(7):                                   # straight sloping face
        t = k / 6
        prof.append((top - (top - bot) * t, GUARD_N_TOP + (GUARD_N_BOT - GUARD_N_TOP) * t))
    lv, ln = prof[-1]
    for k, (dv, dn) in enumerate(((-0.0025, -0.002), (-0.0035, -0.0055))):   # small curl at the lower edge
        prof.append((lv + dv, ln + dn))
    us = [-hw, -hw * 0.66, -GUARD_NOTCH_W / 2, 0.0, GUARD_NOTCH_W / 2, hw * 0.66, hw]
    def crown(du): return 0.003 * (1 - (du / hw) ** 2)
    verts, faces = [], []
    grid = []
    for (pv, pn) in prof:
        row = []
        for du in us:
            row.append(len(verts)); verts.append(tuple(pt(fr, u + du, v + pv, pn + crown(du))))
        grid.append(row)
    for i in range(len(prof) - 1):
        for j in range(len(us) - 1):
            mid = (us[j] + us[j + 1]) / 2
            if abs(mid) < GUARD_NOTCH_W / 2 and prof[i + 1][0] >= GUARD_NOTCH_V: continue      # the notch
            faces.append((grid[i][j], grid[i][j + 1], grid[i + 1][j + 1], grid[i + 1][j]))
    for col, du in ((0, -hw), (len(us) - 1, hw)):         # side cheeks: hinge ear + face profile, closed on the panel
        ear = len(verts); verts.append(tuple(pt(fr, u + du, v + top, 0.006)))
        foot = len(verts); verts.append(tuple(pt(fr, u + du, v + prof[-1][0], 0.002)))
        cheek = [ear] + [grid[i][col] for i in range(len(prof))] + [foot]
        faces.append(tuple(cheek) if col == 0 else tuple(reversed(cheek)))
    me = bpy.data.meshes.new(name + "_flap"); me.from_pydata(verts, [], faces); me.update()
    o = bpy.data.objects.new(name + "_flap", me); coll().objects.link(o); me.materials.append(M["red"])
    sol = o.modifiers.new("Solidify", "SOLIDIFY"); sol.thickness = 0.002; sol.offset = -1.0; sol.use_even_offset = True
    bpy.context.view_layer.objects.active = o
    for so in bpy.context.selected_objects: so.select_set(False)
    o.select_set(True); bpy.ops.object.modifier_apply(modifier="Solidify")
    bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.to_mesh(me); bm.free()
    for p_ in me.polygons: p_.use_smooth = True
    me.set_sharp_from_angle(angle=math.radians(40))
    pin = pcyl(name + "_pin", fr, u, v + top, 0.008, 0.0025, GUARD_W + 0.006, M["metal"], 8, axis="U", bevel=0)
    g = join(name, [o, pin])
    return origin_at(g, pt(fr, u, v + top, 0.008))


def pgauge(name, fr, u, v, r, plate, needle_name=None):
    plate.append(pcyl(name + "_bezel", fr, u, v, 0.004, r + 0.006, 0.008, M["metal"], 24))
    plate.append(pcyl(name + "_face", fr, u, v, 0.0085, r, 0.002, M["gauge"], 24))
    nt = 10 if r >= 0.035 else 6   # tick marks (static, part of the plate); fewer on the small gauges
    for k in range(nt):
        a = math.radians(-150 + k * 300 / (nt - 1))
        plate.append(pbox(f"{name}_t{k}", fr, u + math.sin(a) * r * 0.85, v + math.cos(a) * r * 0.85, 0.0098,
                          (0.002, r * 0.16, 0.001), M["white"], 0))
    if needle_name is None:
        return None
    needle = pbox(needle_name, fr, u, v + r * 0.38, 0.0115, (0.0028, r * 0.8, 0.0015), M["white"], 0)
    return origin_at(needle, pt(fr, u, v, 0.0115))


def mfd(name, fr, u, v, plate):
    k = 0.74                                             # compact MFD (bezel 0.19 m, screen 0.137 m) for the narrower panel
    plate.append(pbox(name + "_bezel", fr, u, v, 0.006, (0.255 * k, 0.255 * k, 0.014), M["shell"], 0.004))
    for i in range(5):
        t = (-0.084 + i * 0.042) * k
        for (du, dv, s) in ((t, 0.108 * k, (0.026 * k, 0.017 * k)), (t, -0.108 * k, (0.026 * k, 0.017 * k)), (0.108 * k, t, (0.017 * k, 0.026 * k)), (-0.108 * k, t, (0.017 * k, 0.026 * k))):
            plate.append(pbox(f"{name}_b{i}_{du:.3f}_{dv:.3f}", fr, u + du, v + dv, 0.015, (*s, 0.008), M["light"], 0))
    return pquad(name + "_Screen", fr, u, v, 0.0135, 0.185 * k, 0.185 * k, M["screen"])


def build():
    for o in list(coll().objects):
        bpy.data.objects.remove(o)
    root = bpy.data.objects.new("CockpitAssembly", None); coll().objects.link(root)
    movers, statics, faces = [], [], []

    # ---------- tub: floor, side walls, coaming, aft bulkhead, front firewall ----------
    ys = [TUB_FRONT + (TUB_BACK - TUB_FRONT) * i / 24 for i in range(25)]
    def wall_x(y): return min(WALL_X, prof(y)[0] - 0.035)
    tub = [box("floor", (0, (TUB_FRONT + TUB_BACK) / 2, FLOOR_Z - 0.02), (2 * WALL_X, TUB_BACK - TUB_FRONT, 0.04), M["shell"], 0)]
    for side in (1, -1):
        verts, fcs = [], []
        for y in ys:
            x = side * wall_x(y); zs = prof(y)[1]
            verts += [(x, y, FLOOR_Z), (x, y, zs), (x + side * 0.03, y, zs), (x + side * 0.03, y, FLOOR_Z)]
        for i in range(len(ys) - 1):
            a, b = 4 * i, 4 * (i + 1)
            for k in range(4):
                fcs.append((a + k, a + (k + 1) % 4, b + (k + 1) % 4, b + k) if side > 0 else (a + k, b + k, b + (k + 1) % 4, a + (k + 1) % 4))
        tub.append(mesh_obj("wall%d" % side, verts, fcs, M["shell"]))
        # padded coaming on the sill; only a 1.2 cm lip alongside the instrument-panel wings (they cross sill height there),
        # widening to the full 5 cm pad from 0.15 m behind the main panel (2026-11-25c)
        cv, cf = [], []
        for y in ys:
            w, zs, _ = prof(y)
            pad = coaming_pad(y)
            xi = side * (wall_x(y) - pad); xo = side * (w - 0.004)
            cv += [(xi, y, zs - 0.03), (xi, y, zs + 0.012), (xo, y, zs + 0.012), (xo, y, zs - 0.03)]
        for i in range(len(ys) - 1):
            a, b = 4 * i, 4 * (i + 1)
            for k in range(4):
                cf.append((a + k, a + (k + 1) % 4, b + (k + 1) % 4, b + k) if side > 0 else (a + k, b + k, b + (k + 1) % 4, a + (k + 1) % 4))
        tub.append(mesh_obj("coaming%d" % side, cv, cf, M["pad"]))
    # aft bulkhead: fills the glass section behind the seat
    yb = TUB_BACK; w, zs, zt = prof(yb)
    ring = [(wall_x(yb), FLOOR_Z), (wall_x(yb), zs)]
    for k in range(1, 12):                  # from just above the sill up to the crown (keeps the outline simple)
        th = math.pi / 2 * (k / 12)
        c, s = math.cos(th), math.sin(th)
        ring.append((max(0.0, (w - 0.02) * c ** EXP), zs + (zt - zs - 0.02) * s ** EXP))
    full = ring + [(-x, z) for (x, z) in reversed(ring)]
    bv = [(x, yb, z) for x, z in full] + [(x, yb + 0.03, z) for x, z in full]
    n = len(full)
    bf = [tuple(range(n))[::-1], tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)]
    tub.append(mesh_obj("bulkhead", bv, bf, M["shell"]))
    # firewall: top edge follows the inside of the windscreen, so it never shows through the glass
    fx = [-1 + 2 * i / 16 for i in range(17)]
    wx = wall_x(TUB_FRONT)
    top = [(f * wx, min(GLARE_Z - 0.03, canopy_z(f * wx, TUB_FRONT) - 0.025)) for f in fx]
    fv = [(x, TUB_FRONT + dy, z) for dy in (0.0, 0.03) for (x, z) in [(wx, FLOOR_Z)] + list(reversed(top)) + [(-wx, FLOOR_Z)]]
    nf = len(fv) // 2
    ff = [tuple(range(nf)), tuple(range(2 * nf - 1, nf - 1, -1))] + [(i, (i + 1) % nf, nf + (i + 1) % nf, nf + i) for i in range(nf)]
    tub.append(mesh_obj("firewall", fv, ff, M["shell"]))
    statics.append(join("Cockpit_Tub", tub))

    # ---------- glare shield conforming to the windscreen ----------
    gx = [-1 + 2 * i / 20 for i in range(21)]
    gy = [PANEL_Y - 0.36 + 0.36 * j / 9 for j in range(10)]
    gv, gf = [], []
    def aft_edge(x): return face_y(x, GLARE_Z) + 0.03          # 3 cm lip over the top of every face
    for j, y in enumerate(gy):
        for i, f in enumerate(gx):
            xw = min(0.585, canopy_x(y, GLARE_Z) - 0.01)
            x = f * xw
            yy = aft_edge(x) if j == len(gy) - 1 else y
            zt = min(GLARE_Z, canopy_z(x, yy) - 0.02)
            gv += [(x, yy, zt), (x, yy, zt - 0.035)]
    cols = len(gx)
    def idx(i, j, k): return 2 * (j * cols + i) + k
    for j in range(len(gy) - 1):
        for i in range(cols - 1):
            gf.append((idx(i, j, 0), idx(i + 1, j, 0), idx(i + 1, j + 1, 0), idx(i, j + 1, 0)))
            gf.append((idx(i, j, 1), idx(i, j + 1, 1), idx(i + 1, j + 1, 1), idx(i + 1, j, 1)))
    for i in range(cols - 1):      # aft lip and front skirt
        j = len(gy) - 1
        gf.append((idx(i, j, 0), idx(i + 1, j, 0), idx(i + 1, j, 1), idx(i, j, 1)))
        gf.append((idx(i, 0, 1), idx(i + 1, 0, 1), idx(i + 1, 0, 0), idx(i, 0, 0)))
    for j in range(len(gy) - 1):
        for i in (0, cols - 1):
            gf.append((idx(i, j, 0), idx(i, j + 1, 0), idx(i, j + 1, 1), idx(i, j, 1)))
    statics.append(mesh_obj("Cockpit_GlareShield", gv, gf, M["pad"]))

    # ---------- panel housing ("backboard"): closed box behind the main and wing panels, firewall to panel faces,
    # under the glare shield, so nothing behind the MFDs or wing panels is open to the empty fuselage ----------
    HB = PANEL_Z - 0.24
    def back_y(x, z):
        """Housing back face: 3.6 cm (in y) in front of the actual panel faces (centre or folded side face) at x, z."""
        return face_y(x, z) - 0.036                        # behind the 2.4 cm side-face bodies (measured along y; faces are angled)
    hxw = wall_x(TUB_FRONT) - 0.004
    creases = [s * c / hxw for s in (1, -1) for c in (MAIN_HW, WING_X_OUT) if c < hxw]   # columns on the panel folds,
    hx = sorted(set([round(-1 + 2 * i / 12, 6) for i in range(13)] + [round(c, 6) for c in creases]))  # else the back cuts the corners
    rows = 3
    hv, hf = [], []
    def hz(x, y): return max(HB + 0.05, min(GLARE_Z - 0.04, canopy_z(x, y) - 0.035))
    for j in range(rows + 1):
        for f in hx:
            x = f * (wall_x(TUB_FRONT) - 0.004)
            yt0 = back_y(x, GLARE_Z - 0.04); ztop = hz(x, yt0)
            yt = TUB_FRONT + 0.03 + (back_y(x, ztop) - TUB_FRONT - 0.03) * j / rows
            yb = TUB_FRONT + 0.03 + (back_y(x, HB) - TUB_FRONT - 0.03) * j / rows
            hv += [(x, yt, hz(x, yt)), (x, yb, HB)]
    cols = len(hx)
    def hi(i, j, k): return 2 * (j * cols + i) + k
    for j in range(rows):
        for i in range(cols - 1):
            hf.append((hi(i, j, 0), hi(i + 1, j, 0), hi(i + 1, j + 1, 0), hi(i, j + 1, 0)))
            hf.append((hi(i, j, 1), hi(i, j + 1, 1), hi(i + 1, j + 1, 1), hi(i + 1, j, 1)))
    for i in range(cols - 1):
        for j in (0, rows):
            hf.append((hi(i, j, 0), hi(i + 1, j, 0), hi(i + 1, j, 1), hi(i, j, 1)))
    for j in range(rows):
        for i in (0, cols - 1):
            hf.append((hi(i, j, 0), hi(i, j + 1, 0), hi(i, j + 1, 1), hi(i, j, 1)))
    statics.append(mesh_obj("Cockpit_PanelHousing", hv, hf, M["shell"]))

    # ---------- main instrument panel ----------
    ip = [pbox("ip_body", MAIN, 0, 0, -0.045, (2 * MAIN_HW, 0.44, 0.09), M["panel"], 0.006)]
    faces.append(pquad("Face_Main", MAIN, 0, 0, 0.0008, 2 * MAIN_HW, 0.44, M["panel"]))
    screens = [mfd("MFD_Left", MAIN, -0.186, -0.05, ip), mfd("MFD_Right", MAIN, 0.186, -0.05, ip)]
    # upper strip: threat scope (left) and fuel panel (right), static
    ip.append(pcyl("rwr_bezel", MAIN, -0.22, 0.155, 0.004, 0.044, 0.008, M["shell"], 24))
    ip.append(pcyl("rwr_face", MAIN, -0.22, 0.155, 0.0085, 0.039, 0.002, M["screen"], 24))
    for k in range(3):
        ip.append(pbox(f"rwr_btn{k}", MAIN, -0.157, 0.185 - k * 0.03, 0.008, (0.02, 0.02, 0.008), M["light"], 0.002))
    ip.append(pbox("fuel_panel", MAIN, 0.205, 0.16, 0.005, (0.12, 0.075, 0.01), M["gauge"], 0.003))
    for k in range(2):
        ip.append(pbox(f"fuel_bar{k}", MAIN, 0.2, 0.175 - k * 0.03, 0.0105, (0.08, 0.008, 0.002), M["stripe"], 0))
    # centre stack: standby airspeed / altimeter (kept below the up-front panel's shadow), attitude, knobs
    needles = [pgauge("Speed", MAIN, -0.046, -0.02, 0.036, ip, "NDL_Speed"), pgauge("Alt", MAIN, 0.046, -0.02, 0.036, ip, "NDL_Alt")]
    ip.append(pcyl("att_bezel", MAIN, 0, -0.117, 0.004, 0.042, 0.008, M["metal"], 24))
    ip.append(pcyl("att_ball", MAIN, 0, -0.117, 0.010, 0.037, 0.006, M["white"], 24))
    ip.append(pbox("att_horizon", MAIN, 0, -0.121, 0.0135, (0.068, 0.004, 0.001), M["gauge"], 0))
    for su in (-0.07, 0.07):
        ip.append(pcyl(f"knob{su}", MAIN, su, -0.165, 0.012, 0.012, 0.02, M["dark"], 12))
    statics.append(join("Cockpit_InstrumentPanel", ip))
    statics += screens
    movers += needles

    # ---------- up-front control panel (UFC) ----------
    up = [pbox("ufc_body", UFC, 0, 0, -0.035, (0.25, 0.10, 0.07), M["light"], 0.006)]
    faces.append(pquad("Face_Upfront", UFC, 0, 0, 0.0008, 0.25, 0.10, M["light"]))
    up.append(pbox("ufc_caution", UFC, -0.02, 0.022, 0.006, (0.05, 0.026, 0.008), M["red"], 0.002))
    for k, (du, dv) in enumerate(((0.035, 0.022), (0.075, 0.022), (-0.02, -0.022), (0.035, -0.022), (0.075, -0.022))):
        up.append(pbox(f"ufc_btn{k}", UFC, du, dv, 0.006, (0.032, 0.02, 0.008), M["white"], 0.002))
    movers.append(ptoggle("SW_HudPower", UFC, -0.097, 0.0, up, M["white"]))
    movers.append(ptoggle("SW_MfdPower", UFC, -0.058, 0.0, up, M["white"]))
    lamps = [plamp("IND_HudPower", UFC, -0.097, -0.0445, 0.005), plamp("IND_MfdPower", UFC, -0.058, -0.0445, 0.005)]   # below the labels
    statics.append(join("Panel_Upfront", up))

    # ---------- HUD on the glare shield ----------
    # 2026-12-10 (user: "fix this entire assembly, it's busted"): the glass is now a framed combiner. The two side posts
    # lean with the glass (10° back toward the pilot) and run from the projector housing to just above the glass, with a
    # thin rail along the top and bottom edge, so the glass reads as one display. Before, plain vertical posts stopped
    # 2.4 cm below the glass top and the glass floated 5 cm above the housing. The glass itself is unchanged
    # (0.25 x 0.19 m, centre at eye height, 0.62 m ahead); the Unity HUD fits and clips its symbology to it.
    # 2026-12-10b (user: "why is it floating ... like an actual plane, no top bar, the reflective thing in the bottom"):
    # the old base box lay wholly aft of the glare shield's rear edge, 3 cm above the up-front panel, with nothing under
    # it. Now the projector housing is a wedge sunk into the glare shield that rests on the up-front panel, with a dark
    # reflective projector lens on its top; the combiner glass is held only at its two lower corners (short brackets
    # rising from the housing) and by a slim clamp along its bottom edge. The top edge of the glass is free.
    # 2026-12-10c (user moved the frame and glass in the flight-test scene): the whole HUD sits 13.8 cm further forward
    # and 1.8 cm lower, entirely over the glare shield; the housing is flush with the glare shield top (recessed
    # projector) and the combiner stands 6.5° from vertical.
    hy = PANEL_Y + 0.08
    glass_c = Vector((0, hy + 0.005 - HUD_FWD, EZ - 0.005 - HUD_DROP))
    GLASS_HW, GLASS_HH = 0.165, 0.125
    gtilt = math.radians(HUD_TILT_DEG)
    GF = frame(glass_c, (1, 0, 0), (0, math.cos(gtilt), math.sin(gtilt)))    # glass plane: u right, v up the glass
    # housing side profile (y, z): front sunk into the glare shield, aft end resting on the up-front panel; the aft
    # underside stays just above the pilot's sight line to the top of the up-front panel
    ya, yf = hy - 0.005 - HUD_FWD + 0.005, hy - 0.22 - HUD_FWD + 0.005
    za_b, zf_b, za_t, zf_t = GLARE_Z - 0.035, GLARE_Z - 0.035, GLARE_Z + 0.006, GLARE_Z + 0.003
    wa, wf = 0.19, 0.165
    hv = [Vector(p) for p in ((-wa, ya, za_b), (wa, ya, za_b), (wa, ya, za_t), (-wa, ya, za_t),
                              (-wf, yf, zf_b), (wf, yf, zf_b), (wf, yf, zf_t), (-wf, yf, zf_t))]
    housing = mesh_obj("hud_housing", hv, [(0, 1, 2, 3), (5, 4, 7, 6), (4, 0, 3, 7), (1, 5, 6, 2), (3, 2, 6, 7), (4, 5, 1, 0)], M["shell"])
    housing = finish(housing, M["shell"], 0.004)
    def top_z(y): return za_t + (zf_t - za_t) * (y - ya) / (yf - ya)
    lv = []
    for dz in (0.0005, 0.003):
        for (x, y) in ((-0.150, ya - 0.018), (0.150, ya - 0.018), (0.150, yf + 0.02), (-0.150, yf + 0.02)):
            lv.append(Vector((x, y, top_z(y) + dz)))
    lens = mesh_obj("hud_lens", lv, [(0, 1, 2, 3), (7, 6, 5, 4), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)], M["lens"])
    v_base = (top_z(glass_c.y - 0.03) - glass_c.z) / math.sin(gtilt) - 0.004   # brackets sink 4 mm into the housing
    v_clamp = -GLASS_HH + 0.055                                                  # brackets hold the lowest 5.5 cm of the glass edge
    br_len, br_mid = v_clamp - v_base, (v_clamp + v_base) / 2
    statics.append(join("HUD_Frame", [
        housing, lens,
        pbox("bracket_L", GF, GLASS_HW + 0.007, br_mid, 0.0, (0.012, br_len, 0.02), M["shell"], 0.003),
        pbox("bracket_R", GF, -(GLASS_HW + 0.007), br_mid, 0.0, (0.012, br_len, 0.02), M["shell"], 0.003),
        # slim side edges up to the glass top (no top bar): they outline the combiner against the sky
        pbox("edge_L", GF, GLASS_HW + 0.005, (v_clamp + GLASS_HH) / 2, 0.0, (0.008, GLASS_HH - v_clamp, 0.012), M["shell"], 0.002),
        pbox("edge_R", GF, -(GLASS_HW + 0.005), (v_clamp + GLASS_HH) / 2, 0.0, (0.008, GLASS_HH - v_clamp, 0.012), M["shell"], 0.002),
        pbox("clamp_bottom", GF, 0, -GLASS_HH - 0.003, 0.0, (2 * GLASS_HW + 0.026, 0.008, 0.014), M["shell"], 0.002)]))
    bpy.ops.mesh.primitive_plane_add(size=1, location=glass_c, rotation=(gtilt, 0, 0))
    g = bpy.context.active_object; g.name = g.data.name = "HUD_Glass"; g.scale = (2 * GLASS_HW, 2 * GLASS_HH, 1)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    statics.append(finish(g, M["glass"]))

    # ---------- left wing panel: FLAPS (3-pos) and LDG GEAR ----------
    # FLAPS slides UP (v 0.115) / 1/2 (0.065) / FULL (0.015); LDG GEAR slides DN (v -0.125) / UP (-0.005). Labels sit between the columns.
    lw = [wing_body("lw_body", WING_L, M["panel"])]   # 2.4 cm deep: back stays clear of the wall
    faces.append(pquad("Face_LeftWing", WING_L, 0, WING_V0, 0.0008, 2 * WING_HW, WING_H, M["panel"]))
    for nm, u, v0, v1 in (("flap", -0.028, 0.0, 0.13), ("gear", 0.028, -0.14, 0.0)):
        lw.append(pbox(nm + "_slot", WING_L, u, (v0 + v1) / 2, 0.004, (0.014, v1 - v0, 0.004), M["dark"], 0.001))
        lw.append(pbox(nm + "_plate", WING_L, u, (v0 + v1) / 2, 0.002, (0.036, v1 - v0 + 0.024, 0.002), M["shell"], 0.001))
    flap = join("LVR_Flaps", [pbox("fl_arm", WING_L, -0.028, 0.115, 0.018, (0.010, 0.010, 0.034), M["metal"], 0.002),
                              pcyl("fl_knob", WING_L, -0.028, 0.115, 0.040, 0.011, 0.036, M["red"], 12, axis="U")])
    movers.append(origin_at(flap, pt(WING_L, -0.028, 0.115, 0.004)))
    gear = join("LVR_Gear", [pbox("gl_arm", WING_L, 0.028, -0.125, 0.018, (0.010, 0.010, 0.034), M["metal"], 0.002),
                             pcyl("gl_wheel", WING_L, 0.028, -0.125, 0.044, 0.018, 0.014, M["stripe"], 18, axis="V")])
    movers.append(origin_at(gear, pt(WING_L, 0.028, -0.125, 0.004)))
    # three square gear lights (NOSE above LEFT / RIGHT), inboard column above the gear slot
    lamps += [psquare("IND_GearNose", WING_L, 0.031, 0.096), psquare("IND_GearLeft", WING_L, 0.0175, 0.079),
              psquare("IND_GearRight", WING_L, 0.0445, 0.079)]
    statics.append(join("Panel_LeftWing", lw))

    # ---------- right wing panel: engines / APU / battery / canopy ----------
    # rows (v): RPM 1 / RPM 2 gauges 0.080 | ENG 1 / ENG 2 under slotted covers 0.000 | MAIN BATT and APU (solid
    # cover) -0.095 | APU RPM -0.150. Columns (u): -0.042 / +0.042.
    rw = [wing_body("rw_body", WING_R, M["panel"])]
    faces.append(pquad("Face_RightWing", WING_R, 0, WING_V0, 0.0008, 2 * WING_HW, WING_H, M["panel"]))
    movers.append(pgauge("Eng1", WING_R, -0.03, 0.165, 0.02, rw, "NDL_Eng1"))
    movers.append(pgauge("Eng2", WING_R, 0.03, 0.165, 0.02, rw, "NDL_Eng2"))
    for nm, u in (("Eng1", -0.03), ("Eng2", 0.03)):
        movers.append(ptoggle("SW_" + nm, WING_R, u, 0.085, rw, M["metal"], 0.9))
        movers.append(pguard("GRD_" + nm, WING_R, u, 0.085, True))
    rw.append(pbox("batt_plate", WING_R, -0.03, -0.016, 0.003, (0.04, 0.04, 0.003), M["stripe"], 0.001))
    movers.append(ptoggle("SW_Battery", WING_R, -0.03, -0.016, rw, M["white"], 0.85))
    movers.append(ptoggle("SW_APU", WING_R, 0.03, -0.016, rw, M["metal"], 0.85))
    movers.append(pgauge("APU", WING_R, 0.03, -0.115, 0.018, rw, "NDL_APU"))
    # status lamps under each switch label (labels: ENG at v 0.039, BATT/APU at v -0.047)
    lamps += [plamp("IND_Eng1", WING_R, -0.03, 0.022), plamp("IND_Eng2", WING_R, 0.03, 0.022),
              plamp("IND_Battery", WING_R, -0.03, -0.064), plamp("IND_APU", WING_R, 0.03, -0.064)]
    statics.append(join("Panel_RightWing", rw))

    # ---------- right side wall: CANOPY (vertical panel below the sill, ahead of the right console) ----------
    sp = [pbox("side_body", SIDE_R, 0, 0, -0.008, (SIDE_W, SIDE_H, 0.016), M["panel"], 0.003)]
    faces.append(pquad("Face_RightSide", SIDE_R, 0, 0, 0.0008, SIDE_W, SIDE_H, M["panel"]))
    sp.append(pbox("canopy_frame", SIDE_R, -0.025, 0.0, 0.003, (0.05, 0.038, 0.003), M["stripe"], 0.001))
    for k in range(4):
        sp.append(pbox(f"canopy_hz{k}", SIDE_R, -0.025 + (-0.019 if k % 2 == 0 else 0.019), 0.013 if k < 2 else -0.013, 0.0045,
                       (0.008, 0.008, 0.002), M["dark"], 0))
    movers.append(ptoggle("SW_Canopy", SIDE_R, -0.025, 0.0, sp, M["metal"], 0.8))
    lamps.append(plamp("IND_Canopy", SIDE_R, 0.02, -0.018))
    statics.append(join("Panel_RightSide", sp))

    # ---------- centre pedestal: HSI, seat rockers, jettison ----------
    # short pedestal whose top stays below the main panel's lower edge (v4's HSI disappeared behind it)
    pd = [pbox("ped_body", PED, 0, 0, -0.05, (0.20, PED_H, 0.10), M["panel"], 0.006)]
    faces.append(pquad("Face_Pedestal", PED, 0, 0, 0.0008, 0.20, PED_H, M["panel"]))
    pgauge("HSI", PED, 0, 0.142, 0.040, pd)
    pd.append(pbox("hsi_plane", PED, 0, 0.142, 0.0105, (0.016, 0.024, 0.001), M["white"], 0))
    for k in range(4):
        pd.append(pcyl(f"jett{k}", PED, -0.06 + k * 0.04, 0.03, 0.008, 0.011, 0.012, M["red"], 12))
    pd.append(pbox("jett_guard", PED, 0, -0.05, 0.012, (0.03, 0.035, 0.02), M["red"], 0.002))
    statics.append(join("Panel_Pedestal", pd))

    # ---------- seat panel (2026-11-25d): SEAT UP/DN and FWD/AFT rockers on the left console just aft of the throttle,
    # by the pilot's left hip (they sat on the centre pedestal between the knees, which the user found odd). Rockers lie
    # fore-aft: press the forward half = up / forward. ----------
    sp_ = [pbox("seat_plate", SEATP, 0, 0, 0.002, (0.11, 0.075, 0.004), M["light"], 0.002)]
    faces.append(pquad("Face_SeatPanel", SEATP, 0, 0, 0.0048, 0.11, 0.075, M["light"]))
    for nm, u in (("RKR_SeatV", 0.028), ("RKR_SeatH", -0.028)):
        sp_.append(pbox(nm + "_bezel", SEATP, u, 0.0, 0.006, (0.032, 0.054, 0.006), M["metal"], 0.002))
        r = pbox(nm, SEATP, u, 0.0, 0.015, (0.022, 0.044, 0.012), M["dark"], 0.003)
        movers.append(origin_at(r, pt(SEATP, u, 0.0, 0.007)))
    # behind the seat rockers: PAUSE and outside VIEW (2026-12-25)
    sp_.append(pbox("session_plate", SEATP, 0, -.079, 0.002, (0.11, 0.066, 0.004), M["light"], 0.002))
    for nm, u, m in (("BTN_Pause", 0.028, "stripe"), ("BTN_View", -0.028, "white")):
        sp_.append(pcyl(nm + "_ring", SEATP, u, -.070, 0.006, 0.0165, 0.006, M["metal"], 12))
        movers.append(origin_at(pcyl(nm, SEATP, u, -.070, 0.013, 0.0125, 0.012, M[m], 12), pt(SEATP, u, -.070, 0.007)))
    statics.append(join("Panel_Seat", sp_))

    # ---------- consoles ----------
    for side, sx in (("L", 1), ("R", -1)):
        cx = sx * (CONSOLE_X0 + CONSOLE_X1) / 2
        statics.append(join("Cockpit_Console" + side, [
            box("body", (cx, (CONSOLE_Y0 + CONSOLE_Y1) / 2, (FLOOR_Z + CONSOLE_Z) / 2), (CONSOLE_X1 - CONSOLE_X0, CONSOLE_Y1 - CONSOLE_Y0, CONSOLE_Z - FLOOR_Z), M["shell"], 0.01),
            box("top", (cx, (CONSOLE_Y0 + CONSOLE_Y1) / 2, CONSOLE_Z + 0.004), (CONSOLE_X1 - CONSOLE_X0 + 0.004, CONSOLE_Y1 - CONSOLE_Y0, 0.008), M["panel"], 0.002),
            box("aftpanel", (cx, CONSOLE_Y1 - (0.185 if sx > 0 else 0.22), CONSOLE_Z + 0.011), (0.13, 0.23 if sx > 0 else 0.30, 0.006), M["light"], 0.002),
            box("knobA", (cx + 0.04, CONSOLE_Y1 - 0.15, CONSOLE_Z + 0.022), (0.025, 0.025, 0.018), M["dark"], 0.004),
            box("knobB", (cx - 0.04, CONSOLE_Y1 - 0.15, CONSOLE_Z + 0.022), (0.025, 0.025, 0.018), M["dark"], 0.004),
            box("knobC", (cx, CONSOLE_Y1 - (0.27 if sx > 0 else 0.30), CONSOLE_Z + 0.022), (0.025, 0.025, 0.018), M["dark"], 0.004)]))

    # side stick (right console, forward)
    sx, sy, sz = -(CONSOLE_X0 + CONSOLE_X1) / 2, EY - 0.27, CONSOLE_Z     # console centre line (-0.325)
    statics.append(join("Stick_Base", [box("sb", (sx, sy, sz + 0.012), (0.095, 0.12, 0.024), M["shell"], 0.006),
                                       cyl("boot", (sx, sy, sz + 0.035), 0.032, 0.03, M["dark"], verts=12, bevel=0.006),
                                       box("armrest", (sx, sy + 0.30, sz + 0.03), (0.095, 0.26, 0.05), M["cushion"], 0.015)]))
    grip = join("Stick_Grip", [
        cyl("shaft", (sx, sy, sz + 0.06), 0.012, 0.04, M["metal"], verts=10),
        box("body", (sx, sy - 0.005, sz + 0.13), (0.045, 0.055, 0.11), M["dark"], 0.016, rot=(-12, 0, 0)),
        box("head", (sx, sy - 0.018, sz + 0.192), (0.05, 0.06, 0.035), M["dark"], 0.014, rot=(-12, 0, 0)),
        box("trigger", (sx, sy - 0.04, sz + 0.14), (0.016, 0.012, 0.03), M["metal"], 0.004),
        cyl("hat", (sx, sy - 0.02, sz + 0.212), 0.008, 0.01, M["red"], verts=10)])
    movers.append(origin_at(grip, (sx, sy, sz + 0.04)))
    # NWS, BRAKE LOCK and WING FOLD on a plate ahead of the stick (reachable without letting go of the armrest)
    rc = [box("rc_plate", (sx, sy - 0.20, CONSOLE_Z + 0.004), (0.15, 0.16, 0.008), M["light"], 0.002)]
    def htoggle(name, x, y, capm):
        rc.append(cyl(name + "_ring", (x, y, CONSOLE_Z + 0.012), 0.014, 0.008, M["metal"], verts=12))
        lv = join(name, [cyl(name + "_arm", (x, y, CONSOLE_Z + 0.032), 0.0042, 0.036, M["metal"], verts=8),
                         box(name + "_cap", (x, y, CONSOLE_Z + 0.053), (0.014, 0.014, 0.011), capm, 0.003)])
        origin_at(lv, (x, y, CONSOLE_Z + 0.014))
        lv.data.transform(Matrix.Rotation(math.radians(-TOGGLE_REST), 4, "X"))     # OFF: tilted aft
        return lv
    movers.append(htoggle("SW_BrakeLock", sx + 0.038, sy - 0.17, M["stripe"]))
    movers.append(htoggle("SW_Wings", sx - 0.038, sy - 0.17, M["white"]))
    nws_y = sy - 0.245
    nws = cyl("BTN_NWS", (sx, nws_y, CONSOLE_Z + 0.016), 0.015, 0.016, M["stripe"], verts=14)
    rc.append(cyl("nws_ring", (sx, nws_y, CONSOLE_Z + 0.009), 0.021, 0.006, M["metal"], verts=14))
    movers.append(origin_at(nws, (sx, nws_y, CONSOLE_Z + 0.008)))
    lamps += [lamp_flat("IND_BrakeLock", sx + 0.038, sy - 0.199), lamp_flat("IND_Wings", sx - 0.038, sy - 0.199),
              lamp_flat("IND_NWS", sx + 0.04, nws_y)]
    statics.append(join("Panel_RightConsole", rc))

    # light switches ahead of the throttle (2026-12-22e): exterior, landing, cockpit. Plain levers: the prefab is near its budget.
    LP = frame(((CONSOLE_X0 + CONSOLE_X1) / 2, EY - 0.508, CONSOLE_Z + 0.008), (-1, 0, 0), (0, -1, 0))
    lp = [pbox("lp_plate", LP, 0, 0, 0.002, (0.146, 0.086, 0.004), M["light"], 0)]
    faces.append(pquad("Face_LightPanel", LP, 0, 0, 0.0045, 0.146, 0.086, M["light"]))
    for k, nm in enumerate(("SW_ExtLights", "SW_LandingLight", "SW_CockpitLights")):
        u = -0.046 + k * 0.046; lp.append(pcyl(nm + "_ring", LP, u, 0.012, 0.0065, 0.010, 0.005, M["metal"], 6, bevel=0))
        lv = mesh_obj(nm, [pt(LP, u + a * w, 0.012 + b * w, n) for w, n in ((0.0035, 0.004), (0.0065, 0.042)) for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))],
                      [(3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], M["white"])
        origin_at(lv, pt(LP, u, 0.012, 0.006)); lv.data.transform(Matrix.Rotation(math.radians(TOGGLE_REST), 4, LP[1])); movers.append(lv)      # OFF: tilted aft
    statics.append(join("Panel_Lights", lp))

    # throttle quadrant (left console): raised housing with a slot, twin-grip lever; idle aft, full forward, 0.24 m travel
    # 2026-11-25f: quadrant 8 cm further forward (idle at EY - 0.10) and the lever 5 cm lower (user)
    tx, ty, tz = (CONSOLE_X0 + CONSOLE_X1) / 2, EY - 0.10, CONSOLE_Z     # console centre line (0.325)
    statics.append(join("Throttle_Rail", [
        box("housing", (tx, ty - 0.115, tz + 0.022), (0.105, 0.40, 0.044), M["shell"], 0.008),
        box("slot", (tx, ty - 0.12, tz + 0.045), (0.026, 0.34, 0.004), M["dark"], 0.001),
        box("scaleL", (tx + 0.04, ty - 0.12, tz + 0.045), (0.012, 0.30, 0.002), M["light"], 0.0),
        box("abstop", (tx, ty - 0.215, tz + 0.05), (0.07, 0.006, 0.012), M["stripe"], 0.002),
        box("idlestop", (tx, ty + 0.025, tz + 0.05), (0.07, 0.006, 0.010), M["metal"], 0.002)]))
    lever = join("Throttle_Lever", [
        box("arm", (tx, ty, tz + 0.06), (0.028, 0.036, 0.05), M["metal"], 0.006, rot=(-8, 0, 0)),
        box("yoke", (tx, ty - 0.006, tz + 0.085), (0.09, 0.05, 0.02), M["metal"], 0.006),
        box("gripL", (tx + 0.023, ty - 0.012, tz + 0.14), (0.042, 0.10, 0.095), M["dark"], 0.018, rot=(-14, 0, 0)),
        box("gripR", (tx - 0.023, ty - 0.012, tz + 0.14), (0.042, 0.10, 0.095), M["dark"], 0.018, rot=(-14, 0, 0)),
        box("cap", (tx, ty - 0.035, tz + 0.186), (0.088, 0.06, 0.016), M["dark"], 0.008, rot=(-14, 0, 0)),
        box("fingerlift", (tx, ty - 0.068, tz + 0.10), (0.06, 0.012, 0.018), M["metal"], 0.004),
        box("speedbrake", (tx - 0.046, ty - 0.03, tz + 0.16), (0.008, 0.026, 0.014), M["light"], 0.002),
        cyl("coolie", (tx + 0.022, ty - 0.05, tz + 0.198), 0.009, 0.012, M["metal"], verts=10),
        box("btn", (tx - 0.02, ty - 0.055, tz + 0.196), (0.016, 0.016, 0.01), M["red"], 0.003)])
    movers.append(origin_at(lever, (tx, ty, tz + 0.04)))

    # ---------- seat (reclined 18°), ejection handle, rudder pedals ----------
    rec = 18
    srp = Vector((0, EY - 0.09, SEAT_Z))
    up = Vector((0, math.sin(math.radians(rec)), math.cos(math.radians(rec))))
    def back_pt(d, off=0.0): return srp + up * d + Vector((0, 1, 0)) * off
    statics.append(join("Cockpit_Seat", [
        box("pan", (0, srp.y - 0.22, SEAT_Z - 0.045), (0.44, 0.44, 0.09), M["cushion"], 0.02),
        box("back", tuple(back_pt(0.42, 0.05)), (0.42, 0.10, 0.76), M["cushion"], 0.02, rot=(-rec, 0, 0)),
        box("headbox", tuple(back_pt(0.92, 0.07)), (0.32, 0.18, 0.26), M["shell"], 0.03, rot=(-rec, 0, 0)),
        box("headpad", tuple(back_pt(0.86, -0.02)), (0.26, 0.05, 0.16), M["cushion"], 0.02, rot=(-rec, 0, 0)),
        box("frameL", tuple(back_pt(0.42, 0.10) + Vector((0.225, 0, 0))), (0.035, 0.18, 0.92), M["shell"], 0.01, rot=(-rec, 0, 0)),
        box("frameR", tuple(back_pt(0.42, 0.10) + Vector((-0.225, 0, 0))), (0.035, 0.18, 0.92), M["shell"], 0.01, rot=(-rec, 0, 0)),
        box("bucket", (0, srp.y - 0.12, (FLOOR_Z + SEAT_Z) / 2 - 0.05), (0.47, 0.62, SEAT_Z - FLOOR_Z - 0.10), M["shell"], 0.012),
        cyl("handleL", (0.075, srp.y - 0.45, SEAT_Z - 0.02), 0.011, 0.07, M["stripe"]),
        cyl("handleR", (-0.075, srp.y - 0.45, SEAT_Z - 0.02), 0.011, 0.07, M["stripe"]),
        cyl("handleT", (0, srp.y - 0.45, SEAT_Z + 0.015), 0.011, 0.16, M["stripe"], axis="X")]))
    statics.append(join("Cockpit_Pedals", [
        box("pedL", (0.15, EY - 1.00, FLOOR_Z + 0.16), (0.09, 0.03, 0.18), M["metal"], 0.006, rot=(-20, 0, 0)),
        box("pedR", (-0.15, EY - 1.00, FLOOR_Z + 0.16), (0.09, 0.03, 0.18), M["metal"], 0.006, rot=(-20, 0, 0)),
        box("pedbar", (0, EY - 1.02, FLOOR_Z + 0.06), (0.40, 0.04, 0.04), M["shell"], 0.006)]))

    for o in statics + movers + faces:
        mw = o.matrix_world.copy(); o.parent = root
        o.matrix_parent_inverse = root.matrix_world.inverted(); o.matrix_world = mw
    return root


def poke_through():
    """Cockpit vertices outside the inner canopy glass (above the sill) or outside the tub walls (below it)."""
    bad = {}
    for o in bpy.data.collections[COL].all_objects:
        if o.type != "MESH" or o.name.startswith("Face_"): continue
        n = 0
        for v in o.data.vertices:
            p = o.matrix_world @ v.co
            if not (ST[0]["y"] <= p.y <= ST[-1]["y"]): continue
            w, zs, zt = prof(p.y)
            if p.z > zs + 0.005 and abs(p.x) > canopy_x(p.y, p.z) + 0.012 + 0.002: n += 1
        if n: bad[o.name] = n
    return bad


def fit_report():
    """Clearance between key cockpit points and the inner glass (negative = through the glass)."""
    checks = {}
    for nm, fr in (("wingL", WING_L), ("wingR", WING_R)):
        ou = -WING_HW if nm == "wingL" else WING_HW
        for tag, (u, v) in (("outer_top", (ou, WING_V0 + WING_H / 2)), ("outer_bottom", (ou, WING_V0 - WING_H / 2))):
            p = pt(fr, u, v, 0)
            checks[f"{nm}_{tag}"] = round(canopy_x(p.y, p.z) - abs(p.x), 3) if p.z > prof(p.y)[1] else round(WALL_X - abs(p.x), 3)
    # 2026-11-25c: every corner of each wing panel body (face and 5 cm back) against the side wall and the console top
    # (the old check only looked at two face corners against the glass, and the panels clipped into walls/consoles).
    # Sampled down the outer edge (face and back): below the sill against the wall, at sill height against the coaming
    # lip, above it against the glass. Negative = clipping.
    def wall_at(y): return min(WALL_X, prof(y)[0] - 0.035)
    for nm, fr in (("wingL", WING_L), ("wingR", WING_R)):
        gap, console_gap, where = 9.0, 9.0, ""
        ou = -WING_HW if nm == "wingL" else WING_HW
        for u in (ou, -ou):
            for k in range(13):
                v = WING_V0 - WING_H / 2 + WING_H * k / 12
                for n in (0.0, -0.024):
                    p = pt(fr, u, v, n)
                    w, zs, _ = prof(p.y)
                    if p.z < zs - 0.03: g, tag = wall_at(p.y) - abs(p.x), "wall"
                    elif p.z <= zs + 0.012: g, tag = wall_at(p.y) - coaming_pad(p.y) - abs(p.x), "coaming"
                    else: g, tag = canopy_x(p.y, p.z) - abs(p.x), "glass"
                    if g < gap: gap, where = g, tag
                    if CONSOLE_X0 - 0.01 <= abs(p.x) <= CONSOLE_X1 + 0.01 and CONSOLE_Y0 <= p.y <= CONSOLE_Y1:
                        console_gap = min(console_gap, p.z - (CONSOLE_Z + 0.008))
        checks[f"{nm}_side_gap"] = f"{gap:.3f} ({where})"
        checks[f"{nm}_console_gap"] = round(console_gap, 3) if console_gap < 9 else "not over console"
    hy = PANEL_Y + 0.08
    s80, c80 = math.sin(math.radians(80)), math.cos(math.radians(80))
    st, ct_ = math.sin(math.radians(HUD_TILT_DEG)), math.cos(math.radians(HUD_TILT_DEG))
    gy, gz = hy + 0.005 - HUD_FWD, EZ - 0.005 - HUD_DROP                 # combiner centre
    glass_top_y = gy + 0.125 * ct_                                      # free top edge of the combiner (no top rail)
    checks["hud_glass_top"] = round(canopy_z(0.165, glass_top_y) - (gz + 0.125 * st), 3)
    checks["hud_edge_top"] = round(canopy_z(0.175, glass_top_y + 0.006 * ct_) - (gz + 0.125 * st + 0.006 * ct_), 3)
    checks["head_clear"] = round(canopy_z(0.0, EY + 0.05) - (EZ + 0.15), 3)
    checks["eye_to_panel"] = round(EY - PANEL_Y, 3)
    ped_top = pt(PED, 0, PED_H / 2, 0); main_bottom = pt(MAIN, 0, -0.22, 0)
    checks["pedestal_top_below_panel"] = round(main_bottom.z - ped_top.z, 3)
    checks["side_panel_wall_x"] = round(SIDE_R[0].x, 3)
    checks["over_nose_deg"] = round(math.degrees(math.atan2(EZ - GLARE_Z, EY - (PANEL_Y + 0.03))), 1)
    return checks


build()


def scale_about_eye(k):
    """Bakes a uniform scale about the eye into every cockpit object (mesh data and origin); transforms stay unscaled."""
    for o in bpy.data.collections[COL].all_objects:
        m = o.matrix_world.copy()
        if o.type == "MESH":
            o.data.transform(Matrix.Scale(k, 4))            # uniform scale commutes with the object's rotation
        m.translation = EYE + (m.translation - EYE) * k
        o.matrix_world = m
    bpy.context.view_layer.update()


fit = fit_report()                                          # design space
scale_about_eye(COCKPIT_SCALE)
ST[:] = ST_TRUE                                             # checks below run against the real canopy
tris = 0
for o in bpy.data.collections[COL].all_objects:
    if o.type == "MESH" and not o.name.startswith("Face_"):
        o.data.calc_loop_triangles(); tris += len(o.data.loop_triangles)
result = {"objects": len(bpy.data.collections[COL].all_objects), "tris": tris, "fit": fit, "scale": COCKPIT_SCALE, "poke_through": poke_through(),
          "movers": sorted(o.name for o in bpy.data.collections[COL].all_objects
                           if o.name.startswith(("SW_", "BTN_", "RKR_", "LVR_", "GRD_", "NDL_", "Stick_Grip", "Throttle_Lever")))}
print("COCKPIT_V5", __import__("json").dumps(result))
