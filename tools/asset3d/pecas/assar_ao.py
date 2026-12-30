# blender -b --factory-startup --python tools/assar_ao.py -- <malha_atlas.glb> <ao.png> [lado]
# a oclusão de ambiente assada na UV (Cycles, CPU): as dobras, as axilas, debaixo da lapela e do queixo escurecem
import bpy, sys
a = sys.argv[sys.argv.index("--")+1:]
lado = int(a[2]) if len(a) > 2 else 512
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=a[0])
o = [o for o in bpy.context.scene.objects if o.type == "MESH"][0]
bpy.context.view_layer.objects.active = o; o.select_set(True)
img = bpy.data.images.new("ao", lado, lado)
m = o.data.materials[0]; nt = m.node_tree
n = nt.nodes.new("ShaderNodeTexImage"); n.image = img; nt.nodes.active = n
sc = bpy.context.scene; sc.render.engine = "CYCLES"; sc.cycles.device = "CPU"; sc.cycles.samples = 96
sc.world = bpy.data.worlds.new("w")
sc.render.bake.margin = 6
bpy.ops.object.bake(type="AO")
img.filepath_raw = a[1]; img.file_format = "PNG"; img.save()
print("[AO OK]", a[1])
