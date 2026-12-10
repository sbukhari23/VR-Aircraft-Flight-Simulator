"""Exports the CockpitAssembly collection (root empty at the origin, meshes with hinge origins, Face_* quads)."""
import bpy
OUT = r"C:\Users\Mustafa\VRFS\Assets\AeroSimVR\Art\Aircraft\FA18Inspired\Cockpit\FA18Inspired_Cockpit.fbx"
bpy.ops.object.select_all(action="DESELECT")
objs = list(bpy.data.collections["CockpitAssembly"].all_objects)
for o in objs: o.hide_set(False); o.select_set(True)
bpy.context.view_layer.objects.active = objs[0]
bpy.ops.export_scene.fbx(filepath=OUT, use_selection=True, object_types={"MESH", "EMPTY"}, axis_forward="-Z", axis_up="Y",
                         bake_space_transform=True, apply_unit_scale=True, apply_scale_options="FBX_SCALE_NONE",
                         use_mesh_modifiers=True, mesh_smooth_type="OFF", add_leaf_bones=False, path_mode="AUTO", embed_textures=False)
print("EXPORTED", OUT, len(objs))
