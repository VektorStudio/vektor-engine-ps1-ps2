"""O molde por cima do TRELLIS.2 (o teste de 02/11): a forma e a cor vêm da IA, e a malha do PS1 vem de um corpo
humano de verdade, simétrico e com as juntas no lugar. O corpo do MakeHuman (MPFB2, CC0) é posto nas juntas medidas na
malha do TRELLIS (o rig.json de uma rodada do rig_ps1.py nela), reduzido de forma simétrica e colado na superfície da IA.
A cor é assada depois pelo assar_blender.py com a opção "baixa" (este molde no lugar do Remesh + Decimate).

    blender -b -P tools/asset3d/molde_trellis.py -- <alta_cor.glb> <rig.json> <saida.glb> <triangulos> <homem 0..1>

As juntas do rig.json estão na pose de descanso (os braços já descidos); o ombro não muda na descida, e a direção do braço
em A-pose é medida aqui nos pontos da alta fora do tronco. O MakeHuman olha para -Y com a esquerda em +X, como a alta.
"""
import json
import math
import sys

import bpy
import numpy as np
from mathutils import Matrix, Vector

from bl_ext.blender_org.mpfb.services.humanservice import HumanService
from bl_ext.blender_org.mpfb.services.targetservice import TargetService

argv = sys.argv[sys.argv.index("--") + 1:]
ALTA, RIG, SAIDA, ALVO, HOMEM = argv[0], argv[1], argv[2], int(argv[3]), float(argv[4])
J = {k: Vector(v) for k, v in json.load(open(RIG, encoding="utf-8"))["juntas"].items()}

for o in list(bpy.data.objects):
    bpy.data.objects.remove(o, do_unlink=True)

# ---------------------------------------------------------------------------------------------------- a alta
bpy.ops.import_scene.gltf(filepath=ALTA)
malhas = [o for o in bpy.context.scene.objects if o.type == "MESH"]
for o in bpy.context.scene.objects:
    o.select_set(o in malhas)
bpy.context.view_layer.objects.active = malhas[0]
if len(malhas) > 1:
    bpy.ops.object.join()
alta = bpy.context.view_layer.objects.active
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
alta.name = "alta"
V = np.array([v.co[:] for v in alta.data.vertices])
Z0, Z1 = V[:, 2].min(), V[:, 2].max()
print(f"MOLDE alta: {len(V)} vértices, altura {Z1 - Z0:.3f}")

# a direção do braço em A-pose: os pontos abaixo do ombro e para fora dele (o tronco fica para dentro)
for lado, s in (("l", 1), ("r", -1)):
    ombro = J[f"upperarm_{lado}"]
    sel = V[(s * V[:, 0] > s * ombro.x + 0.04) & (V[:, 2] < ombro.z) & (V[:, 2] > ombro.z - 0.5)]
    c = sel.mean(axis=0)
    d = np.linalg.svd(sel - c, full_matrices=False)[2][0]
    if d[2] > 0:
        d = -d
    d = Vector(d).normalized()
    lu = (J[f"lowerarm_{lado}"] - ombro).length
    ll = (J[f"hand_{lado}"] - J[f"lowerarm_{lado}"]).length
    lh = (J[f"tip_arm_{lado}"] - J[f"hand_{lado}"]).length
    J[f"lowerarm_{lado}"] = ombro + d * lu
    J[f"hand_{lado}"] = J[f"lowerarm_{lado}"] + d * ll
    J[f"tip_arm_{lado}"] = J[f"hand_{lado}"] + d * lh
    print(f"MOLDE braço {lado}: {math.degrees(math.acos(max(-1, min(1, -d.z)))):.1f}° do eixo vertical ({len(sel)} pontos)")

# ---------------------------------------------------------------------------------------------------- o humano
macro = TargetService.get_default_macro_info_dict()
macro["gender"] = HOMEM
corpo = HumanService.create_human(macro_detail_dict=macro, feet_on_ground=True, scale=0.1)
rig = HumanService.add_builtin_rig(corpo, "game_engine", import_weights=True)
bpy.context.view_layer.update()

# a escala e o lugar: a altura e o chão da alta
dg = bpy.context.evaluated_depsgraph_get()
ev = corpo.evaluated_get(dg)
P = np.array([(ev.matrix_world @ v.co)[:] for v in ev.data.vertices])
k = (Z1 - Z0) / (P[:, 2].max() - P[:, 2].min())
rig.scale = rig.scale * k
bpy.context.view_layer.update()
ev = corpo.evaluated_get(bpy.context.evaluated_depsgraph_get())
P = np.array([(ev.matrix_world @ v.co)[:] for v in ev.data.vertices])
rig.location = rig.location + Vector((0 - P[:, 0].mean(), J["hips"].y - P[:, 1].mean(), Z0 - P[:, 2].min()))
bpy.context.view_layer.update()

RW = rig.matrix_world
RWI = RW.inverted()
for pb in rig.pose.bones:
    pb.bone.inherit_scale = "NONE"


def apontar(osso, cabeca_alvo, ponta_alvo, mover=False):
    """Gira o osso para a direção da alta e estica até o comprimento dela (a escala em Y do osso)."""
    pb = rig.pose.bones[osso]
    bpy.context.view_layer.update()
    h, t = RW @ pb.head, RW @ pb.tail
    if mover:  # a raiz do membro vai para a junta da alta (o quadril e o ombro)
        pb.matrix = Matrix.Translation(RWI @ cabeca_alvo - pb.head) @ pb.matrix
        bpy.context.view_layer.update()
        h, t = RW @ pb.head, RW @ pb.tail
    d_alvo = (RWI.to_3x3() @ (ponta_alvo - cabeca_alvo)).normalized()
    d = (pb.tail - pb.head).normalized()
    q = d.rotation_difference(d_alvo).to_matrix().to_4x4()
    pb.matrix = Matrix.Translation(pb.head) @ q @ Matrix.Translation(-pb.head) @ pb.matrix
    bpy.context.view_layer.update()
    pb.scale.y *= (ponta_alvo - cabeca_alvo).length / (t - h).length
    bpy.context.view_layer.update()


# a coluna fica como está (esticar o 1º osso leva os de cima junto: a cabeça subia); só os membros vão às juntas
for lado in ("l", "r"):
    apontar(f"thigh_{lado}", J[f"thigh_{lado}"], J[f"calf_{lado}"], mover=True)
    apontar(f"calf_{lado}", J[f"calf_{lado}"], J[f"foot_{lado}"])
    apontar(f"upperarm_{lado}", J[f"upperarm_{lado}"], J[f"lowerarm_{lado}"], mover=True)
    apontar(f"lowerarm_{lado}", J[f"lowerarm_{lado}"], J[f"hand_{lado}"])
    apontar(f"hand_{lado}", J[f"hand_{lado}"], J[f"tip_arm_{lado}"])

# ---------------------------------------------------------------------------------------------------- o molde
dg = bpy.context.evaluated_depsgraph_get()
ev = corpo.evaluated_get(dg)
me = bpy.data.meshes.new_from_object(ev, depsgraph=dg)
me.transform(ev.matrix_world)
molde = bpy.data.objects.new("molde", me)
bpy.context.collection.objects.link(molde)
for o in list(bpy.data.objects):
    if o not in (alta, molde):
        bpy.data.objects.remove(o, do_unlink=True)
for o in bpy.context.scene.objects:
    o.select_set(o is molde)
bpy.context.view_layer.objects.active = molde


def tris(o):
    o.data.calc_loop_triangles()
    return len(o.data.loop_triangles)


print("MOLDE corpo:", tris(molde), "triângulos")
bpy.ops.object.mode_set(mode="EDIT")
bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.mesh.remove_doubles(threshold=0.0005)
bpy.ops.mesh.quads_convert_to_tris()
for _ in range(12):
    bpy.ops.object.mode_set(mode="OBJECT")
    n = tris(molde)
    if n <= ALVO * 1.05:
        break
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.decimate(ratio=max(ALVO / n, 0.3), use_symmetry=True, symmetry_axis="X")
bpy.ops.object.mode_set(mode="OBJECT")
print("MOLDE reduzido:", tris(molde), "triângulos")

# colado na superfície da alta: cada vértice desce ou sobe pela normal até a pele da IA (a roupa, o cabelo); o que não
# acha a pele perto vai para o ponto mais perto
from mathutils.bvhtree import BVHTree  # noqa: E402
import bmesh  # noqa: E402

ba = bmesh.new()
ba.from_mesh(alta.data)
arv = BVHTree.FromBMesh(ba)
bm = bmesh.new()
bm.from_mesh(molde.data)
bm.normal_update()
LIM = 0.06 * (Z1 - Z0)
novos, longe = [], 0
for v in bm.verts:
    n = v.normal
    melhor = None
    for sinal in (1, -1):
        hit = arv.ray_cast(v.co, n * sinal, LIM)
        if hit[0] is not None and (melhor is None or hit[3] < melhor[1]):
            melhor = (hit[0], hit[3])
    if melhor is None:
        longe += 1
        melhor = (arv.find_nearest(v.co)[0], 0)
    novos.append(melhor[0])
for v, p in zip(bm.verts, novos):
    v.co = p
bm.to_mesh(molde.data)
bm.free()
print(f"MOLDE colado: {longe} vértices sem a pele na normal (foram ao ponto mais perto)")
bpy.data.objects.remove(alta, do_unlink=True)
for o in bpy.context.scene.objects:
    o.select_set(o is molde)
bpy.ops.object.shade_flat()
bpy.ops.export_scene.gltf(filepath=SAIDA, export_format="GLB", use_selection=True)
print("MOLDE salvo:", SAIDA)
