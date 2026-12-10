"""AeroSim VR (2026-11-25b): bake the airframe paint with Cycles onto a proper, non-overlapping UV atlas.

Why: the generator's planar "quadrant" UVs overlap (every up-facing face shares the top quadrant), so the numpy paint
from paint_texture.py had no lighting information and could not hold occlusion. This script keeps that paint as the
*source* and renders the final textures in Blender:
  1. Every mesh using Jet_Paint: the current planar layer is renamed PlanarUV, a new "UVMap" is Smart-UV-projected
     for all parts together (painted faces only; the canopy glass is left out of the atlas).
  2. Cycles bakes, into 2048² images on UVMap: DIFFUSE colour (the planar paint), AMBIENT OCCLUSION (0.8 m), and a
     tangent-space NORMAL (panel-line grooves re-expressed in the new tangents).
  3. BaseColor = paint × mix(1, AO, AO_STRENGTH), AO softened 1 px. Written over the Unity textures (same GUIDs).
  4. Jet_Paint reads the baked images on UVMap; PlanarUV is removed so the FBX carries one UV set.
Run live (Blender MCP add-on) AFTER build_airframe_v2.rebuild() and paint_texture.py; refuses to run twice on the
same meshes (mesh["aerosim_baked_uv"]) because the planar source would be gone."""
import bpy, numpy as np, math, time

OUT = r"C:\Users\Mustafa\VRFS\Assets\AeroSimVR\Art\Aircraft\FA18Inspired\Textures"
N = 2048
AO_DIST, AO_SAMPLES, AO_STRENGTH = 0.8, 24, 0.55
MARGIN = 8


def paint_objects():
    m = bpy.data.materials["Jet_Paint"]
    return m, [o for o in bpy.data.objects if o.type == "MESH" and any(s.material == m for s in o.material_slots)]


def new_image(name, colorspace):
    img = bpy.data.images.get(name)
    if img: bpy.data.images.remove(img)
    img = bpy.data.images.new(name, N, N, alpha=False, float_buffer=True)
    img.colorspace_settings.name = colorspace
    return img


def pixels(img):
    a = np.empty(N * N * 4, np.float32); img.pixels.foreach_get(a); return a.reshape(N, N, 4)


def blur(a, k=1):
    for _ in range(k):
        a = (a + np.roll(a, 1, 0) + np.roll(a, -1, 0) + np.roll(a, 1, 1) + np.roll(a, -1, 1)) / 5.0
    return a


def save_png(name, rgb, colorspace):
    img = bpy.data.images.get(name) or bpy.data.images.new(name, N, N, alpha=False)
    if tuple(img.size) != (N, N): img.scale(N, N)
    img.colorspace_settings.name = colorspace
    px = np.ones((N, N, 4), np.float32); px[..., :3] = np.clip(rgb, 0, 1)
    img.pixels.foreach_set(px.ravel())
    img.filepath_raw = OUT + "\\" + name; img.file_format = "PNG"; img.save()
    return img


def run():
    t0 = time.time()
    mat, objs = paint_objects()
    if any(o.data.get("aerosim_baked_uv") for o in objs):
        raise RuntimeError("UVs already baked: run build_airframe_v2.rebuild() and paint_texture.py first")
    sc = bpy.context.scene
    glass = bpy.data.materials.get("Jet_Glass")

    # ---- 1. UV layers: PlanarUV (source) + new UVMap (atlas) ----
    for o in objs:
        uv = o.data.uv_layers
        src = uv.active
        src.name = "PlanarUV"
        dst = uv.new(name="UVMap", do_init=True)
        uv.active = dst
    if bpy.context.object and bpy.context.object.mode != "OBJECT":
        bpy.ops.object.mode_set(mode="OBJECT")
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.hide_set(False); o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    paint_idx = {o.name: [i for i, s in enumerate(o.material_slots) if s.material == mat] for o in objs}
    for o in objs:                                     # select painted faces only (canopy glass stays out of the atlas)
        for p in o.data.polygons:
            p.select = p.material_index in paint_idx[o.name]
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.004, area_weight=0.0,
                             correct_aspect=True, scale_to_bounds=False)
    bpy.ops.uv.pack_islands(rotate=True, margin=0.004)
    bpy.ops.object.mode_set(mode="OBJECT")

    # ---- 2. bake setup: source images read PlanarUV, a target node is active in both materials ----
    nt = mat.node_tree
    uvn = nt.nodes.new("ShaderNodeUVMap"); uvn.uv_map = "PlanarUV"; uvn.name = "BakeSrcUV"
    for n in ("BaseColor", "NormalTex"):
        nt.links.new(uvn.outputs["UV"], nt.nodes[n].inputs["Vector"])
    nt.nodes["Normal Map"].uv_map = "PlanarUV"
    targets = []
    for m in [mat] + ([glass] if glass else []):
        if not m.use_nodes: m.use_nodes = True
        tn = m.node_tree.nodes.new("ShaderNodeTexImage"); tn.name = "BakeTarget"
        m.node_tree.nodes.active = tn; targets.append((m, tn))

    keep = (sc.render.engine, sc.cycles.samples, sc.render.bake.margin, sc.render.bake.use_clear)
    sc.render.engine = "CYCLES"; sc.render.bake.margin = MARGIN; sc.render.bake.use_clear = True
    sc.render.bake.target = "IMAGE_TEXTURES"; sc.render.bake.use_selected_to_active = False
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = bpy.data.objects.get("Jet_Fuselage") or objs[0]
    world = sc.world
    if world: world.light_settings.distance = AO_DIST
    out = {}

    def bake(kind, img_name, colorspace, samples, **kw):
        img = new_image(img_name, colorspace)
        for m, tn in targets: tn.image = img; m.node_tree.nodes.active = tn
        sc.cycles.samples = samples
        bpy.ops.object.bake(type=kind, margin=MARGIN, use_clear=True, **kw)
        out[kind] = round(time.time() - t0, 1)
        return pixels(img)

    col = bake("DIFFUSE", "_bake_color", "Non-Color", 1, pass_filter={"COLOR"})
    ao = bake("AO", "_bake_ao", "Non-Color", AO_SAMPLES)
    nrm = bake("NORMAL", "_bake_normal", "Non-Color", 1, normal_space="TANGENT")
    sc.render.engine, sc.cycles.samples, sc.render.bake.margin, sc.render.bake.use_clear = keep

    # ---- 3. composite and write the Unity textures ----
    a = blur(ao[..., 0], 1)
    shade = 1.0 - AO_STRENGTH * (1.0 - a)
    base = col[..., :3] * shade[..., None]
    # colour bake is linear; the PNG is sRGB
    srgb = np.where(base <= 0.0031308, base * 12.92, 1.055 * np.power(np.clip(base, 0, None), 1 / 2.4) - 0.055)
    save_png("FA18Inspired_BaseColor.png", srgb, "sRGB")
    save_png("FA18Inspired_Normal.png", nrm[..., :3], "Non-Color")

    # ---- 4. material back to plain textures on UVMap; drop the planar source layer ----
    for m, tn in targets: m.node_tree.nodes.remove(tn)
    nt.nodes.remove(uvn)
    nt.nodes["Normal Map"].uv_map = ""
    for n in ("BaseColor", "NormalTex"):
        nt.nodes[n].image.reload()
    for nm in ("_bake_color", "_bake_ao", "_bake_normal"):
        img = bpy.data.images.get(nm)
        if img: bpy.data.images.remove(img)
    for o in objs:
        uv = o.data.uv_layers
        if "PlanarUV" in uv: uv.remove(uv["PlanarUV"])
        uv["UVMap"].active = True; uv["UVMap"].active_render = True
        o.data["aerosim_baked_uv"] = True
    return {"objects": len(objs), "timing_s": out, "total_s": round(time.time() - t0, 1),
            "ao_mean": round(float(a.mean()), 3), "out": OUT}


if __name__ != "aerosim_import":
    # NOTE: inside the live MCP add-on, bpy.ops.object.bake reports "No valid selected objects" (its timer context does
    # not expose the selection to the bake job). Run this one headless on the saved file and reload it in the session:
    #   blender.exe -b FA18Inspired_Airframe.blend --python bake_paint.py    (then File > Revert in the live session)
    result = run()
    if bpy.app.background:
        bpy.ops.wm.save_mainfile()
        print("BAKE_PAINT", result)
