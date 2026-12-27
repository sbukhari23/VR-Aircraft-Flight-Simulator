"""Splits the breakable panels out of Jet_Fuselage (2026-12-10): inner wings Jet_Wing_L/R and vertical fins
Jet_Fin_L/R, so Unity can detach them in a crash or overstress (AircraftDamage / BreakablePart).

build_airframe_v2.py joins every generated part into Jet_Fuselage without welding, so each wing and fin is still its
own mesh island. This script classifies the islands by their bounds and moves them into separate objects, keeping the
baked paint UVs, normals and material (no re-bake needed). New objects keep the identity transform (origin at the
aircraft origin) and are parented to Jet_Fuselage, like the other parts, so the FBX export places them correctly.

Live session: exec this file. It is idempotent (does nothing if the parts exist). Pipeline: rebuild() → paint →
bake → revert → split_breakables.py → save → export. Sets result = {...}.
"""
import bpy, bmesh

FUS_NAME = "Jet_Fuselage"
PARTS = ("Jet_Wing_L", "Jet_Wing_R", "Jet_Fin_L", "Jet_Fin_R", "Drop_Tank")


def classify(lo, hi):
    """Island bounds (Blender coords: nose -Y, up +Z, pilot's left +X) → part name or None."""
    sx = (lo.x + hi.x) / 2
    # inner wing panel: root x ≈ 1.15 (inside the fairing) to the fold line (x ≈ 4.65), thin, low
    if abs(sx) > 2.2 and min(abs(lo.x), abs(hi.x)) > 1.0 and (hi.z - lo.z) < 0.7 and hi.z < 0.8:
        return "Jet_Wing_L" if sx > 0 else "Jet_Wing_R"
    # centre-line tank: hangs below the body
    if lo.z < -1.5 and hi.z < -0.8 and abs(sx) < 0.1:
        return "Drop_Tank"
    # vertical fin: tall (top above 2.5 m), root near x ≈ ±0.95
    if (hi.z > 2.5 or lo.z > 1.5) and 0.4 < abs(sx) < 2.6:      # with the fairings at its tip
        return "Jet_Fin_L" if sx > 0 else "Jet_Fin_R"
    return None


def islands(bm):
    bm.faces.ensure_lookup_table()
    seen, out = set(), []
    for f in bm.faces:
        if f.index in seen: continue
        stack, isl = [f], []
        seen.add(f.index)
        while stack:
            g = stack.pop(); isl.append(g)
            for e in g.edges:
                for h in e.link_faces:
                    if h.index not in seen:
                        seen.add(h.index); stack.append(h)
        out.append(isl)
    return out


def run():
    fus = bpy.data.objects[FUS_NAME]
    if all(bpy.data.objects.get(n) for n in PARTS):
        return {"status": "already split", "parts": list(PARTS)}
    assert fus.matrix_world.is_identity if hasattr(fus.matrix_world, "is_identity") else True
    bm = bmesh.new(); bm.from_mesh(fus.data)
    groups = {n: set() for n in PARTS}
    for isl in islands(bm):
        vs = {v for f in isl for v in f.verts}
        lo = vs.__iter__().__next__().co.copy(); hi = lo.copy()
        for v in vs:
            lo.x, lo.y, lo.z = min(lo.x, v.co.x), min(lo.y, v.co.y), min(lo.z, v.co.z)
            hi.x, hi.y, hi.z = max(hi.x, v.co.x), max(hi.y, v.co.y), max(hi.z, v.co.z)
        name = classify(lo, hi)
        if name: groups[name].update(f.index for f in isl)
    bm.free()
    missing = [n for n, g in groups.items() if not g]
    if missing:
        return {"status": "error", "missing": missing}

    made = {}
    for name, faces in groups.items():
        me = fus.data.copy(); me.name = name
        b = bmesh.new(); b.from_mesh(me); b.faces.ensure_lookup_table()
        bmesh.ops.delete(b, geom=[f for f in b.faces if f.index not in faces], context="FACES")
        b.to_mesh(me); b.free()
        o = bpy.data.objects.new(name, me)
        fus.users_collection[0].objects.link(o)
        o.matrix_world = fus.matrix_world.copy()
        o.parent = fus; o.matrix_parent_inverse = fus.matrix_world.inverted()
        made[name] = len(me.polygons)
    all_faces = set().union(*groups.values())
    b = bmesh.new(); b.from_mesh(fus.data); b.faces.ensure_lookup_table()
    bmesh.ops.delete(b, geom=[f for f in b.faces if f.index in all_faces], context="FACES")
    b.to_mesh(fus.data); b.free()
    fus.data.update()
    return {"status": "split", "faces": made, "fuselage_faces": len(fus.data.polygons)}


result = run()
print("SPLIT_BREAKABLES", result)
