# blender -b --factory-startup --python tools/uv_atlas.py -- <in.glb> <out.glb> <out.npz>
# UV de personagem projetado: cada triângulo vai para um grupo pela normal dominante
#   0 = frente, 1 = costas (projeção plana X/Z, ilhas grandes e contínuas, como a ilustração)
#   2 = cabeça frente, 3 = cabeça costas (o mesmo, com ~2x a densidade)
#   4 = laterais, topo e sola (Smart UV, num canto)
# e salva .npz com a UV antiga (a cor do Pixal3D) e a nova, para tools/projetar.py.
import sys

import bmesh
import bpy
import numpy as np

a = sys.argv[sys.argv.index("--") + 1:]
src, dst, npz = a
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src)
o = [o for o in bpy.context.scene.objects if o.type == "MESH"][0]
bpy.context.view_layer.objects.active = o
o.select_set(True)
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
me = o.data
bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.triangulate(bm, faces=bm.faces[:]); bm.to_mesh(me); bm.free()
me.update()

V = np.array([v.co[:] for v in me.vertices], np.float32)
zmin, zmax = V[:, 2].min(), V[:, 2].max(); alt = zmax - zmin
xmin, xmax = V[:, 0].min(), V[:, 0].max()
old = me.uv_layers.active
old_nome = old.name
UVa = np.array([[old.data[l].uv[:] for l in p.loop_indices] for p in me.polygons], np.float32)

# a frente: -Y (o +Z do glTF importado no Blender; conferido no rosto renderizado do Pixal3D)
sinal = -1.0
print("frente", sinal)

pesc = zmax - alt * 0.155  # onde começa a cabeça (o queixo fica ~13% abaixo do topo)
grupo = []
for p in me.polygons:
    n = p.normal; ny = n.y * sinal
    cab = p.center.z > pesc
    if abs(n.y) >= 0.45 * max(abs(n.x), abs(n.z)) and abs(n.y) > 0.3:
        g = (2 if cab else 0) if ny > 0 else (3 if cab else 1)
    elif cab and abs(n.z) < 0.9:
        g = 2 if ny >= 0 else 3  # a cabeça inteira fica nas ilhas grandes (lados do cabelo esticam um pouco)
    else:
        g = 4
    grupo.append(g)
grupo = np.array(grupo)

new = me.uv_layers.new(name="atlas")
me.uv_layers.active = new
# corpo: altura alt -> 0.70 da textura; largura (envergadura) -> 0.47 cada lado
s_corpo = min(0.62 / alt, 0.47 / (xmax - xmin))
# cabeça: a faixa de cima (0.74..0.995), duas cabeças lado a lado
cab_v = V[V[:, 2] > pesc]
cxmin, cxmax = cab_v[:, 0].min(), cab_v[:, 0].max()
s_cab = min(0.34 / (zmax - pesc), 0.32 / (cxmax - cxmin))  # a faixa de cima: 0.65..0.995
print("densidade corpo", s_corpo, "cabeça", s_cab, "razão", s_cab / s_corpo)
for p, g in zip(me.polygons, grupo):
    for li in p.loop_indices:
        v = me.vertices[me.loops[li].vertex_index].co
        if g in (0, 1):
            x = (v.x - xmin) * s_corpo
            if g == 0 and sinal > 0: x = (xmax - v.x) * s_corpo   # a frente vista de frente (sem espelho)
            if g == 1 and sinal < 0: x = (xmax - v.x) * s_corpo   # as costas vistas de trás
            u = 0.01 + x + (0.0 if g == 0 else 0.50)
            vv = 0.01 + (v.z - zmin) * s_corpo
        elif g in (2, 3):
            x = (v.x - cxmin) * s_cab
            if g == 2 and sinal > 0: x = (cxmax - v.x) * s_cab
            if g == 3 and sinal < 0: x = (cxmax - v.x) * s_cab
            u = 0.005 + x + (0.0 if g == 2 else 0.335)
            vv = 0.65 + (v.z - pesc) * s_cab
        else:
            continue
        new.data[li].uv = (u, vv)

# laterais: Smart UV só nelas, depois encaixadas no canto (0.505..0.995, 0.74..0.995)
bpy.ops.object.mode_set(mode="EDIT")
bm = bmesh.from_edit_mesh(me)
bm.faces.ensure_lookup_table()
for f in bm.faces:
    f.select = bool(grupo[f.index] == 4)
bmesh.update_edit_mesh(me)
bpy.ops.uv.smart_project(angle_limit=1.15, island_margin=0.01, scale_to_bounds=True)
bpy.ops.object.mode_set(mode="OBJECT")
new = me.uv_layers["atlas"]  # a referência antiga morre ao trocar de modo
for p, g in zip(me.polygons, grupo):
    if g != 4: continue
    for li in p.loop_indices:
        u, vv = new.data[li].uv
        new.data[li].uv = (0.672 + u * 0.323, 0.65 + vv * 0.345)

# só a UV nova fica no .glb
me.uv_layers.remove(me.uv_layers[old_nome])
new = me.uv_layers["atlas"]
UV = np.array([[new.data[l].uv[:] for l in p.loop_indices] for p in me.polygons], np.float32)
T = np.array([[me.loops[l].vertex_index for l in p.loop_indices] for p in me.polygons], np.int32)
N = np.array([p.normal[:] for p in me.polygons], np.float32)
img = None
for m in me.materials:
    for n in m.node_tree.nodes:
        if n.type == "TEX_IMAGE" and n.image: img = n.image
tex = np.array(img.pixels[:], np.float32).reshape(img.size[1], img.size[0], 4)
np.savez(npz, V=V, T=T, UV=UV, UVa=UVa, N=N, tex=tex, grupo=grupo, sinal=sinal)
print("grupos", np.bincount(grupo, minlength=5))
bpy.ops.export_scene.gltf(filepath=dst, export_format="GLB", use_selection=False)
print("[UV OK]", dst)
