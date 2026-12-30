# blender -b --factory-startup --python tools/asset3d/assar_blender.py -- <alta_cor.glb> <saida.glb> <triangulos> [textura]
# A malha de PS1 a partir da malha alta do TRELLIS.2 com a cor nos vértices (o PaintMesh): a cópia é refeita por voxels e
# reduzida (Remesh de 6 mm e Decimate Collapse, sem simetria forçada), ganha a UV (Smart
# UV Project, as ilhas com folga) e recebe a cor da alta assada na textura (o Cycles na CPU, "selected to active", a cor
# do atributo de cor da alta, emissão sem luz: o albedo puro). Sai o .glb com a textura embutida e a foto da textura.
import os
import sys

import bpy

a = sys.argv[sys.argv.index("--") + 1:]
src, dst, alvo = a[0], a[1], int(a[2])
lado = int(a[3]) if len(a) > 3 else 512
import json
OPC = json.loads(a[4]) if len(a) > 4 else {}
# as opções do banco de testes (tools/asset3d/qualidade_ps1.py): "angulo" (o Smart UV, em graus), "margem" (a folga
# entre as ilhas), "cabeca" (quantas vezes a área da cabeça cresce na textura; 1 = a densidade igual em todo o corpo)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src)
malhas = [o for o in bpy.context.scene.objects if o.type == "MESH"]
for o in bpy.context.scene.objects:
    o.select_set(o in malhas)
bpy.context.view_layer.objects.active = malhas[0]
if len(malhas) > 1:
    bpy.ops.object.join()
alta = bpy.context.view_layer.objects.active
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
cores = alta.data.color_attributes
if not cores:
    sys.exit("ERRO: a malha alta não tem cor nos vértices (o PaintMesh do trellis2.py)")
print("ALTA", len(alta.data.polygons), "cor:", cores[0].name)


def tris(o):
    o.data.calc_loop_triangles()
    return len(o.data.loop_triangles)


# a baixa: uma cópia refeita por voxels (fechada, sem as arestas soltas) e reduzida; com a opção "baixa" (o molde do
# tools/asset3d/molde_trellis.py, já reduzido e colado na alta), ela vem pronta e só ganha a UV e a cor
if OPC.get("baixa"):
    antes = set(bpy.context.scene.objects)
    bpy.ops.import_scene.gltf(filepath=OPC["baixa"])
    baixa = next(o for o in bpy.context.scene.objects if o not in antes and o.type == "MESH")
    for o in bpy.context.scene.objects:
        o.select_set(o is baixa)
    bpy.context.view_layer.objects.active = baixa
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    alvo = 10 ** 9
else:
    baixa = alta.copy()
    baixa.data = alta.data.copy()
    bpy.context.scene.collection.objects.link(baixa)
    for o in bpy.context.scene.objects:
        o.select_set(o is baixa)
    bpy.context.view_layer.objects.active = baixa
    r = baixa.modifiers.new("refazer", "REMESH")
    r.mode = "VOXEL"
    r.voxel_size = float(os.environ.get("VOXEL", "0.006")) * max(baixa.dimensions)  # 6 mm num personagem de ~1 m; o cabelo em mechas finas (Pixal3D multivista) pede mais (VOXEL=0.014)
    r.adaptivity = 0.0
    bpy.ops.object.modifier_apply(modifier=r.name)
# 07/11/2026 (o pedido do usuário: o personagem mais leve sem perder o rosto): com "proteger_cabeca" (a força, ex.: 8),
# os vértices dos 15% de cima da altura (a cabeça) entram num grupo que a redução quase não toca; os triângulos saem do
# corpo, dos braços e das pernas
if OPC.get("proteger_cabeca"):
    zs = [v.co.z for v in baixa.data.vertices]
    corte_cab = max(zs) - 0.15 * (max(zs) - min(zs))
    g = baixa.vertex_groups.new(name="reduzir")
    g.add([v.index for v in baixa.data.vertices if v.co.z <= corte_cab], 1.0, "REPLACE")  # o corpo: reduz à vontade
    g.add([v.index for v in baixa.data.vertices if v.co.z > corte_cab], 1.0 / float(OPC["proteger_cabeca"]), "REPLACE")  # a cabeça: pouco
for passo in range(12):
    t = tris(baixa)
    if t <= alvo * 1.05:
        break
    m = baixa.modifiers.new("reduzir", "DECIMATE")
    m.decimate_type = "COLLAPSE"
    m.use_collapse_triangulate = True
    m.use_symmetry = False  # a malha do TRELLIS não é simétrica (o braço do Arthur): forçar abria a baixa longe da alta
    m.symmetry_axis = "X"
    m.ratio = max(alvo / t, 0.25)
    if OPC.get("proteger_cabeca"):
        m.vertex_group = "reduzir"  # o peso de cada vértice diz o quanto ele pode sair (a cabeça com peso baixo)
    bpy.ops.object.modifier_apply(modifier=m.name)
bpy.ops.object.shade_flat()
print("BAIXA", tris(baixa))

# a UV
bpy.ops.object.mode_set(mode="EDIT")
bpy.ops.mesh.select_all(action="SELECT")
import math
bpy.ops.uv.smart_project(angle_limit=math.radians(OPC.get("angulo", 66)), island_margin=OPC.get("margem", 0.02))
if OPC.get("cabeca", 0):
    # a cabeça (os 15% de cima da altura) ganha ilhas próprias (o Smart UV só nela), toda a malha fica com a mesma
    # densidade de textura, as ilhas da cabeça crescem (a área vezes "cabeca") e o empacotamento é refeito, justo
    import bmesh
    bm = bmesh.from_edit_mesh(baixa.data)
    zs = [v.co.z for v in bm.verts]
    corte = max(zs) - 0.15 * (max(zs) - min(zs))
    for f in bm.faces:
        f.select = f.calc_center_median().z > corte
    bmesh.update_edit_mesh(baixa.data)
    bpy.ops.uv.smart_project(angle_limit=math.radians(OPC.get("angulo", 66)), island_margin=OPC.get("margem", 0.02))
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.average_islands_scale()
    bm = bmesh.from_edit_mesh(baixa.data)
    uvl = bm.loops.layers.uv.active
    cab = [f for f in bm.faces if f.calc_center_median().z > corte]
    if cab and OPC["cabeca"] != 1:
        k = math.sqrt(OPC["cabeca"])  # a área cresce "cabeca" vezes
        for f in cab:
            for l in f.loops:
                l[uvl].uv *= k
    bmesh.update_edit_mesh(baixa.data)
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.pack_islands(rotate=True, margin=OPC.get("margem", 0.02))
bpy.ops.object.mode_set(mode="OBJECT")

# a textura: o material da baixa com a imagem vazia (o alvo do assado)
img = bpy.data.images.new("textura", lado, lado)
mat = bpy.data.materials.new("corpo")
mat.use_nodes = True
nt = mat.node_tree
no_img = nt.nodes.new("ShaderNodeTexImage")
no_img.image = img
nt.links.new(no_img.outputs["Color"], nt.nodes["Principled BSDF"].inputs["Base Color"])
nt.nodes.active = no_img
baixa.data.materials.clear()
baixa.data.materials.append(mat)
# a alta emite a cor dos vértices (o assado de emissão pega a cor pura, sem luz nem sombra)
ma = bpy.data.materials.new("cor_alta")
ma.use_nodes = True
na = ma.node_tree
for n in list(na.nodes):
    na.nodes.remove(n)
attr = na.nodes.new("ShaderNodeVertexColor")
attr.layer_name = cores[0].name
em = na.nodes.new("ShaderNodeEmission")
out = na.nodes.new("ShaderNodeOutputMaterial")
na.links.new(attr.outputs["Color"], em.inputs["Color"])
na.links.new(em.outputs["Emission"], out.inputs["Surface"])
alta.data.materials.clear()
alta.data.materials.append(ma)

sc = bpy.context.scene
sc.render.engine = "CYCLES"
sc.cycles.device = "CPU"
sc.cycles.samples = 4
sc.render.bake.use_selected_to_active = True
sc.render.bake.cage_extrusion = OPC.get("gaiola", 0.03) * max(baixa.dimensions)
sc.render.bake.max_ray_distance = OPC.get("raio", 0.10) * max(baixa.dimensions)  # curto: a malha alta fina (1024) tem camadas por baixo
sc.render.bake.margin = 32  # 07/11: a 512 vira 8 texels na textura de 128 do PS1 (com 4, a borda do pedaço pegava o preto do fundo: os riscos pretos)
for o in sc.objects:
    o.select_set(o in (alta, baixa))
bpy.context.view_layer.objects.active = baixa
bpy.ops.object.bake(type="EMIT")
if OPC.get("ao"):
    # a sombra de contato (AO) assada da alta e multiplicada na cor, como no Bake Forger do PixelArtistry e na época do
    # PS1 (a sombra pintada na textura); "ao" é a força (0 a 1)
    import numpy as np
    cor = np.array(img.pixels[:]).reshape(lado, lado, 4)
    img_ao = bpy.data.images.new("ao", lado, lado)
    no_img.image = img_ao
    sc.cycles.samples = 64
    bpy.ops.object.bake(type="AO")
    ao = np.array(img_ao.pixels[:]).reshape(lado, lado, 4)[..., :1]
    forca = float(OPC["ao"])
    cor[..., :3] *= (1 - forca) + forca * ao
    img.pixels[:] = cor.ravel()
    no_img.image = img
    print("AO aplicada, força", forca)
img.filepath_raw = os.path.splitext(dst)[0] + "_textura.png"
img.file_format = "PNG"
img.save()
img.pack()
print("ASSADO", img.filepath_raw)

bpy.data.objects.remove(alta)
for o in sc.objects:
    o.select_set(o is baixa)
bpy.ops.export_scene.gltf(filepath=dst, export_format="GLB", use_selection=True, export_materials="EXPORT")
print("[ASSAR OK]", tris(baixa), "triângulos,", dst)
