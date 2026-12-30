# blender -b --python fotos_glb.py -- <in.glb> <saida.png>
# Foto 4 vistas (frente, lado, costas, 3/4) do .glb, malha cinza + arestas, numa folha só.
import bpy, sys, math
from mathutils import Vector

a = sys.argv[sys.argv.index("--") + 1:]
src, dst = a[0], a[1]
textura = len(a) > 2 and "textura" in a[2:]
cabeca = "cabeca" in a[2:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src)
objs = [o for o in bpy.context.scene.objects if o.type == "MESH"]
tris = 0
for o in objs:
    o.data.calc_loop_triangles(); tris += len(o.data.loop_triangles)
pts = [o.matrix_world @ Vector(c) for o in objs for c in o.bound_box]
lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
centro, tam = (lo + hi) / 2, max(hi - lo)
print("TRIANGULOS", tris, "TAMANHO", tuple(round(v, 3) for v in (hi - lo)))

mat = bpy.data.materials.new("cinza"); mat.use_nodes = True
_bsdf = next((n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None) or mat.node_tree.nodes.new("ShaderNodeBsdfPrincipled")  # o nome muda com a língua do Blender
_bsdf.inputs["Base Color"].default_value = (0.6, 0.6, 0.6, 1)
if not _bsdf.outputs[0].links:
    _out = next((n for n in mat.node_tree.nodes if n.type == "OUTPUT_MATERIAL"), None) or mat.node_tree.nodes.new("ShaderNodeOutputMaterial")
    mat.node_tree.links.new(_bsdf.outputs[0], _out.inputs[0])
for o in objs:
    if not textura:
        o.data.materials.clear(); o.data.materials.append(mat)

sc = bpy.context.scene
sc.render.engine = "BLENDER_WORKBENCH"
sc.display.shading.light = "STUDIO"; sc.display.shading.color_type = "TEXTURE" if textura else "SINGLE"
sc.display.shading.single_color = (0.7, 0.7, 0.7)
sc.display.shading.show_object_outline = True
if textura: sc.display.shading.light = "FLAT"
sc.render.resolution_x = sc.render.resolution_y = 512
w = bpy.data.worlds.new("w"); sc.world = w
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam)
cam.data.type = "ORTHO"; cam.data.ortho_scale = tam * (0.2 if cabeca else 1.15); sc.camera = cam
if cabeca:
    centro = centro.copy(); centro[2] = hi[2] - tam * 0.09

# eixo "para cima" = o maior lado do modelo (glTF importa Y-up como Z-up)
up = max(range(3), key=lambda i: (hi - lo)[i])
import os
frames = []
for i, ang in enumerate([0, 90, 180, 45] if not cabeca else [0, 45, 90, 270]):
    r = math.radians(ang); d = tam * 3
    off = Vector((math.sin(r) * d, -math.cos(r) * d, 0)) if up == 2 else Vector((math.sin(r) * d, 0, math.cos(r) * d))
    cam.location = centro + off
    cam.rotation_euler = (centro - cam.location).to_track_quat("-Z", "Y").to_euler()
    f = dst.replace(".png", f"_{i}.png"); sc.render.filepath = f
    bpy.ops.render.render(write_still=True); frames.append(f)

img = [bpy.data.images.load(f) for f in frames]
W = 512; out = bpy.data.images.new("folha", W * 4, W)
px = [0.0] * (W * 4 * W * 4)
for k, im in enumerate(img):
    p = list(im.pixels)
    for y in range(W):
        px[(y * W * 4 + k * W) * 4:(y * W * 4 + k * W + W) * 4] = p[y * W * 4:(y + 1) * W * 4]
out.pixels = px; out.filepath_raw = dst; out.file_format = "PNG"; out.save()
for f in frames: os.remove(f)
