"""O personagem montado por partes (o teste de 02/11): cada parte do corpo vem de uma imagem só dela (o NanoBanana) e de
uma rodada do TRELLIS.2, e vira direto uma das 11 peças rígidas do PS1, sem o corte nas juntas do rig_ps1.py. As peças
são postas nas juntas medidas no corpo inteiro (o rig.json de uma rodada do rig_ps1.py), na pose de descanso da engine
(os braços para baixo); o lado direito é o espelho do esquerdo. Cada peça é reduzida sozinha, a cor das altas é assada
numa textura só, e sai o .glb com o esqueleto no mesmo formato do rig_ps1.py (o tools/glb_para_ps1.py lê igual).

    blender -b --factory-startup --python tools/asset3d/montar_partes.py -- <pasta_das_partes> <rig.json> <saida.glb>
            [opções JSON]

Na pasta: cabeca.glb, tronco.glb, quadril.glb, braco.glb, antebraco.glb, coxa.glb e canela.glb (as malhas altas do
TRELLIS.2 com a cor nos vértices; braço, antebraço, coxa e canela do lado esquerdo). Opções: "tri" (os triângulos de
cada peça), "lado" (a textura), "sobra" (quanto cada peça entra na vizinha, em fração da altura), "relatorio".
"""
import json
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Vector

a = sys.argv[sys.argv.index("--") + 1:]
PASTA, RIG, SAIDA = a[0], a[1], a[2]
OPC = json.loads(a[3]) if len(a) > 3 else {}
TRI = {"cabeca": 90, "tronco": 80, "quadril": 40, "braco": 20, "antebraco": 40, "coxa": 30, "canela": 40}
TRI.update(OPC.get("tri", {}))
LADO = OPC.get("lado", 512)
rj = json.load(open(RIG, encoding="utf-8"))
J = {k: np.array(v) for k, v in rj["juntas"].items()}
H = rj["altura"]
CHAO = min(J["tip_leg_l"][2], J["tip_leg_r"][2])
TOPO = CHAO + H
SOBRA = OPC.get("sobra", 0.015) * H

bpy.ops.wm.read_factory_settings(use_empty=True)


def importar(nome):
    antes = set(bpy.context.scene.objects)
    bpy.ops.import_scene.gltf(filepath=os.path.join(PASTA, nome + ".glb"))
    novos = [o for o in bpy.context.scene.objects if o not in antes and o.type == "MESH"]
    for o in bpy.context.scene.objects:
        o.select_set(o in novos)
    bpy.context.view_layer.objects.active = novos[0]
    if len(novos) > 1:
        bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    for x in list(bpy.context.scene.objects):
        if x.type != "MESH" and x not in antes:
            bpy.data.objects.remove(x, do_unlink=True)
    # só a maior ilha: o TRELLIS.2 às vezes põe uma placa solta em volta da parte (o antebraço)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.separate(type="LOOSE")
    bpy.ops.object.mode_set(mode="OBJECT")
    ilhas = [x for x in bpy.context.selected_objects if x.type == "MESH"]
    o = max(ilhas, key=lambda x: len(x.data.vertices))
    for x in ilhas:
        if x is not o:
            bpy.data.objects.remove(x, do_unlink=True)
    o.name = "alta_" + nome
    return o


def tris(o):
    o.data.calc_loop_triangles()
    return len(o.data.loop_triangles)


# onde cada peça fica: (a parte, o osso dono, o topo, o pé, o centro em x e y) na pose de descanso
def lugares():
    meio = (0.0, J["hips"][1])
    # o quadril e o tronco pela virilha (a junta da coxa fica 3% da altura acima dela), não pelos ossos hips e spine:
    # na Claire o rig_ps1.py deixou a coxa acima da coluna, e o quadril saía com 7 cm
    virilha = (J["thigh_l"][2] + J["thigh_r"][2]) / 2 - 0.03 * H
    cintura = virilha + 0.12 * H
    L = {
        "Cabeca": ("cabeca", "neck", TOPO, J["neck"][2] - SOBRA, meio),
        "Tronco": ("tronco", "spine", J["neck"][2] + SOBRA, cintura - SOBRA, meio),
        "Quadril": ("quadril", "hips", cintura + SOBRA, virilha - 0.03 * H, meio),
    }
    for suf, lado in (("l", "E"), ("r", "D")):
        L["Braco" + lado] = ("braco", f"upperarm_{suf}", J[f"upperarm_{suf}"][2] + SOBRA, J[f"lowerarm_{suf}"][2] - SOBRA,
                             tuple(J[f"upperarm_{suf}"][:2]))
        L["Antebraco" + lado] = ("antebraco", f"lowerarm_{suf}", J[f"lowerarm_{suf}"][2] + SOBRA, J[f"tip_arm_{suf}"][2],
                                 tuple(J[f"lowerarm_{suf}"][:2]))
        L["Coxa" + lado] = ("coxa", f"thigh_{suf}", J[f"thigh_{suf}"][2] + SOBRA, J[f"calf_{suf}"][2] - SOBRA,
                            tuple(J[f"thigh_{suf}"][:2]))
        L["Canela" + lado] = ("canela", f"calf_{suf}", J[f"calf_{suf}"][2] + SOBRA, CHAO, tuple(J[f"calf_{suf}"][:2]))
    return L


LUG = lugares()
altas, baixas = {}, {}
for peca, (parte, osso, topo, pe, (cx, cy)) in LUG.items():
    espelho = peca.endswith("D")
    base = peca[:-1] + "E" if espelho else peca
    if espelho:  # o lado direito: a cópia da esquerda, espelhada em x
        alta = altas[base].copy()
        alta.data = altas[base].data.copy()
        bpy.context.scene.collection.objects.link(alta)
    else:
        alta = importar(parte)
    V = np.array([v.co[:] for v in alta.data.vertices])
    giro = math.radians(OPC.get("girar", {}).get(parte, 0)) if not espelho else 0
    if giro:  # a parte desenhada de lado (a bota com o bico para a direita da imagem): o bico vai para a frente (-Y)
        c_, s_ = math.cos(giro), math.sin(giro)
        V = V @ np.array([[c_, s_, 0], [-s_, c_, 0], [0, 0, 1]])
    if espelho:
        V[:, 0] = -V[:, 0]
    # a escala pela altura da peça, o topo no lugar e o centro no eixo da junta
    k = (topo - pe) / (V[:, 2].max() - V[:, 2].min())
    V = V * k
    V += np.array([cx - (V[:, 0].max() + V[:, 0].min()) / 2, cy - (V[:, 1].max() + V[:, 1].min()) / 2,
                   topo - V[:, 2].max()])
    alta.data.vertices.foreach_set("co", V.ravel())
    if espelho:
        alta.data.flip_normals()
    alta.data.update()
    alta.name = "alta_" + peca
    altas[peca] = alta
    # a baixa: refeita por voxels e reduzida (a direita é a cópia espelhada da baixa da esquerda, simétrica)
    if espelho:
        b = baixas[base].copy()
        b.data = baixas[base].data.copy()
        bpy.context.scene.collection.objects.link(b)
        Vb = np.array([v.co[:] for v in b.data.vertices])
        Vb[:, 0] = -Vb[:, 0]
        # no mesmo lugar da alta espelhada (as juntas da direita não são o espelho exato das da esquerda)
        Vb += np.array([(V[:, 0].max() + V[:, 0].min() - Vb[:, 0].max() - Vb[:, 0].min()) / 2,
                        (V[:, 1].max() + V[:, 1].min() - Vb[:, 1].max() - Vb[:, 1].min()) / 2,
                        V[:, 2].max() - Vb[:, 2].max()])
        b.data.vertices.foreach_set("co", Vb.ravel())
        b.data.flip_normals()
        b.data.update()
    else:
        b = alta.copy()
        b.data = alta.data.copy()
        bpy.context.scene.collection.objects.link(b)
        for o in bpy.context.scene.objects:
            o.select_set(o is b)
        bpy.context.view_layer.objects.active = b
        r = b.modifiers.new("refazer", "REMESH")
        r.mode = "VOXEL"
        r.voxel_size = 0.006 * H
        bpy.ops.object.modifier_apply(modifier=r.name)
        for _ in range(12):
            t = tris(b)
            if t <= TRI[parte] * 1.05:
                break
            m = b.modifiers.new("reduzir", "DECIMATE")
            m.decimate_type = "COLLAPSE"
            m.use_collapse_triangulate = True
            m.use_symmetry = parte in ("cabeca", "tronco", "quadril")
            m.symmetry_axis = "X"
            m.ratio = max(TRI[parte] / t, 0.25)
            bpy.ops.object.modifier_apply(modifier=m.name)
    b.name = "baixa_" + peca
    baixas[peca] = b
    print(f"PARTE {peca}: {tris(b)} triângulos, escala {k:.3f}")

# as baixas numa malha só, com a peça de cada face num atributo
for o in bpy.context.scene.objects:
    o.select_set(o.name.startswith("baixa_"))
for peca, b in baixas.items():
    b.data.attributes.new("peca_n", "INT", "FACE").data.foreach_set("value", [list(LUG).index(peca)] * len(b.data.polygons))
obj = baixas["Tronco"]
bpy.context.view_layer.objects.active = obj
bpy.ops.object.join()
obj.name = "personagem"
bpy.ops.object.shade_flat()
print("PARTES total:", tris(obj), "triângulos")

# a UV (a cabeça com mais área, como o assar_blender.py) e o assado da cor das altas
bpy.ops.object.mode_set(mode="EDIT")
bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.02)
bm = bmesh.from_edit_mesh(obj.data)
uvl = bm.loops.layers.uv.active
camada = bm.faces.layers.int["peca_n"]
cab = list(LUG).index("Cabeca")
for f in bm.faces:
    if f[camada] == cab:
        for l in f.loops:
            l[uvl].uv *= math.sqrt(OPC.get("cabeca", 5))
bmesh.update_edit_mesh(obj.data)
bpy.ops.uv.select_all(action="SELECT")
bpy.ops.uv.pack_islands(rotate=True, margin=0.02)
bpy.ops.object.mode_set(mode="OBJECT")

img = bpy.data.images.new("textura", LADO, LADO)
mat = bpy.data.materials.new("corpo")
mat.use_nodes = True
nt = mat.node_tree
no_img = nt.nodes.new("ShaderNodeTexImage")
no_img.image = img
nt.links.new(no_img.outputs["Color"], nt.nodes["Principled BSDF"].inputs["Base Color"])
nt.nodes.active = no_img
obj.data.materials.clear()
obj.data.materials.append(mat)
for alta in altas.values():
    cor = alta.data.color_attributes[0].name
    ma = bpy.data.materials.new("cor_" + alta.name)
    ma.use_nodes = True
    na = ma.node_tree
    for n in list(na.nodes):
        na.nodes.remove(n)
    at = na.nodes.new("ShaderNodeVertexColor")
    at.layer_name = cor
    em = na.nodes.new("ShaderNodeEmission")
    out = na.nodes.new("ShaderNodeOutputMaterial")
    na.links.new(at.outputs["Color"], em.inputs["Color"])
    na.links.new(em.outputs["Emission"], out.inputs["Surface"])
    alta.data.materials.clear()
    alta.data.materials.append(ma)
sc = bpy.context.scene
sc.render.engine = "CYCLES"
sc.cycles.device = "CPU"
sc.cycles.samples = 4
sc.render.bake.use_selected_to_active = True
sc.render.bake.cage_extrusion = OPC.get("gaiola", 0.02) * H
sc.render.bake.max_ray_distance = OPC.get("raio", 0.05) * H
sc.render.bake.margin = 4
for o in sc.objects:
    o.select_set(o is obj or o.name.startswith("alta_"))
bpy.context.view_layer.objects.active = obj
bpy.ops.object.bake(type="EMIT")
img.filepath_raw = os.path.splitext(SAIDA)[0] + "_textura.png"
img.file_format = "PNG"
img.save()
img.pack()
for alta in list(altas.values()):
    bpy.data.objects.remove(alta, do_unlink=True)

# cada peça separada (nenhum vértice em duas) e no grupo do osso dela
me = obj.data
pecas = list(LUG)
dono = np.zeros(len(me.polygons), dtype=int)
me.attributes["peca_n"].data.foreach_get("value", dono)
grupos = {}
for p in pecas:
    grupos[p] = obj.vertex_groups.new(name=LUG[p][1])
for poly in me.polygons:
    grupos[pecas[dono[poly.index]]].add(list(poly.vertices), 1.0, "REPLACE")

# o esqueleto (os mesmos ossos e pais do rig_ps1.py)
PONTA = {"hips": "spine", "spine": "neck", "neck": "head", "upperarm_l": "lowerarm_l", "lowerarm_l": "hand_l",
         "hand_l": "tip_arm_l", "upperarm_r": "lowerarm_r", "lowerarm_r": "hand_r", "hand_r": "tip_arm_r",
         "thigh_l": "calf_l", "calf_l": "foot_l", "thigh_r": "calf_r", "calf_r": "foot_r"}
PAI = {"spine": "hips", "neck": "spine", "head": "neck", "upperarm_l": "spine", "lowerarm_l": "upperarm_l",
       "hand_l": "lowerarm_l", "upperarm_r": "spine", "lowerarm_r": "upperarm_r", "hand_r": "lowerarm_r",
       "thigh_l": "hips", "calf_l": "thigh_l", "foot_l": "calf_l", "thigh_r": "hips", "calf_r": "thigh_r",
       "foot_r": "calf_r"}
arm = bpy.data.armatures.new("esqueleto")
ao = bpy.data.objects.new("esqueleto", arm)
sc.collection.objects.link(ao)
bpy.context.view_layer.objects.active = ao
bpy.ops.object.mode_set(mode="EDIT")
ossos = {}
for j in ["hips", "spine", "neck", "head", "upperarm_l", "lowerarm_l", "hand_l", "upperarm_r", "lowerarm_r", "hand_r",
          "thigh_l", "calf_l", "foot_l", "thigh_r", "calf_r", "foot_r"]:
    b = arm.edit_bones.new(j)
    b.head = Vector(J[j])
    if j in PONTA:
        b.tail = Vector(J[PONTA[j]])
    elif j == "head":
        b.tail = Vector(J[j] + np.array([0, 0, 0.08 * H]))
    else:
        b.tail = Vector(J[j] + np.array([0, -0.06 * H, -0.02 * H]))
    if (b.tail - b.head).length < 1e-3:
        b.tail = b.head + Vector((0, 0, 0.02))
    if j in PAI:
        b.parent = ossos[PAI[j]]
    ossos[j] = b
bpy.ops.object.mode_set(mode="OBJECT")
mod = obj.modifiers.new("Armature", "ARMATURE")
mod.object = ao
obj.parent = ao

contagem = {p: int((dono == i).sum()) for i, p in enumerate(pecas)}
sim = {}
for a_, b_ in (("BracoE", "BracoD"), ("AntebracoE", "AntebracoD"), ("CoxaE", "CoxaD"), ("CanelaE", "CanelaD")):
    sim[a_[:-1]] = abs(contagem[a_] - contagem[b_]) / max(1, contagem[a_], contagem[b_])
rel = {"triangulos": tris(obj), "altura": H, "pecas": contagem, "assimetria": sim,
       "juntas": {k: [round(float(c), 4) for c in v] for k, v in J.items()}}
if OPC.get("relatorio"):
    json.dump(rel, open(OPC["relatorio"], "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print("PARTES peças:", contagem)
for o in sc.objects:
    o.select_set(o in (obj, ao))
bpy.ops.export_scene.gltf(filepath=SAIDA, export_format="GLB", use_selection=True, export_skins=True,
                          export_animations=False, export_apply=False, export_materials="EXPORT")
print("[PARTES OK]", SAIDA)
