"""Exports Jet_Fuselage and its children (surfaces, gear, rails, canopy, PilotEye) to the Unity project.
Forward -Z, up Y, bake space transform; nothing is parented under offset empties."""
import bpy
OUT = r"C:\Users\Mustafa\VRFS\Assets\AeroSimVR\Art\Aircraft\FA18Inspired\FA18Inspired.fbx"
fus = bpy.data.objects["Jet_Fuselage"]
bpy.ops.object.select_all(action="DESELECT")
for o in [fus] + list(fus.children_recursive):
    o.hide_set(False); o.select_set(True)
bpy.context.view_layer.objects.active = fus
bpy.ops.export_scene.fbx(filepath=OUT, use_selection=True, object_types={"MESH", "EMPTY"}, axis_forward="-Z", axis_up="Y",
                         bake_space_transform=True, apply_unit_scale=True, apply_scale_options="FBX_SCALE_NONE",
                         use_mesh_modifiers=True, mesh_smooth_type="OFF", add_leaf_bones=False, path_mode="AUTO",
                         embed_textures=False, use_custom_props=False)
print("EXPORTED", OUT, len(bpy.context.selected_objects))
