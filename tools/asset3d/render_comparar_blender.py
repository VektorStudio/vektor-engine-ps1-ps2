# blender -b --factory-startup --python tools/asset3d/render_comparar_blender.py -- <alta_cor.glb> <baixa.glb> <pasta> \
#         [textura.png ...]
# As fotos da conferência de qualidade (tools/asset3d/qualidade_ps1.py): a malha alta do TRELLIS.2 com a cor nos vértices
# (a referência) e a malha baixa com cada textura candidata, nas mesmas câmeras ortográficas (frente, lado, costas e o
# rosto de perto), sem luz (emissão pura: compara a cor, não o sombreado) e sem filtro na textura (Closest, como o PS1).
# Grava <pasta>/ref_<vista>.png e <pasta>/<nome_da_textura>_<vista>.png.
import os
import sys

import bpy
from mathutils import Vector

a = sys.argv[sys.argv.index("--") + 1:]
alta_arq, baixa_arq, pasta = a[0], a[1], a[2]
texturas = a[3:]
os.makedirs(pasta, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)


def importar(arq):
    antes = set(bpy.context.scene.objects)
    bpy.ops.import_scene.gltf(filepath=arq)
    novos = [o for o in bpy.context.scene.objects if o not in antes and o.type == "MESH"]
    for o in bpy.context.scene.objects:
        o.select_set(o in novos)
    bpy.context.view_layer.objects.active = novos[0]
    if len(novos) > 1:
        bpy.ops.object.join()
    return bpy.context.view_layer.objects.active


alta = importar(alta_arq)
baixa = importar(baixa_arq)


def emissao(cor_no):
    m = bpy.data.materials.new("emissao")
    m.use_nodes = True
    nt = m.node_tree
    for n in list(nt.nodes):
        nt.nodes.remove(n)
    c = cor_no(nt)
    em = nt.nodes.new("ShaderNodeEmission")
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    nt.links.new(c, em.inputs["Color"])
    nt.links.new(em.outputs["Emission"], out.inputs["Surface"])
    return m, nt


ca = alta.data.color_attributes[0].name
m_alta, _ = emissao(lambda nt: (lambda n: (setattr(n, "layer_name", ca), n.outputs["Color"])[1])(nt.nodes.new("ShaderNodeVertexColor")))
alta.data.materials.clear()
alta.data.materials.append(m_alta)
img_no = {}


def m_baixa_fn(nt):
    n = nt.nodes.new("ShaderNodeTexImage")
    n.interpolation = "Closest"
    img_no["no"] = n
    return n.outputs["Color"]


m_baixa, _ = emissao(m_baixa_fn)
baixa.data.materials.clear()
baixa.data.materials.append(m_baixa)

sc = bpy.context.scene
sc.render.engine = "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items] else "BLENDER_EEVEE"
sc.view_settings.view_transform = "Standard"
sc.render.film_transparent = False
sc.world = bpy.data.worlds.new("fundo")
sc.world.color = (0, 0, 0)
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
sc.collection.objects.link(cam)
sc.camera = cam
cam.data.type = "ORTHO"
pts = [alta.matrix_world @ Vector(c) for c in alta.bound_box]
lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
centro, H = (lo + hi) / 2, hi.z - lo.z
# as vistas: (nome, direção da câmera para o centro, o centro, a escala, a resolução)
cab = Vector((centro.x, centro.y, hi.z - 0.09 * H))
VISTAS = [("frente", Vector((0, 1, 0)), centro, H * 1.1, (240, 360)),
          ("lado", Vector((-1, 0, 0)), centro, H * 1.1, (240, 360)),
          ("costas", Vector((0, -1, 0)), centro, H * 1.1, (240, 360)),
          ("rosto", Vector((0, 1, 0)), cab, H * 0.22, (240, 240))]


def fotos(prefixo, mostrar):
    for o in (alta, baixa):
        o.hide_render = o is not mostrar
    for nome, d, c, esc, (w, h) in VISTAS:
        sc.render.resolution_x, sc.render.resolution_y = w, h
        cam.data.ortho_scale = esc * max(1.0, w / h) if w > h else esc
        cam.location = c - d * 5
        cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
        sc.render.filepath = os.path.join(pasta, f"{prefixo}_{nome}.png")
        bpy.ops.render.render(write_still=True)


fotos("ref", alta)
for t in texturas:
    img_no["no"].image = bpy.data.images.load(t)
    fotos(os.path.splitext(os.path.basename(t))[0], baixa)
print("[FOTOS OK]", pasta)
