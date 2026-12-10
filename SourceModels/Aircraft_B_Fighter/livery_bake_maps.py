"""AeroSim VR livery pipeline, step 1 (2026-12-10): bake surface data onto the existing paint atlas (UVMap).

The airframe's paint atlas (bake_paint.py) is final: changing the livery should not mean rebuilding the geometry, its
UVs, the breakable-part split or the FBX. This script bakes, for every texel of the 2048² atlas, the world position,
the world normal and ambient occlusion, plus a coverage mask, and writes them to livery_maps.npz next to the .blend.
livery_paint.py then paints any scheme in 3D (numpy) from those maps, keeps the panel-line grooves from the existing
normal map, and writes FA18Inspired_BaseColor.png. Nothing in the .blend is changed or saved.

Run headless (the live MCP add-on cannot run the bake operator):
    blender.exe -b FA18Inspired_Airframe.blend --python livery_bake_maps.py
"""
import bpy, numpy as np, os, time

N = 2048
MARGIN = 8
AO_DIST, AO_SAMPLES = 0.8, 32
OUT = os.path.join(os.path.dirname(bpy.data.filepath), "livery_maps.npz")


def paint_objects():
    m = bpy.data.materials["Jet_Paint"]
    return m, [o for o in bpy.data.objects if o.type == "MESH" and any(s.material == m for s in o.material_slots)]


def img(name):
    i = bpy.data.images.get(name)
    if i: bpy.data.images.remove(i)
    i = bpy.data.images.new(name, N, N, alpha=True, float_buffer=True)
    i.colorspace_settings.name = "Non-Color"
    return i


def px(i):
    a = np.empty(N * N * 4, np.float32); i.pixels.foreach_get(a); return a.reshape(N, N, 4)


def run():
    t0 = time.time()
    mat, objs = paint_objects()
    assert all(o.data.get("aerosim_baked_uv") for o in objs), "paint atlas missing: run bake_paint.py first"
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"; sc.cycles.device = "CPU"
    sc.render.bake.target = "IMAGE_TEXTURES"; sc.render.bake.use_selected_to_active = False
    sc.render.bake.margin = MARGIN; sc.render.bake.use_clear = True
    for o in objs:
        o.data.uv_layers["UVMap"].active = True
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.hide_set(False); o.hide_render = False; o.select_set(True)
    bpy.context.view_layer.objects.active = bpy.data.objects.get("Jet_Fuselage") or objs[0]
    if sc.world: sc.world.light_settings.distance = AO_DIST

    nt = mat.node_tree
    out_node = next(n for n in nt.nodes if n.type == "OUTPUT_MATERIAL" and n.is_active_output)
    old_link = out_node.inputs["Surface"].links[0].from_socket if out_node.inputs["Surface"].links else None
    geo = nt.nodes.new("ShaderNodeNewGeometry")
    emit = nt.nodes.new("ShaderNodeEmission"); emit.inputs["Strength"].default_value = 1.0
    target = nt.nodes.new("ShaderNodeTexImage"); nt.nodes.active = target
    nt.links.new(emit.outputs["Emission"], out_node.inputs["Surface"])
    res = {}

    def bake(kind, name, socket=None, samples=1, **kw):
        i = img(name); target.image = i; nt.nodes.active = target
        if socket is not None:
            for l in list(emit.inputs["Color"].links): nt.links.remove(l)
            nt.links.new(geo.outputs[socket], emit.inputs["Color"])
        sc.cycles.samples = samples
        bpy.ops.object.bake(type=kind, margin=MARGIN, use_clear=True, **kw)
        res[name] = round(time.time() - t0, 1)
        return px(i)

    # Coverage: emission of 1 with margin 0 marks texels that belong to a face.
    sc.render.bake.margin = 0
    for l in list(emit.inputs["Color"].links): nt.links.remove(l)
    emit.inputs["Color"].default_value = (1, 1, 1, 1)
    i = img("_cov"); target.image = i
    sc.cycles.samples = 1
    bpy.ops.object.bake(type="EMIT", margin=0, use_clear=True)
    cov = px(i)[..., 0] > 0.5
    sc.render.bake.margin = MARGIN
    pos = bake("EMIT", "_pos", "Position")[..., :3]
    nrm = bake("EMIT", "_nrm", "Normal")[..., :3]
    # AO with the real material back in place (emission does not matter for AO, but keep the graph honest)
    nt.links.new(old_link, out_node.inputs["Surface"]) if old_link else None
    ao = bake("AO", "_ao", None, AO_SAMPLES)[..., 0]

    for n in (geo, emit, target): nt.nodes.remove(n)
    np.savez_compressed(OUT, pos=pos.astype(np.float32), nrm=nrm.astype(np.float32), ao=ao.astype(np.float32), cov=cov)
    return {"objects": len(objs), "coverage": float(cov.mean()), "timing": res, "total_s": round(time.time() - t0, 1),
            "out": OUT, "pos_min": pos[cov].min(0).round(2).tolist(), "pos_max": pos[cov].max(0).round(2).tolist()}


if __name__ != "aerosim_import":
    print("LIVERY_MAPS", run())
