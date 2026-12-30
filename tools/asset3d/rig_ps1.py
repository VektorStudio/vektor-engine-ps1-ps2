"""O rig rígido de PS1 para um personagem em A-pose (o .glb texturizado do fluxo tools/asset3d): mede os marcos do
corpo na malha, desce os braços para a pose de descanso da engine por deformação suave, corta a malha nas 11 peças
(Quadril, Tronco, Cabeça, Braço/Antebraço E/D com a mão, Coxa/Canela E/D com o pé) e grava o .glb com o esqueleto que
o tools/glb_para_ps1.py lê. A conferência e as rodadas ficam no tools/asset3d/rig_iterar.py, que mede o personagem já
convertido (tools/asset3d/avaliar_ps1char.py). Plano: docs/jogos/HOLLOW_ATO1_PLANO.md, seção 5.3.

    blender -b --factory-startup --python tools/asset3d/rig_ps1.py -- <entrada.glb> <saida.glb> [opções JSON]

Opções (JSON): {"ajustes": {"upperarm_l": 1.0, ...} (cm ao longo do osso), "rosto": true, "relatorio": "rig.json"}.

Como mede (Blender: Z para cima, a frente em -Y, a esquerda do personagem em +X, como o glTF lido):
  - a superfície vira ~150 mil pontos sorteados nos triângulos; os marcos saem de fatias horizontais desses pontos:
    o pescoço é a fatia mais estreita do meio entre o ombro e o queixo; a axila, a fatia mais alta em que o braço já
    está separado do tronco; a virilha, a fatia mais alta com o vão entre as pernas;
  - o eixo de cada braço e de cada perna é a reta pelos centros das fatias dele; o cotovelo, o punho, o joelho e o
    tornozelo vêm das proporções humanas medidas sobre o comprimento real do membro;
  - cada triângulo vai para a peça do lado certo do plano da junta (perpendicular ao osso); as ilhas pequenas de uma
    peça dentro de outra vão para a vizinha que mais encosta nelas; a malha é separada entre as peças (nenhum vértice
    em duas) e o rosto de frente vira o material "rosto" (a textura à parte de 128).
"""
import json
import math
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

argv = sys.argv[sys.argv.index("--") + 1:]
ENTRADA, SAIDA = argv[0], argv[1]
OPC = json.loads(argv[2]) if len(argv) > 2 else {}

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=ENTRADA)
malhas = [o for o in bpy.context.scene.objects if o.type == "MESH"]
for o in bpy.context.scene.objects:
    o.select_set(o in malhas)
bpy.context.view_layer.objects.active = malhas[0]
if len(malhas) > 1:
    bpy.ops.object.join()
obj = bpy.context.view_layer.objects.active
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
me = obj.data
me.calc_loop_triangles()

V = np.array([v.co[:] for v in me.vertices])
T = np.array([t.vertices[:] for t in me.loop_triangles])
Z0, Z1 = V[:, 2].min(), V[:, 2].max()
H = Z1 - Z0
print(f"RIG malha: {len(V)} vértices, {len(T)} triângulos, altura {H:.3f}")

# ------------------------------------------------------------------------------------------------ os pontos da pele
A, B, C = V[T[:, 0]], V[T[:, 1]], V[T[:, 2]]
area = np.linalg.norm(np.cross(B - A, C - A), axis=1) / 2
rng = np.random.default_rng(7)
N = 150000
qual = rng.choice(len(T), N, p=area / area.sum())
r1, r2 = rng.random(N), rng.random(N)
s = np.sqrt(r1)
PT = A[qual] * (1 - s)[:, None] + B[qual] * (s * (1 - r2))[:, None] + C[qual] * (s * r2)[:, None]


def fatia(z, esp=0.006 * 1.0):
    return PT[np.abs(PT[:, 2] - z) < esp * H / 1.0 * 1.0 + 0.004]


def grupos_x(pts, passo=0.01):
    """Os grupos de pontos ao longo de x numa fatia (os vãos de mais de 2 passos separam): [(x0, x1), ...]."""
    if len(pts) == 0:
        return []
    xs = np.sort(pts[:, 0])
    grupos, ini = [], xs[0]
    for a, b in zip(xs[:-1], xs[1:]):
        if b - a > 2 * passo:
            grupos.append((ini, a))
            ini = b
    grupos.append((ini, xs[-1]))
    return grupos


# a virilha: de cima para baixo a partir de 55% da altura, a 1ª fatia com o vão no meio (x ~ 0) entre duas pernas
virilha = None
for z in np.arange(Z0 + 0.55 * H, Z0 + 0.25 * H, -0.004):
    g = grupos_x(fatia(z))
    meio = [gg for gg in g if gg[0] < 0 < gg[1]]
    if not meio and len([gg for gg in g if gg[1] < 0]) and len([gg for gg in g if gg[0] > 0]):
        # os dois grupos mais perto do meio são as pernas (os braços podem estar mais longe)
        virilha = z
        break
if virilha is None:
    sys.exit("ERRO: não achei o vão entre as pernas (a pose precisa das pernas um pouco abertas)")
# a roupa comprida (o sobretudo da Claire) esconde o vão: a 1ª fatia aberta é a barra, e o quadril desce junto (as pernas
# curtas reprovam o IKPESTEST). A opção "virilha" dá a altura certa, em fração da altura, medida do chão.
if OPC.get("virilha"):
    print(f"RIG virilha medida {virilha - Z0:.3f}; trocada por {OPC['virilha'] * H:.3f} (a opção)")
    virilha = Z0 + OPC["virilha"] * H

# a axila: de cima para baixo a partir de 85% da altura, a 1ª fatia com 3 grupos (braço, tronco, braço)
axila = None
for z in np.arange(Z0 + 0.85 * H, virilha, -0.003):
    g = grupos_x(fatia(z))
    if len(g) >= 3 and g[0][1] < -0.02 and g[-1][0] > 0.02:
        axila = z
        break
if axila is None:
    sys.exit("ERRO: não achei a axila (a pose precisa dos braços afastados do corpo)")

# o pescoço: a fatia mais estreita do grupo do meio entre a axila + 8% e a axila + 20% da altura
melhor, pescoco = 9e9, None
for z in np.arange(axila + 0.06 * H, min(axila + 0.20 * H, Z1 - 0.06 * H), 0.003):
    g = [gg for gg in grupos_x(fatia(z)) if gg[0] < 0.02 and gg[1] > -0.02]
    if g:
        lg = max(gg[1] - gg[0] for gg in g)
        if lg < melhor:
            melhor, pescoco = lg, z
print(f"RIG marcos: virilha {virilha - Z0:.3f} axila {axila - Z0:.3f} pescoço {pescoco - Z0:.3f} (do chão)")


def eixo_membro(lado, z_ini, z_fim, braco):
    """Os centros das fatias do braço (o grupo mais de fora) ou da perna (o grupo do lado) e a reta por eles."""
    cs = []
    for z in np.arange(z_ini, z_fim, -0.006 if z_fim < z_ini else 0.006):
        g = grupos_x(fatia(z))
        if braco and len(g) < 3:
            if cs:
                break  # a mão acabou: abaixo dela o grupo de fora já é o casaco ou a perna
            continue
        g = [gg for gg in g if (gg[0] > 0.0 if lado > 0 else gg[1] < 0.0)]
        if not g:
            continue
        gg = (g[-1] if lado > 0 else g[0]) if braco else (g[0] if lado > 0 else g[-1])
        pts = fatia(z)
        pts = pts[(pts[:, 0] >= gg[0]) & (pts[:, 0] <= gg[1])]
        cs.append(pts.mean(0))
    cs = np.array(cs)
    c = cs.mean(0)
    u, sv, vt = np.linalg.svd(cs - c)
    d = vt[0] if vt[0][2] < 0 else -vt[0]  # para baixo
    return c, d, cs


def ponta_extrema(c, d):
    """O ponto da pele mais longe ao longo do eixo (a ponta da mão / a sola) entre os do lado."""
    lado = np.sign(c[0])
    perto = PT[np.sign(PT[:, 0]) == lado]
    rel = perto - c
    dist_eixo = np.linalg.norm(rel - np.outer(rel @ d, d), axis=1)
    s_ = rel @ d
    perto = perto[(dist_eixo < 0.08 * H) & (s_ < 0.45 * H)]
    return perto[np.argmax((perto - c) @ d)]


J = {}
J["hips"] = np.array([0.0, PT[np.abs(PT[:, 2] - virilha) < 0.02][:, 1].mean(), virilha + 0.05 * H])
J["spine"] = J["hips"] + np.array([0, 0, 0.09 * H])
J["neck"] = np.array([0.0, fatia(pescoco)[:, 1].mean(), pescoco])
J["head"] = J["neck"] + np.array([0, 0, 0.05 * H])
EIXOS = {}
for lado, suf in ((1, "l"), (-1, "r")):
    c, d, cs = eixo_membro(lado, axila - 0.02 * H, virilha - 0.10 * H, True)
    ponta = ponta_extrema(c, d)
    # o ombro: o eixo na altura da axila + 4% (a junta fica dentro do ombro, acima do vão)
    # a junta do ombro pela altura do pescoço (a axila medida desce quando a malha tem a membrana do voxel)
    t = (pescoco - 0.05 * H - c[2]) / d[2]
    ombro = c + t * d
    comp = float((ponta - ombro) @ d)
    J[f"upperarm_{suf}"] = ombro
    J[f"lowerarm_{suf}"] = ombro + d * comp * (0.186 / 0.44)
    J[f"hand_{suf}"] = ombro + d * comp * (0.332 / 0.44)
    J[f"tip_arm_{suf}"] = ombro + d * comp
    EIXOS[f"arm_{suf}"] = d
    c, d, cs = eixo_membro(lado, virilha - 0.03 * H, Z0 + 0.10 * H, False)
    sola = ponta_extrema(c, d)
    t = (virilha + 0.03 * H - c[2]) / d[2]
    quadril = c + t * d
    comp = float((sola - quadril) @ d)
    J[f"thigh_{suf}"] = quadril
    J[f"calf_{suf}"] = quadril + d * comp * (0.245 / 0.53)
    J[f"foot_{suf}"] = quadril + d * comp * (0.485 / 0.53)
    J[f"tip_leg_{suf}"] = quadril + d * comp
    EIXOS[f"leg_{suf}"] = d
PONTA_OSSO = {"hips": "spine", "spine": "neck", "neck": "head", "upperarm_l": "lowerarm_l", "lowerarm_l": "hand_l",
              "hand_l": "tip_arm_l", "upperarm_r": "lowerarm_r", "lowerarm_r": "hand_r", "hand_r": "tip_arm_r",
              "thigh_l": "calf_l", "calf_l": "foot_l", "thigh_r": "calf_r", "calf_r": "foot_r"}
PAI_OSSO = {"spine": "hips", "neck": "spine", "head": "neck", "upperarm_l": "spine", "lowerarm_l": "upperarm_l",
            "hand_l": "lowerarm_l", "upperarm_r": "spine", "lowerarm_r": "upperarm_r", "hand_r": "lowerarm_r",
            "thigh_l": "hips", "calf_l": "thigh_l", "foot_l": "calf_l", "thigh_r": "hips", "calf_r": "thigh_r",
            "foot_r": "calf_r"}


def criar_esqueleto(J, nome):
    arm = bpy.data.armatures.new(nome)
    ao = bpy.data.objects.new(nome, arm)
    bpy.context.scene.collection.objects.link(ao)
    bpy.context.view_layer.objects.active = ao
    bpy.ops.object.mode_set(mode="EDIT")
    ossos = {}
    for j in ["hips", "spine", "neck", "head", "upperarm_l", "lowerarm_l", "hand_l", "upperarm_r", "lowerarm_r",
              "hand_r", "thigh_l", "calf_l", "foot_l", "thigh_r", "calf_r", "foot_r"]:
        b = arm.edit_bones.new(j)
        b.head = Vector(J[j])
        if j in PONTA_OSSO:
            b.tail = Vector(J[PONTA_OSSO[j]])
        elif j == "head":
            b.tail = Vector(J[j] + np.array([0, 0, 0.08 * H]))
        else:  # o pé: para a frente
            b.tail = Vector(J[j] + np.array([0, -0.06 * H, -0.02 * H]))
        if (b.tail - b.head).length < 1e-3:
            b.tail = b.head + Vector((0, 0, 0.02))
        if j in PAI_OSSO:
            b.parent = ossos[PAI_OSSO[j]]
        ossos[j] = b
    bpy.ops.object.mode_set(mode="OBJECT")
    return ao


def girar_osso(ao, j, R, J):
    """Gira o osso j em volta da junta dele, R (3x3) no espaço de descanso, depois do que os pais já giraram (a mesma
    conta de mundo_das_juntas: M = M_pai @ L)."""
    pb = ao.pose.bones[j]
    cab_m = Matrix.Translation(Vector(J[j]))
    L = cab_m @ Matrix(np.asarray(R).tolist()).to_4x4() @ cab_m.inverted()
    repouso = pb.bone.matrix_local
    pb.matrix = pb.matrix @ repouso.inverted() @ L @ repouso
    bpy.context.view_layer.update()


# o braço desce reto (a pose de descanso da engine) por deformação suave antes do corte rígido: o giro vai de 0 a
# 100% numa faixa de ±4% da altura em volta do ombro, só no cilindro do braço (como a pele dobra); girar a peça rígida
# abriria ~12 cm no alto do ombro
def rodrigues(eixo, ang):
    k = np.array([[0, -eixo[2], eixo[1]], [eixo[2], 0, -eixo[0]], [-eixo[1], eixo[0], 0]])
    return np.eye(3) + math.sin(ang) * k + (1 - math.cos(ang)) * (k @ k)


J0 = {k: v.copy() for k, v in J.items()}

# o grupo de pontos de cada braço em cada fatia de 1 cm abaixo da axila (na A-pose, com o vão até o tronco)
GRUPOS_BRACO = {"l": {}, "r": {}}
for zz in np.arange(axila, Z0 + 0.25 * H, -0.01):
    g = grupos_x(fatia(zz))
    if len(g) < 3:
        continue
    GRUPOS_BRACO["l"][int(round((zz - Z0) / 0.01))] = g[-1]
    GRUPOS_BRACO["r"][int(round((zz - Z0) / 0.01))] = g[0]
meio = [gg for k_ in sorted(GRUPOS_BRACO["l"], reverse=True)[:8]
        for gg in grupos_x(fatia(Z0 + k_ * 0.01)) if gg[0] < 0 < gg[1]]
MEIA_TRONCO = float(np.median([max(-gg[0], gg[1]) for gg in meio])) if meio else 0.12 * H
RAIO_BRACO = float(np.median([(g[1] - g[0]) / 2 for g in GRUPOS_BRACO["l"].values()])) if GRUPOS_BRACO["l"] else 0.03 * H
print(f"RIG tronco: meia-largura {MEIA_TRONCO:.3f}, raio do braço {RAIO_BRACO:.3f}")

# a peça de cada osso e a hierarquia (o pai de cada junta)
PECA = {"hips": "Quadril", "spine": "Tronco", "neck": "Cabeca", "upperarm_l": "BracoE", "lowerarm_l": "AntebracoE",
        "upperarm_r": "BracoD", "lowerarm_r": "AntebracoD", "thigh_l": "CoxaE", "calf_l": "CanelaE",
        "thigh_r": "CoxaD", "calf_r": "CanelaD"}
JUNTA_DA_PECA = {v: k for k, v in PECA.items()}
PAI = {"spine": "hips", "neck": "spine", "head": "neck", "upperarm_l": "spine", "lowerarm_l": "upperarm_l",
       "hand_l": "lowerarm_l", "upperarm_r": "spine", "lowerarm_r": "upperarm_r", "hand_r": "lowerarm_r",
       "thigh_l": "hips", "calf_l": "thigh_l", "foot_l": "calf_l", "thigh_r": "hips", "calf_r": "thigh_r",
       "foot_r": "calf_r"}

CENT = (V[T[:, 0]] + V[T[:, 1]] + V[T[:, 2]]) / 3


def cortar(J):
    """A peça de cada triângulo pelos planos das juntas, depois a limpeza das ilhas."""
    dono = np.full(len(T), "Tronco", dtype=object)
    dono[CENT[:, 2] < J["spine"][2]] = "Quadril"
    dono[CENT[:, 2] > J["neck"][2]] = "Cabeca"
    for suf, E in (("l", 1), ("r", -1)):
        d = EIXOS[f"arm_{suf}"]
        rel = CENT - J[f"upperarm_{suf}"]
        s_ = rel @ d
        perp = np.linalg.norm(rel - np.outer(s_, d), axis=1)
        fim = (J[f"tip_arm_{suf}"] - J[f"upperarm_{suf}"]) @ d + 0.03 * H
        no_braco = (s_ > 0) & (s_ < fim) & (np.sign(CENT[:, 0]) == E) & (CENT[:, 2] < J["neck"][2])
        # abaixo da axila: só o grupo de pontos do braço naquela fatia (o vão separa do tronco); acima, o ombro: perto
        # do eixo
        abaixo = CENT[:, 2] < axila
        no_grupo = np.zeros(len(CENT), bool)
        for k in np.nonzero(no_braco & abaixo)[0]:
            g = GRUPOS_BRACO[suf].get(int(round((CENT[k, 2] - Z0) / 0.01)))
            if g is not None and g[0] - 0.01 <= CENT[k, 0] <= g[1] + 0.01:
                no_grupo[k] = True
        no_braco &= np.where(abaixo, no_grupo, perp < 0.05 * H)
        # a membrana do voxel entre o braço e o tronco (do ombro até a axila medida): sai da malha
        xa = J[f"upperarm_{suf}"][0] + d[0] * ((CENT[:, 2] - J[f"upperarm_{suf}"][2]) / d[2])
        membrana = (np.sign(CENT[:, 0]) == E) & (CENT[:, 2] >= axila - 0.01) & \
                   (CENT[:, 2] < J[f"upperarm_{suf}"][2] - 0.03 * H) & \
                   (np.abs(CENT[:, 0]) > MEIA_TRONCO + 0.005) & (np.abs(CENT[:, 0]) < np.abs(xa) - RAIO_BRACO - 0.005)
        dono[membrana] = "MEMBRANA"
        no_braco &= ~membrana
        sc = (J[f"lowerarm_{suf}"] - J[f"upperarm_{suf}"]) @ d
        dono[no_braco & (s_ <= sc)] = "Braco" + ("E" if E > 0 else "D")
        dono[no_braco & (s_ > sc)] = "Antebraco" + ("E" if E > 0 else "D")
        d = EIXOS[f"leg_{suf}"]
        rel = CENT - J[f"thigh_{suf}"]
        s_ = rel @ d
        na_perna = (s_ > 0) & (np.sign(CENT[:, 0]) == E) & (dono != "MEMBRANA") & (dono != "Braco" + ("E" if E > 0 else "D")) & \
                   (dono != "Antebraco" + ("E" if E > 0 else "D"))
        sc = (J[f"calf_{suf}"] - J[f"thigh_{suf}"]) @ d
        dono[na_perna & (s_ <= sc)] = "Coxa" + ("E" if E > 0 else "D")
        perp = np.linalg.norm(rel - np.outer(s_, d), axis=1)
        dono[na_perna & (s_ > sc)] = "Canela" + ("E" if E > 0 else "D")
    # a limpeza: as ilhas pequenas (menos de 25% da maior ilha da peça) vão para a vizinha que mais encosta
    viz = [[] for _ in range(len(T))]
    aresta = {}
    for k, t in enumerate(T):
        for a, b in ((t[0], t[1]), (t[1], t[2]), (t[2], t[0])):
            e = (min(a, b), max(a, b))
            if e in aresta:
                viz[k].append(aresta[e])
                viz[aresta[e]].append(k)
            else:
                aresta[e] = k
    for _ in range(4):
        mudou = False
        for p in sorted(set(dono) - {"MEMBRANA"}):
            idx = np.nonzero(dono == p)[0]
            vistos, ilhas = set(), []
            for k in idx:
                if k in vistos:
                    continue
                pilha, ilha = [k], []
                vistos.add(k)
                while pilha:
                    q = pilha.pop()
                    ilha.append(q)
                    for w in viz[q]:
                        if w not in vistos and dono[w] == p:
                            vistos.add(w)
                            pilha.append(w)
                ilhas.append(ilha)
            if len(ilhas) < 2:
                continue
            maior = max(len(i) for i in ilhas)
            for ilha in ilhas:
                if len(ilha) >= 0.25 * maior:
                    continue
                conta = {}
                for q in ilha:
                    for w in viz[q]:
                        if dono[w] != p:
                            conta[dono[w]] = conta.get(dono[w], 0) + 1
                if conta:
                    novo = max(conta, key=conta.get)
                    dono[ilha] = novo
                    mudou = True
        if not mudou:
            break
    return dono


# ------------------------------------------------------------------------------------------------ o corte
# os ajustes da rodada (tools/asset3d/rig_iterar.py): cada junta anda N cm ao longo do osso dela
for j, cm in OPC.get("ajustes", {}).items():
    d = EIXOS.get(("arm_" if "arm" in j else "leg_") + j[-1]) if j[-2] == "_" else np.array([0, 0, -1.0])
    J[j] = J[j] + d * (cm / 100.0)


def bissetar_juntas(J):
    """Corta a malha no plano de cada junta (perto dela), como os modelos de PS1: o triângulo que cruzava a junta vira
    dois, um de cada lado, e a costura fica um anel no plano (sem o triângulo de uma peça entrando na outra e saindo
    como espinho quando a junta dobra). A UV acompanha (o bmesh interpola nas arestas cortadas)."""
    global V, T, CENT
    planos = [(J["neck"], np.array([0, 0, 1.0]), 0.08 * H)]
    for suf in ("l", "r"):
        planos += [(J[f"upperarm_{suf}"], EIXOS[f"arm_{suf}"], 0.07 * H),
                   (J[f"lowerarm_{suf}"], EIXOS[f"arm_{suf}"], 0.05 * H),
                   (J[f"thigh_{suf}"], EIXOS[f"leg_{suf}"], 0.08 * H),
                   (J[f"calf_{suf}"], EIXOS[f"leg_{suf}"], 0.06 * H)]
    bm = bmesh.new()
    bm.from_mesh(me)
    antes = len(bm.faces)
    for ponto, normal, raio in planos:
        bm.faces.ensure_lookup_table()
        fs = [f for f in bm.faces if (np.array(f.calc_center_median()[:]) - ponto) @ (np.array(f.calc_center_median()[:]) - ponto) < raio * raio]
        if not fs:
            continue
        geom = list({e for f in fs for e in f.edges}) + fs + list({v for f in fs for v in f.verts})
        bmesh.ops.bisect_plane(bm, geom=geom, plane_co=Vector(ponto), plane_no=Vector(normal), dist=1e-5)
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 3])
    bm.to_mesh(me)
    bm.free()
    me.update()
    me.calc_loop_triangles()
    V = np.array([v.co[:] for v in me.vertices])
    T = np.array([t.vertices[:] for t in me.loop_triangles])
    CENT = (V[T[:, 0]] + V[T[:, 1]] + V[T[:, 2]]) / 3
    print(f"RIG cortes nas juntas: {antes} -> {len(T)} triângulos")


if OPC.get("bissetar", True):
    bissetar_juntas(J)
dono = cortar(J)


def abaixar_bracos():
    """Depois do corte na A-pose (o braço longe do tronco): os braços descem com a deformação suave."""
    global V
    for suf, E in (("l", 1), ("r", -1)):
        d = EIXOS[f"arm_{suf}"]
        alvo = np.array([0, 0, -1.0])
        v = np.cross(d, alvo)
        eixo = v / np.linalg.norm(v)
        ang = math.atan2(np.linalg.norm(v), d @ alvo)
        o_ = J[f"upperarm_{suf}"].copy()
        rel = V - o_
        s_ = rel @ d
        perp = np.linalg.norm(rel - np.outer(s_, d), axis=1)
        w = np.clip((s_ + 0.04 * H) / (0.08 * H), 0, 1)
        w[(np.sign(V[:, 0]) != E) | (perp > 0.09 * H) | (V[:, 2] > J["neck"][2])] = 0
        for i in np.nonzero(w > 0)[0]:
            V[i] = o_ + rodrigues(eixo, ang * w[i]) @ (V[i] - o_)
        R = rodrigues(eixo, ang)
        for j in (f"lowerarm_{suf}", f"hand_{suf}", f"tip_arm_{suf}"):
            J[j] = o_ + R @ (J[j] - o_)
        EIXOS[f"arm_{suf}"] = alvo
        print(f"RIG braço {suf} desceu {math.degrees(ang):.1f} graus (deformação suave, {int((w > 0).sum())} vértices)")
    for i, vv in enumerate(me.vertices):
        vv.co = Vector(V[i])
    me.update()


abaixar_bracos()
contagem = {p: int((dono == p).sum()) for p in sorted(set(dono))}
membranas = contagem.pop("MEMBRANA", 0)
sim = {}
for a_, b_ in (("BracoE", "BracoD"), ("AntebracoE", "AntebracoD"), ("CoxaE", "CoxaD"), ("CanelaE", "CanelaD")):
    sim[a_[:-1]] = abs(contagem.get(a_, 0) - contagem.get(b_, 0)) / max(1, max(contagem.get(a_, 0), contagem.get(b_, 0)))
rel = {"triangulos": len(T), "altura": H, "pecas": contagem, "assimetria": sim,
       "juntas": {k: [round(float(c), 4) for c in v] for k, v in J.items()}}
print("RIG peças:", contagem)
print("RIG assimetria:", {k: round(v, 3) for k, v in sim.items()})

# ------------------------------------------------------------------------------------------------ separar e amarrar
# a malha é separada nas costuras (cada vértice de uma peça só) e cada peça vira um grupo de vértices
# o triângulo de cada face (a malha já vem em triângulos do Hunyuan/Blender; uma face de 4 lados leva o dono do 1º)
face_dono0 = {}
for k, lt in enumerate(me.loop_triangles):
    face_dono0.setdefault(lt.polygon_index, dono[k])
NOMES_P = sorted(set(face_dono0.values()))
bm = bmesh.new()
bm.from_mesh(me)
camada = bm.faces.layers.int.new("peca")
bm.faces.ensure_lookup_table()
for f in bm.faces:
    f[camada] = NOMES_P.index(face_dono0[f.index])
apagar = [f for f in bm.faces if face_dono0[f.index] == "MEMBRANA"]
if apagar:
    bmesh.ops.delete(bm, geom=apagar, context="FACES")
    print(f"RIG membrana: {len(apagar)} faces tiradas entre o braço e o tronco")
for i in range(1, len(NOMES_P)):
    if NOMES_P[i] == "MEMBRANA":
        continue
    fs = [f for f in bm.faces if f[camada] == i]
    if fs:
        bmesh.ops.split(bm, geom=fs, use_only_faces=False)
bm.to_mesh(me)
bm.free()
me.update()
pecas_attr = me.attributes["peca"].data
face_dono = {poly.index: NOMES_P[pecas_attr[poly.index].value] for poly in me.polygons}
grupos = {p: obj.vertex_groups.new(name=JUNTA_DA_PECA[p]) for p in set(dono) - {"MEMBRANA"}}
for poly in me.polygons:
    grupos[face_dono[poly.index]].add(list(poly.vertices), 1.0, "REPLACE")
compart = sum(1 for vv in me.vertices if len(vv.groups) > 1)
print(f"RIG separada: {len(me.vertices)} vértices, {compart} em mais de uma peça")

# o rosto: as faces da cabeça de frente para a câmera viram o material "rosto" (a textura à parte de 128, a cabeça vista
# de frente), para o rosto não sumir na textura do corpo de 128
if OPC.get("rosto_grade"):
    # a câmera da frente da grade da cabeça (a mesma conta do nó PSXVistasGuia com foco "cabeca", margem 1,15, nos eixos
    # do glTF: x, y = o z do Blender, z = -y do Blender): o rosto usa a vista de frente pintada pelo NanoBanana
    vg = np.array([(v.co.x, v.co.z, -v.co.y) for v in me.vertices])
    topo, base = vg[:, 1].max(), vg[:, 1].min()
    vc = vg[vg[:, 1] > topo - 0.15 * (topo - base)]
    lo, hi = vc.min(0), vc.max(0)
    centro = (lo + hi) / 2
    raio_h = np.sqrt(((vc[:, [0, 2]] - centro[[0, 2]]) ** 2).sum(1)).max()
    escala = max(2 * raio_h, hi[1] - lo[1]) * 1.15
    cab = [poly for poly in me.polygons if face_dono[poly.index] == "Cabeca" and poly.normal.y < -0.2]
    uvl = me.uv_layers.active
    mat_corpo = me.materials[0] if me.materials else bpy.data.materials.new("corpo")
    mat_corpo.name = "corpo"
    if not me.materials:
        me.materials.append(mat_corpo)
    img = bpy.data.images.load(OPC["rosto_grade"])
    w, h = img.size
    px = np.array(img.pixels[:]).reshape(h, w, 4)       # de baixo para cima
    frente = px[h // 2:, : w // 2, :].copy().ravel()     # o quadro de cima à esquerda da grade = a frente
    rosto_img = bpy.data.images.new("rosto", w // 2, h // 2)
    rosto_img.pixels[:] = frente
    rosto_img.pack()
    mat_rosto = bpy.data.materials.new("rosto")
    mat_rosto.use_nodes = True
    no = mat_rosto.node_tree.nodes.new("ShaderNodeTexImage")
    no.image = rosto_img
    mat_rosto.node_tree.links.new(no.outputs["Color"], mat_rosto.node_tree.nodes["Principled BSDF"].inputs["Base Color"])
    me.materials.append(mat_rosto)
    for poly in cab:
        poly.material_index = len(me.materials) - 1
        for li in poly.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            uvl.data[li].uv = ((co.x - centro[0]) / escala + 0.5, (co.z - centro[1]) / escala + 0.5)
    rel["rosto"] = {"faces": len(cab), "centro": centro.tolist(), "escala": float(escala)}
    print(f"RIG rosto: {len(cab)} faces de frente na cabeça, pela grade {OPC['rosto_grade']}")

# o esqueleto: os ossos com a cabeça nas juntas (os nomes que o glb_para_ps1.py conhece)
ao = criar_esqueleto(J, "esqueleto")
mod = obj.modifiers.new("Armature", "ARMATURE")
mod.object = ao
obj.parent = ao

if OPC.get("relatorio"):
    json.dump(rel, open(OPC["relatorio"], "w", encoding="utf-8"), ensure_ascii=False, indent=1)
for o in bpy.context.scene.objects:
    o.select_set(o in (obj, ao))
bpy.ops.export_scene.gltf(filepath=SAIDA, export_format="GLB", use_selection=True, export_skins=True,
                          export_animations=False, export_apply=False)
print(f"[RIG OK] {SAIDA}")
