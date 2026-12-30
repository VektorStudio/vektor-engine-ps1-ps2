"""Roda DENTRO do Blender, sem janela (item 56c): um modelo .glb da engine vira os quadros de sprite em várias direções,
com as animações do próprio .glb (os clipes "parado", "andar"... que o jogo usa).

    blender -b --factory-startup --python render3d_blender.py -- config.json

O "ps1cli sprite render3d" grava o config e chama este script; depois reduz os quadros, ajusta a paleta e grava em
assets/sprites/. Ideia do um/render3d.py do universal-modder (MIT, (c) 2026 Rehan e colaboradores), escrito de novo: lá
o movimento é inventado (balançar, avançar); aqui são as animações do modelo.

O config (JSON): glb, saida (pasta dos PNG), largura e altura (pixels do render), angulos (a direção de cada vista, em
graus: 0 = de frente, 90 = a câmera à esquerda do personagem; giro anti-horário visto de cima), elevacao (graus da
câmera acima do horizonte), virar (graus para pôr a frente do modelo no -Y do Blender, o +Z do glTF), quadros (quantos
por animação) e anims (os nomes; vazio = todas).

A escala é UMA só para todas as direções e todos os quadros (a maior caixa do modelo em todas as poses), com o eixo
vertical da câmera passando pelo centro dessa caixa: o personagem não muda de tamanho nem escorrega entre os quadros.
Saída: <saida>/<anim>__<k>__<quadro>.png (k = o índice do ângulo), a linha "RENDER3D ESCALA <metros>" (o lado maior do
quadro) e a linha "RENDER3D OK <n> ..." no fim.
"""
import json
import math
import os
import sys

import bpy
from mathutils import Vector

cfg = json.load(open(sys.argv[sys.argv.index("--") + 1], encoding="utf-8"))
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
bpy.ops.import_scene.gltf(filepath=cfg["glb"])

armaduras = [o for o in scene.objects if o.type == "ARMATURE"]
# fora: as malhas escondidas e as que só desenham os ossos (o importador do glTF cria uma "Icosphere" para isso)
formas_de_osso = {pb.custom_shape for a in armaduras for pb in a.pose.bones if pb.custom_shape}
malhas = [o for o in scene.objects if o.type == "MESH" and o not in formas_de_osso and not o.hide_render and o.visible_get()]
if not malhas:
    print("RENDER3D FALHOU o .glb não tem malha")
    sys.exit(1)

# a frente do modelo: girar tudo em volta do Z pelo "virar"
raiz = bpy.data.objects.new("raiz_render3d", None)
scene.collection.objects.link(raiz)
for o in list(scene.objects):
    if o.parent is None and o is not raiz:
        o.parent = raiz
raiz.rotation_euler = (0, 0, math.radians(cfg.get("virar", 0)))


def acao_do_slot(ad, acao):
    """Liga a ação na armadura (o Blender 4.4+ tem os "slots" de ação; o mais novo escolhe sozinho, o resto pede)."""
    ad.action = acao
    slots = getattr(ad, "action_suitable_slots", None)
    if slots and getattr(ad, "action_slot", None) is None:
        ad.action_slot = slots[0]


# as animações: as ações do .glb (com armadura); sem armadura, uma "pose" só
pedidas = [a.strip().lower() for a in cfg.get("anims", []) if a.strip()]
acoes = []
if armaduras:
    for a in sorted(bpy.data.actions, key=lambda x: x.name):
        nome = a.name.lower()
        # o importador pode pôr o nome do objeto no fim ("andar_Armature"): vale o pedido que bate com o começo
        base = next((q for q in pedidas if nome == q or nome.startswith(q + "_")), None if pedidas else nome)
        if base is not None:
            acoes.append((base, a))
    for arm in armaduras:
        ad = arm.animation_data or arm.animation_data_create()
        for t in list(ad.nla_tracks):  # o importador do glTF pode deixar as outras ações em faixas da NLA
            ad.nla_tracks.remove(t)
faltam = [p for p in pedidas if p not in [b for b, _ in acoes]]
if faltam:
    print("RENDER3D AVISO animações que o .glb não tem: " + ", ".join(faltam) + "; as dele: "
          + ", ".join(a.name for a in bpy.data.actions))
if not acoes:
    if pedidas and armaduras:
        print("RENDER3D FALHOU nenhuma das animações pedidas está no .glb")
        sys.exit(1)
    acoes = [("pose", None)]

n_quadros = max(1, int(cfg.get("quadros", 4)))


def quadros_da(acao):
    if acao is None:
        return [scene.frame_current]
    ini, fim = acao.frame_range
    if n_quadros == 1 or fim <= ini:
        return [int(round(ini))]
    # o último quadro de um ciclo é igual ao primeiro: divide o intervalo sem repetir o fim
    return [ini + (fim - ini) * i / n_quadros for i in range(n_quadros)]


def pose(acao, f):
    for arm in armaduras:
        if acao is not None:
            acao_do_slot(arm.animation_data, acao)
    scene.frame_set(int(math.floor(f)), subframe=f - math.floor(f))


def pontos():
    dg = bpy.context.evaluated_depsgraph_get()
    for o in malhas:
        ev = o.evaluated_get(dg)
        m = ev.to_mesh()
        for v in m.vertices:
            yield ev.matrix_world @ v.co
        ev.to_mesh_clear()


# a caixa de todas as poses (a mesma escala e o mesmo eixo em todos os quadros)
lo = Vector((1e30, 1e30, 1e30))
hi = Vector((-1e30, -1e30, -1e30))
for _, acao in acoes:
    for f in quadros_da(acao):
        pose(acao, f)
        for p in pontos():
            lo = Vector((min(lo.x, p.x), min(lo.y, p.y), min(lo.z, p.z)))
            hi = Vector((max(hi.x, p.x), max(hi.y, p.y), max(hi.z, p.z)))
centro = (lo + hi) / 2
r = 0.0
for _, acao in acoes:
    for f in quadros_da(acao):
        pose(acao, f)
        for p in pontos():
            r = max(r, math.hypot(p.x - centro.x, p.y - centro.y))
r = max(r, 1e-4)
alt = hi.z - lo.z
e = math.radians(cfg.get("elevacao", 10))
W, H = int(cfg["largura"]), int(cfg["altura"])
meia_l = r
meia_a = (alt * math.cos(e) + 2 * r * math.sin(e)) / 2
escala = max(2 * meia_l, 2 * meia_a * W / H) if W >= H else max(2 * meia_a, 2 * meia_l * H / W)
escala *= 1.04
print(f"RENDER3D ESCALA {escala:.6f}")  # o lado maior do quadro, em metros (a altura do sprite no jogo)

cam_dados = bpy.data.cameras.new("camera_render3d")
cam_dados.type = "ORTHO"
cam_dados.ortho_scale = escala
cam = bpy.data.objects.new("camera_render3d", cam_dados)
scene.collection.objects.link(cam)
scene.camera = cam
dist = (alt + 2 * r) * 4 + 10
cam_dados.clip_end = dist * 3

# o desenho: o Workbench (rápido e igual toda vez), luz de estúdio, fundo transparente
scene.render.engine = "BLENDER_WORKBENCH"
scene.render.film_transparent = True
scene.render.resolution_x, scene.render.resolution_y = W, H
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = "PNG"
scene.render.image_settings.color_mode = "RGBA"
sh = scene.display.shading
sh.light = "STUDIO"
tem_textura = any(n.type == "TEX_IMAGE" for o in malhas for s in o.material_slots if s.material and s.material.use_nodes
                  for n in s.material.node_tree.nodes)
tem_cor = any(len(getattr(o.data, "color_attributes", [])) > 0 for o in malhas)
sh.color_type = "TEXTURE" if tem_textura else "VERTEX" if tem_cor else "MATERIAL"
try:
    scene.view_settings.view_transform = "Standard"  # as cores da textura sem o "Filmic"/"AgX"
except TypeError:
    pass

os.makedirs(cfg["saida"], exist_ok=True)
n = 0
for k, ang in enumerate(cfg["angulos"]):
    a = math.radians(ang)
    pos = centro + Vector((math.cos(e) * math.sin(a), -math.cos(e) * math.cos(a), math.sin(e))) * dist
    cam.location = pos
    cam.rotation_euler = (centro - pos).to_track_quat("-Z", "Y").to_euler()
    for nome, acao in acoes:
        for i, f in enumerate(quadros_da(acao)):
            pose(acao, f)
            scene.render.filepath = os.path.join(cfg["saida"], f"{nome}__{k}__{i:03d}.png")
            bpy.ops.render.render(write_still=True)
            n += 1
print(f"RENDER3D OK {n} quadros, {len(acoes)} animação(ões): {', '.join(b for b, _ in acoes)}; cor: {sh.color_type}")
