"""Review renders from the live session (Workbench, material colours). exec() then call shots(prefix, views).
Temporarily creates a camera; restores the scene camera and render settings afterwards. Writes PNGs to OUT."""
import bpy, math
from mathutils import Vector

import os
# Output folder: AEROSIM_RENDER_DIR if set (or assign OUT after exec), else "renders" next to the .blend.
OUT = os.environ.get("AEROSIM_RENDER_DIR") or os.path.join(os.path.dirname(bpy.data.filepath) or ".", "renders")

VIEWS = {
    # name: (location, look_at, lens or ortho scale, ortho?)
    "side": ((26, -1.0, 0.6), (0, -1.0, 0.6), 21, True),
    "top": ((0, -0.4, 30), (0, -0.4, 0), 21, True),
    "front": ((0, -40, 0.7), (0, 0, 0.7), 15, True),
    "front34": ((7.5, -16.0, 3.2), (0, -5.0, 0.6), 40, False),
    "nose_side": ((7.0, -6.0, 1.0), (0, -6.0, 0.7), 8.5, True),
    "rear34": ((-8, 14, 4.5), (0, 2, 0.5), 35, False),
}


def shots(prefix, names, eye=None, res=(1600, 900), color="MATERIAL"):
    sc = bpy.context.scene
    keep = (sc.camera, sc.render.resolution_x, sc.render.resolution_y, sc.render.filepath, sc.display.shading.color_type)
    cam = bpy.data.objects.new("TmpReviewCam", bpy.data.cameras.new("TmpReviewCam"))
    sc.collection.objects.link(cam)
    sc.camera = cam
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.display.shading.color_type = color          # "TEXTURE" shows the baked paint
    out = []
    try:
        for n in names:
            if n == "eye":
                loc, look, lens, ortho = (Vector(eye), Vector(eye) + Vector((0, -1, -0.30)), 13, False)
            elif n == "eye_wide":
                loc, look, lens, ortho = (Vector(eye), Vector(eye) + Vector((0, -1, -0.12)), 10, False)
            else:
                loc, look, lens, ortho = VIEWS[n]
            cam.location = Vector(loc)
            cam.rotation_euler = (Vector(look) - Vector(loc)).normalized().to_track_quat("-Z", "Y").to_euler()
            cam.data.type = "ORTHO" if ortho else "PERSP"
            if ortho: cam.data.ortho_scale = lens
            else: cam.data.lens = lens
            cam.data.clip_start = 0.01
            os.makedirs(OUT, exist_ok=True)
            sc.render.filepath = os.path.join(OUT, prefix + "_" + n + ".png")
            bpy.ops.render.render(write_still=True)
            out.append(sc.render.filepath)
    finally:
        sc.camera, sc.render.resolution_x, sc.render.resolution_y, sc.render.filepath, sc.display.shading.color_type = keep
        bpy.data.objects.remove(cam)
    return out
