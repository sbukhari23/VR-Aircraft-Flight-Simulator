"""F-22-inspired airframe: paint atlas and surface maps (2026-12-22).

Headless, because the live add-on cannot run the bake operator:
    blender.exe -b F22Inspired_Airframe.blend --python bake_maps_f22.py
1. Stores a region per face (0 paint, 0.5 burnt metal, 1 dark) from the generator's UV patches; the tyres are
   dark patches too.
2. Smart-UV atlas for every Jet_Paint mesh.  3. Bakes position, normal, region, ambient occlusion and coverage to
   f22_maps.npz for f22_paint.py.  4. Saves the .blend (File > Revert in the live session afterwards).
"""
import bpy, math, os, time
import numpy as np

HERE = os.path.dirname(bpy.data.filepath)
OLD = r"C:\Users\Mustafa\VRFS\Assets\AeroSimVR\Art\Aircraft\FA18Inspired\Textures\FA18Inspired_BaseColor.png"
N, MARGIN = 2048, 8
t0 = time.time()
mat = bpy.data.materials["Jet_Paint"]
objs = [o for o in bpy.data.objects if o.type == "MESH" and any(s.material == mat for s in o.material_slots)]
old = bpy.data.images.load(OLD, check_existing=False)
W, H = old.size; op = np.empty(W * H * 4, np.float32); old.pixels.foreach_get(op); op = op.reshape(H, W, 4)

for o in objs:
    me = o.data; uv = me.uv_layers.active.data
    if "region" in me.attributes:
        me.attributes.remove(me.attributes["region"])
    vals = np.zeros(len(me.polygons), np.float32)
    for p in me.polygons:
        c = np.mean([uv[i].uv[:] for i in p.loop_indices], axis=0)
        if c[0] > 0.96 and c[1] < 0.10: vals[p.index] = 1.0 if c[1] < 0.05 else 0.5
    a = me.attributes.new("region", "FLOAT", "FACE"); a.data.foreach_set("value", vals)
    while len(me.uv_layers): me.uv_layers.remove(me.uv_layers[0])
    me.uv_layers.new(name="UVMap")

bpy.ops.object.select_all(action="DESELECT")
for o in objs:
    o.hide_set(False); o.hide_render = False; o.select_set(True)
    idx = [i for i, s in enumerate(o.material_slots) if s.material == mat]
    for p in o.data.polygons: p.select = p.material_index in idx
bpy.context.view_layer.objects.active = bpy.data.objects["Jet_Fuselage"]
bpy.ops.object.mode_set(mode="EDIT")
bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.003, area_weight=0.0, correct_aspect=True, scale_to_bounds=False)
bpy.ops.uv.average_islands_scale(); bpy.ops.uv.pack_islands(rotate=True, margin=0.003)
bpy.ops.object.mode_set(mode="OBJECT")

sc = bpy.context.scene
sc.render.engine = "CYCLES"; sc.cycles.device = "CPU"
sc.render.bake.target = "IMAGE_TEXTURES"; sc.render.bake.use_selected_to_active = False
if sc.world: sc.world.light_settings.distance = 0.8
nt = mat.node_tree
out = next(n for n in nt.nodes if n.type == "OUTPUT_MATERIAL" and n.is_active_output)
prev = out.inputs["Surface"].links[0].from_socket
geo = nt.nodes.new("ShaderNodeNewGeometry"); att = nt.nodes.new("ShaderNodeAttribute"); att.attribute_name = "region"
em = nt.nodes.new("ShaderNodeEmission"); tgt = nt.nodes.new("ShaderNodeTexImage")
nt.links.new(em.outputs[0], out.inputs["Surface"])


def bake(kind, socket=None, margin=MARGIN, samples=1):
    img = bpy.data.images.new("_b", N, N, alpha=True, float_buffer=True); img.colorspace_settings.name = "Non-Color"
    tgt.image = img; nt.nodes.active = tgt
    for l in list(em.inputs["Color"].links): nt.links.remove(l)
    if socket: nt.links.new(socket, em.inputs["Color"])
    else: em.inputs["Color"].default_value = (1, 1, 1, 1)
    sc.cycles.samples = samples; sc.render.bake.margin = margin
    bpy.ops.object.bake(type=kind, margin=margin, use_clear=True)
    a = np.empty(N * N * 4, np.float32); img.pixels.foreach_get(a); bpy.data.images.remove(img)
    return a.reshape(N, N, 4)


cov = bake("EMIT", None, 0)[..., 0] > .5
pos = bake("EMIT", geo.outputs["Position"])[..., :3]
nrm = bake("EMIT", geo.outputs["Normal"])[..., :3]
reg = bake("EMIT", att.outputs["Fac"])[..., 0]
nt.links.new(prev, out.inputs["Surface"])
ao = bake("AO", None, MARGIN, 32)[..., 0]
for n in (geo, att, em, tgt): nt.nodes.remove(n)
bpy.data.images.remove(old)
np.savez_compressed(os.path.join(HERE, "f22_maps.npz"), pos=pos, nrm=nrm, reg=reg, ao=ao, cov=cov)
for o in objs: o.data["aerosim_baked_uv"] = True
bpy.ops.wm.save_mainfile()
print("F22_MAPS", len(objs), "coverage", round(float(cov.mean()), 3), "seconds", round(time.time() - t0, 1))
