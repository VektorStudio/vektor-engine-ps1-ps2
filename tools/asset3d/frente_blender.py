# blender -b --factory-startup --python tools/asset3d/frente_blender.py -- <modelo.glb> <saida.png> [textura.png]
# A foto de frente de um asset (sem luz, a textura sem filtro como no PS1), enquadrada pela altura do modelo, 512 x 512
# com o fundo preto: a mesma moldura da imagem de origem recortada (tools/asset3d/comparar_modelos.py). Com uma textura
# no 3º argumento, ela entra no lugar da que vem no .glb (a versão reduzida para o PS1).
import sys

import bpy
from mathutils import Vector

a = sys.argv[sys.argv.index("--") + 1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=a[0])
objs = [o for o in bpy.context.scene.objects if o.type == "MESH"]
for o in objs:
    for slot in o.material_slots:
        m = slot.material
        if m is None or not m.use_nodes:
            continue
        nt = m.node_tree
        tex = next((n for n in nt.nodes if n.type == "TEX_IMAGE"), None)
        if tex is None:
            continue
        if len(a) > 2:
            tex.image = bpy.data.images.load(a[2])
        tex.interpolation = "Closest"
        for n in list(nt.nodes):
            if n.name != tex.name:  # o "is" não serve: o bpy cria um objeto Python novo a cada acesso ao nó
                nt.nodes.remove(n)
        em = nt.nodes.new("ShaderNodeEmission")
        out = nt.nodes.new("ShaderNodeOutputMaterial")
        nt.links.new(tex.outputs["Color"], em.inputs["Color"])
        nt.links.new(em.outputs["Emission"], out.inputs["Surface"])
pts = [o.matrix_world @ Vector(c) for o in objs for c in o.bound_box]
lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
centro, H = (lo + hi) / 2, hi.z - lo.z
sc = bpy.context.scene
motores = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
sc.render.engine = "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in motores else "BLENDER_EEVEE"
sc.view_settings.view_transform = "Standard"
sc.world = bpy.data.worlds.new("fundo")
sc.world.color = (0, 0, 0)
sc.render.film_transparent = True  # o recorte do comparar_modelos usa o alfa
sc.render.image_settings.color_mode = "RGBA"
sc.render.resolution_x = sc.render.resolution_y = 512
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
sc.collection.objects.link(cam)
sc.camera = cam
cam.data.type = "ORTHO"
cam.data.ortho_scale = H * 1.1
d = Vector((0, 1, 0))
cam.location = centro - d * 5
cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
sc.render.filepath = a[1]
bpy.ops.render.render(write_still=True)
print("[FRENTE OK]", a[1])
