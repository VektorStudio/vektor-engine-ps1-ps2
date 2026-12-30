import bpy, sys
a = sys.argv[sys.argv.index("--")+1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=a[0])
arm = [o for o in bpy.context.scene.objects if o.type == "ARMATURE"][0]
arm.animation_data_create()
print("ACOES", [x.name for x in bpy.data.actions])
bpy.ops.wm.save_as_mainfile(filepath=a[1])
