# blender -b --factory-startup --python tools/montar_personagem.py -- <malha_atlas.glb> <textura.png> <saida.glb>
# O personagem do PS2 inteiro: a malha (1,70 m, pés no chão, olhando para -Y do Blender = +Z do glTF), o esqueleto de
# 16 ossos com os nomes que o Ps2Personagem/Retarget reconhecem + 3 ossos de fumaça, os pesos automáticos limitados a
# 2 ossos por vértice (o limite do PS2), o cigarro preso na mão direita (peso 1 no hand_r), a fumaça (3 baforadas que
# nascem na brasa, sobem, crescem e somem) e os clipes "andar" (1 s, 2 passos, no lugar) e "parado" (2 s).
import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

a = sys.argv[sys.argv.index("--") + 1:]
SRC, TEX, DST = a[0], a[1], a[2]
ALT = 1.70
FPS = 30

bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
sc.render.fps = FPS
bpy.ops.import_scene.gltf(filepath=SRC)
corpo = [o for o in sc.objects if o.type == "MESH"][0]
corpo.name = "fumante_corpo"
bpy.context.view_layer.objects.active = corpo
for o in sc.objects:
    o.select_set(o == corpo)
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
me = corpo.data
zs = [v.co.z for v in me.vertices]
xs = [v.co.x for v in me.vertices]
ys = [v.co.y for v in me.vertices]
z0, h = min(zs), max(zs) - min(zs)
s = ALT / h
cx = (min(xs) + max(xs)) / 2
cy = (min(ys) + max(ys)) / 2
for v in me.vertices:
    v.co = Vector(((v.co.x - cx) * s, (v.co.y - cy) * s, (v.co.z - z0) * s))
me.update()
# o .glb vem com um vértice por canto (as costuras da UV): solda para o peso por calor funcionar (a UV fica por canto)
bm = bmesh.new(); bm.from_mesh(me)
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
bm.to_mesh(me); bm.free(); me.update()
print("escala", s, "vértices soldados:", len(me.vertices))
REF = [v.co.copy() for v in me.vertices]   # a régua da roupa em peças (antes de cortar)
if len(a) > 3:
    # a régua fina: a malha alta da IA (centenas de milhares de vértices), na mesma escala (1,70 m, pés no chão, centro)
    import numpy as _np
    antes = set(sc.objects)
    bpy.ops.import_scene.gltf(filepath=a[3])
    alta = max([o for o in sc.objects if o not in antes and o.type == "MESH"], key=lambda o: len(o.data.vertices))  # o .glb do ComfyUI traz um cubo junto
    _v = _np.zeros(len(alta.data.vertices) * 3, _np.float32); alta.data.vertices.foreach_get("co", _v); _v = _v.reshape(-1, 3)
    _v = (_np.array(alta.matrix_world)[:3, :3] @ _v.T).T + _np.array(alta.matrix_world)[:3, 3]
    _lo, _hi = _v.min(0), _v.max(0)
    _v = (_v - _np.array([(_lo[0] + _hi[0]) / 2, (_lo[1] + _hi[1]) / 2, _lo[2]])) * (ALT / (_hi[2] - _lo[2]))
    REF = [Vector(x) for x in _v[::3]]
    for o in [o for o in sc.objects if o not in antes]:
        bpy.data.objects.remove(o, do_unlink=True)
    print("régua alta:", len(REF), "vértices")

# a textura final (256, 8 bits no conversor)
img = bpy.data.images.load(TEX)
img.pack()
mat = me.materials[0]
for n in mat.node_tree.nodes:
    if n.type == "TEX_IMAGE":
        n.image = img
        n.interpolation = "Closest"
mat.name = "fumante_textura"


def H(f):
    return f * ALT


# ------------------------------------------------------------------ as juntas (medidas na malha, em frações da altura)
# braço em A: do ombro (x 0,105/0,902 da altura, z 0,80) à ponta da mão (x 0,333, z 0,462)
OMB = Vector((0.118, 0.0, 0.800))
PONTA = Vector((0.333, -0.02, 0.462))
def ao_longo(p0, p1, t):
    return p0.lerp(p1, t)
COT = ao_longo(OMB, PONTA, 0.44)
PUN = ao_longo(OMB, PONTA, 0.78)
J = {
    "hips": (Vector((0, 0.0, 0.50)), Vector((0, 0.0, 0.58))),
    "spine": (Vector((0, 0.0, 0.58)), Vector((0, 0.0, 0.79))),
    "neck": (Vector((0, -0.005, 0.79)), Vector((0, -0.01, 0.855))),
    "head": (Vector((0, -0.01, 0.855)), Vector((0, -0.01, 1.0))),
}
for lado, sx in (("l", 1), ("r", -1)):  # o "l" do personagem fica em +X (ele olha para -Y)
    m = Vector((sx, 1, 1))
    J[f"upperarm_{lado}"] = (OMB * m, COT * m)
    J[f"lowerarm_{lado}"] = (COT * m, PUN * m)
    J[f"hand_{lado}"] = (PUN * m, PONTA * m)
    J[f"thigh_{lado}"] = (Vector((0.062 * sx, 0, 0.48)), Vector((0.068 * sx, 0, 0.27)))
    J[f"calf_{lado}"] = (Vector((0.068 * sx, 0, 0.27)), Vector((0.070 * sx, 0.01, 0.05)))
    J[f"foot_{lado}"] = (Vector((0.070 * sx, 0.01, 0.05)), Vector((0.072 * sx, -0.075, 0.012)))
PAI = {"hips": None, "spine": "hips", "neck": "spine", "head": "neck"}
for lado in "lr":
    PAI.update({f"upperarm_{lado}": "spine", f"lowerarm_{lado}": f"upperarm_{lado}", f"hand_{lado}": f"lowerarm_{lado}",
                f"thigh_{lado}": "hips", f"calf_{lado}": f"thigh_{lado}", f"foot_{lado}": f"calf_{lado}"})

arm_d = bpy.data.armatures.new("esqueleto")
arm = bpy.data.objects.new("fumante", arm_d)
sc.collection.objects.link(arm)
bpy.context.view_layer.objects.active = arm
for o in sc.objects:
    o.select_set(o == arm)
bpy.ops.object.mode_set(mode="EDIT")
for nome, (c, t) in J.items():
    b = arm_d.edit_bones.new(nome)
    b.head = Vector((H(c.x), H(c.y), H(c.z)))
    b.tail = Vector((H(t.x), H(t.y), H(t.z)))
    b.roll = 0
for nome, pai in PAI.items():
    if pai:
        arm_d.edit_bones[nome].parent = arm_d.edit_bones[pai]
        arm_d.edit_bones[nome].use_connect = False
for b in arm_d.edit_bones:
    b.use_deform = True
bpy.ops.object.mode_set(mode="OBJECT")

# ------------------------------------------------------------------ pesos automáticos, no máximo 2 por vértice
# ------------------------------------------------------------------ as mãos: a da IA vem em lâmina com dedos em espinho;
# sai tudo depois do punho e entram mãos low-poly modeladas aqui (palma, dedos juntos curvados, polegar), na cor da pele
PELE = (206, 201, 189)
def tira_mao(sx):
    o0 = Vector((OMB.x * sx, OMB.y, OMB.z)) * ALT
    p1 = Vector((PONTA.x * sx, PONTA.y, PONTA.z)) * ALT
    d = p1 - o0
    bm = bmesh.new(); bm.from_mesh(me)
    def no_braco(c):
        t = (c - o0).dot(d) / d.length_squared
        perp = (o0 + d * t - c).length
        return t > 0.745 and perp < 0.09 and c.x * sx > 0
    fora = [f for f in bm.faces if no_braco(f.calc_center_median())]
    bmesh.ops.delete(bm, geom=fora, context="FACES")
    bm.to_mesh(me); bm.free(); me.update()
for sx in (1, -1):
    tira_mao(sx)
# os pedaços soltos que o corte deixou (ilhas com menos de 12 faces) saem
bm = bmesh.new(); bm.from_mesh(me); bm.faces.ensure_lookup_table()
visto, soltas = set(), []
for f0 in bm.faces:
    if f0.index in visto: continue
    ilha, pilha = [], [f0]; visto.add(f0.index)
    while pilha:
        f = pilha.pop(); ilha.append(f)
        for e in f.edges:
            for g in e.link_faces:
                if g.index not in visto: visto.add(g.index); pilha.append(g)
    if len(ilha) < 12: soltas += ilha
bmesh.ops.delete(bm, geom=soltas, context="FACES")
bm.to_mesh(me); bm.free(); me.update()
print("ilhas soltas removidas:", len(soltas), "faces")
# da malha da IA fica só a cabeça (do queixo para cima, com o rosto projetado); o corpo vira roupa em peças (regra 14)
bm = bmesh.new(); bm.from_mesh(me)
bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.calc_center_median().z < 0.862 * ALT], context="FACES")
bm.to_mesh(me); bm.free(); me.update()
corpo.name = "cabeca"
ALVO_CABECA = int(os.environ.get("ALVO_CABECA", 300))  # baixar se o total passar de 1.600 (o v2 de 05/11: 1.609 com 300)
n_tri = sum(len(p.vertices) - 2 for p in me.polygons)
if n_tri > ALVO_CABECA:
    dec = corpo.modifiers.new("reduz", "DECIMATE")
    dec.decimate_type = "COLLAPSE"; dec.ratio = ALVO_CABECA / n_tri
    dec.use_symmetry = True; dec.symmetry_axis = "X"; dec.use_collapse_triangulate = True
    bpy.context.view_layer.objects.active = corpo
    bpy.ops.object.modifier_apply(modifier="reduz")
print("cabeça:", n_tri, "->", len(me.polygons), "triângulos")

def caixa(bm, c0, c1, larg0, larg1, esp0, esp1, w, n):
    """Um tronco de pirâmide de c0 a c1 (larguras em w, espessuras em n)."""
    vs = []
    for c, lg, es in ((c0, larg0, esp0), (c1, larg1, esp1)):
        for a_, b_ in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
            vs.append(bm.verts.new(c + w * (a_ * lg / 2) + n * (b_ * es / 2)))
    f = [(0, 1, 2, 3), (4, 7, 6, 5), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)]
    for q in f:
        bm.faces.new([vs[i] for i in q])

maos_me = bpy.data.meshes.new("maos")
bm = bmesh.new()


def tubo(bm, pts, raios, w, n, lados, tampa_ini=False, tampa_fim=True):
    """Um tubo pela linha `pts`, com seção elíptica (raio em w, raio em n) em cada ponto; tampa nas pontas."""
    aneis = []
    for k, (p, (rw, rn)) in enumerate(zip(pts, raios)):
        dk = (pts[min(k + 1, len(pts) - 1)] - pts[max(k - 1, 0)]).normalized()
        nk = (n - dk * n.dot(dk)).normalized()
        wk = dk.cross(nk).normalized()
        if wk.dot(w) < 0: wk = -wk
        aneis.append([bm.verts.new(p + wk * (rw * math.cos(2 * math.pi * (i + 0.5) / lados))
                                   + nk * (rn * math.sin(2 * math.pi * (i + 0.5) / lados))) for i in range(lados)])
    for a0, a1 in zip(aneis, aneis[1:]):
        for i in range(lados):
            bm.faces.new((a0[i], a0[(i + 1) % lados], a1[(i + 1) % lados], a1[i]))
    if tampa_ini: bm.faces.new(list(reversed(aneis[0])))
    if tampa_fim: bm.faces.new(aneis[-1])


def dobra(d, n, ang):
    """A direção d dobrada `ang` radianos para o lado da palma (n)."""
    return (d * math.cos(ang) + n * math.sin(ang)).normalized()


for lado, sx in (("l", 1), ("r", -1)):
    w0 = Vector((PUN.x * sx, PUN.y, PUN.z)) * ALT
    tip = Vector((PONTA.x * sx, PONTA.y, PONTA.z)) * ALT
    d = (tip - w0).normalized()
    n = Vector((-sx, 0, 0)); n = (n - d * n.dot(d)).normalized()   # a palma olha para a coxa
    w = d.cross(n).normalized()
    if w.y > 0: w = -w                               # w aponta para a frente (-Y): o lado do polegar
    base = w0 - d * 0.034                            # entra na manga: sem buraco no punho
    PALMA = 0.096
    # a palma: 4 anéis de 6 lados (punho estreito, meio largo, nós dos dedos), achatada, curvando de leve
    dp = dobra(d, n, 0.08)
    pal = [base, base + d * 0.036, base + dp * 0.069, base + dp * PALMA]
    tubo(bm, pal, [(0.020, 0.016), (0.026, 0.015), (0.035, 0.013), (0.034, 0.010)], w, n, 6, tampa_ini=True, tampa_fim=True)
    nos = base + dp * (PALMA - 0.004)
    # os 4 dedos (indicador do lado do polegar): o deslocamento em w, o comprimento e a curva das 3 falanges
    if lado == "r":   # segura o cigarro: indicador e médio meio dobrados; anelar e mínimo fechados
        curvas = [(0.35, 0.45, 0.30), (0.40, 0.50, 0.30), (1.15, 1.25, 0.85), (1.20, 1.30, 0.85)]
    else:             # relaxada: cada dedo um pouco mais dobrado que o vizinho
        curvas = [(0.18, 0.30, 0.22), (0.22, 0.34, 0.24), (0.27, 0.38, 0.26), (0.32, 0.42, 0.28)]
    dedos_def = [(+0.0255, 0.074, 0.0080), (+0.0085, 0.082, 0.0082), (-0.0085, 0.077, 0.0077), (-0.0250, 0.060, 0.0068)]
    for k, ((off, comp, r), (c1, c2, c3)) in enumerate(zip(dedos_def, curvas)):
        p0 = nos + w * off - dp * (0.004 if k in (0, 3) else 0.0)
        a = 0.0; pts = [p0]; dd = dp
        for frac, c in zip((0.46, 0.32, 0.22), (c1, c2, c3)):
            a += c
            dd = dobra(dp, n, a)
            pts.append(pts[-1] + dd * comp * frac)
        tubo(bm, pts, [(r, r * 0.92), (r * 0.95, r * 0.88), (r * 0.85, r * 0.8), (r * 0.7, r * 0.62)], w, n, 4,
             tampa_ini=False, tampa_fim=True)
        if lado == "r" and k == 0:
            P_IND = pts[1]
        if lado == "r" and k == 1:
            P_MED = pts[1]; D_MED = (pts[1] - pts[0]).normalized()
    # o polegar: sai da base da palma, do lado da frente, aponta para os dedos e fecha para a palma
    t0 = base + d * 0.038 + w * 0.022 + n * 0.006
    dt = (d * 0.55 + w * 0.55 + n * 0.30).normalized()
    fecha = 0.55 if lado == "r" else 0.25
    t1 = t0 + dt * 0.036
    t2 = t1 + dobra(dt, (n - w * 0.4).normalized(), fecha) * 0.030
    tubo(bm, [t0, t1, t2], [(0.011, 0.010), (0.009, 0.0085), (0.007, 0.0065)], w, n, 4, tampa_ini=False, tampa_fim=True)
    if lado == "r":
        # o cigarro passa entre o indicador e o médio, atravessando a mão (de dentro para fora), um pouco para a frente
        PEGA_R = (P_IND + P_MED) / 2
        FRENTE_R = (-n * 0.75 + w * 0.45 + D_MED * 0.15).normalized()
        DEDOS_R = D_MED
bmesh.ops.triangulate(bm, faces=bm.faces[:])
bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
bm.to_mesh(maos_me); bm.free()
maos = bpy.data.objects.new("maos", maos_me)
sc.collection.objects.link(maos)
maos.parent = arm
mod = maos.modifiers.new("esqueleto", "ARMATURE"); mod.object = arm
gl = maos.vertex_groups.new(name="hand_l"); gr = maos.vertex_groups.new(name="hand_r")
for v in maos_me.vertices:
    (gl if v.co.x > 0 else gr).add([v.index], 1.0, "REPLACE")
print("mãos: triângulos", len(maos_me.polygons))



# ------------------------------------------------------------------ materiais de cor (sem textura)
def mat_cor(nome, rgb):
    m = bpy.data.materials.new(nome)
    m.use_nodes = True
    bs = m.node_tree.nodes["Principled BSDF"]
    bs.inputs["Base Color"].default_value = (*rgb, 1)
    bs.inputs["Roughness"].default_value = 1.0
    return m


def srgb(hexs):
    # o conversor do PS2 (Ps2Personagem) lê a cor do material do .glb como sRGB (a mesma da textura): vai o valor
    # do desenho direto, sem passar para o linear (senão o verde do terno vira quase preto no console)
    return tuple(int(hexs[i:i + 2], 16) / 255 for i in (0, 2, 4))


maos_me.materials.append(mat_cor("pele", srgb("%02X%02X%02X" % PELE)))

# ------------------------------------------------------------------ as mechas: pontas de cabelo em 3D (o desenho tem o
# cabelo bagunçado em pontas: franja até a sobrancelha, os lados cobrindo a orelha, a nuca em pontas). Cada mecha é uma
# pirâmide de 3 lados (3 triângulos) que nasce um pouco dentro da cabeça e cresce para fora e para baixo; peso 1 na cabeça.
cab_vs = [v.co.copy() for v in me.vertices if v.co.z > 0.875 * ALT]
cab_c = sum(cab_vs, Vector()) / len(cab_vs)
cab_c.z = 0.925 * ALT


def raiz(az, el):
    """O ponto da superfície da cabeça na direção (azimute a partir da frente -Y, elevação), em graus."""
    a, e = math.radians(az), math.radians(el)
    d = Vector((math.sin(a) * math.cos(e), -math.cos(a) * math.cos(e), math.sin(e)))
    melhor = max(cab_vs, key=lambda p: (p - cab_c).normalized().dot(d) * 4 + (p - cab_c).length)
    return melhor, d


MECHAS = [  # azimute, elevação, crescimento (para fora, para baixo, para a frente), comprimento, largura
    # a franja: cai até a sobrancelha, em pontas desencontradas
    (-38, 28, (0.25, -1.0, 0.35), 0.050, 0.016), (-18, 32, (0.1, -1.0, 0.45), 0.058, 0.018),
    (0, 34, (0.0, -1.0, 0.40), 0.052, 0.017), (17, 31, (-0.1, -1.0, 0.45), 0.060, 0.018),
    (36, 27, (-0.25, -1.0, 0.35), 0.048, 0.016),
    # os lados: cobrem a orelha
    (-80, 8, (0.45, -1.0, 0.0), 0.052, 0.018), (-105, 0, (0.4, -1.0, -0.1), 0.048, 0.017),
    (80, 8, (0.45, -1.0, 0.0), 0.052, 0.018), (105, 0, (0.4, -1.0, -0.1), 0.048, 0.017),
    # a nuca
    (155, -8, (0.3, -1.0, -0.35), 0.050, 0.018), (180, -12, (0.2, -1.0, -0.4), 0.055, 0.019),
    (205, -8, (0.3, -1.0, -0.35), 0.050, 0.018),
    # o alto: arrepiado, para trás e para os lados
    (170, 50, (0.5, -0.6, -0.7), 0.042, 0.017), (-140, 40, (0.6, -0.8, -0.5), 0.040, 0.016),
    (140, 40, (0.6, -0.8, -0.5), 0.040, 0.016),   # o alto: deitadas para trás (nada de chifre)
]
cab_me = bpy.data.meshes.new("mechas")
bm = bmesh.new()
for az, el, (fora, baixo, frente), comp, larg in MECHAS:
    p, d = raiz(az, el)
    # o crescimento: para fora (d), para baixo (-Z) e para a frente do rosto (-Y)
    g = Vector((d.x * fora, d.y * fora, 0)) + Vector((0, 0, baixo)) + Vector((0, -frente, 0)) + d * 0.15
    g.normalize()
    base_c = p - d * 0.006                      # nasce um pouco dentro (sem fresta)
    e1 = g.cross(d if abs(g.dot(d)) < 0.95 else Vector((0, 0, 1))).normalized()
    e2 = g.cross(e1).normalized()
    b = [bm.verts.new(base_c + (e1 * math.cos(k * 2.094) + e2 * math.sin(k * 2.094)) * larg * 0.5) for k in range(3)]
    ponta = bm.verts.new(base_c + g * comp)
    for k in range(3):
        bm.faces.new((b[k], b[(k + 1) % 3], ponta))
bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
bm.to_mesh(cab_me); bm.free()
mechas = bpy.data.objects.new("mechas", cab_me)
sc.collection.objects.link(mechas)
cab_me.materials.append(mat_cor("cabelo", srgb("121316")))
mechas.parent = arm
mod = mechas.modifiers.new("esqueleto", "ARMATURE"); mod.object = arm
mechas.vertex_groups.new(name="head").add(list(range(len(cab_me.vertices))), 1.0, "REPLACE")
print("mechas: triângulos", len(cab_me.polygons))

# ------------------------------------------------------------------ a roupa em peças (regra 14 do CLAUDE.md): a malha da IA
# é só a régua (a largura e a profundidade do corpo em cada altura); cada peça é uma malha própria com a sua cor.
import numpy as np

REFV = np.array(REF)            # os vértices do corpo inteiro da IA, antes do corte (1,70 m, -Y = frente)


def fatia(z0, z1, filtro=None):
    """O centro e os raios (X e Y) do corpo entre as alturas z0 e z1 (m), pelos percentis (sem as pontas soltas)."""
    m = (REFV[:, 2] >= z0) & (REFV[:, 2] < z1)
    if filtro is not None:
        m &= filtro(REFV)
    p = REFV[m]
    if len(p) < 4:
        return None
    lo, hi = np.percentile(p[:, :2], 4, axis=0), np.percentile(p[:, :2], 96, axis=0)
    c = (lo + hi) / 2
    return Vector((c[0], c[1], (z0 + z1) / 2)), (hi[0] - lo[0]) / 2, (hi[1] - lo[1]) / 2


def aneis_tubo(bm, aneis, lados, abre=None, tampa_ini=False, tampa_fim=False, mat=0):
    """aneis = [(centro, e_lado, e_frente, raio_lado, raio_frente)]; o ângulo 0 é a frente. abre(i, ang) = True tira a
    face (a abertura do paletó). Devolve os anéis de vértices."""
    vs = []
    for c, e1, e2, r1, r2 in aneis:
        vs.append([bm.verts.new(c + e1 * (r1 * math.sin(2 * math.pi * k / lados)) + e2 * (r2 * math.cos(2 * math.pi * k / lados)))
                   for k in range(lados)])
    for i in range(len(vs) - 1):
        for k in range(lados):
            ang = 2 * math.pi * (k + 0.5) / lados
            ang = ang - 2 * math.pi if ang > math.pi else ang
            if abre and abre(i, ang):
                continue
            f = bm.faces.new((vs[i][k], vs[i + 1][k], vs[i + 1][(k + 1) % lados], vs[i][(k + 1) % lados]))
            f.material_index = mat
    if tampa_ini:
        bm.faces.new(list(reversed(vs[0]))).material_index = mat
    if tampa_fim:
        bm.faces.new(vs[-1]).material_index = mat
    return vs


def nova_peca(nome, cores, construir):
    me_p = bpy.data.meshes.new(nome)
    bm = bmesh.new()
    construir(bm)
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bm.to_mesh(me_p); bm.free()
    for nm, c in cores:
        me_p.materials.append(mat_cor(nm, srgb(c)))
    ob = bpy.data.objects.new(nome, me_p)
    sc.collection.objects.link(ob)
    print(f"peça {nome}: {len(me_p.polygons)} triângulos")
    return ob


EX, EF = Vector((1, 0, 0)), Vector((0, -1, 0))   # o lado (+X) e a frente (-Y)
COR = {"terno": "6E765F", "calca": "646C56", "lapela": "5F6752", "camisa": "1B1B1D", "pele": "CEC9BD", "sapato": "17171A"}
TORSO_LARG = lambda P: np.abs(P[:, 0]) < 0.125 * ALT        # sem os braços (em A, longe do tronco)


def calca(bm):
    for sx in (1, -1):
        aneis = []
        for zf in (0.045, 0.10, 0.17, 0.24, 0.30, 0.36, 0.42, 0.47, 0.53):
            z = zf * ALT
            filtro = (lambda P, sx=sx: P[:, 0] * sx > 0.004) if zf < 0.47 else (lambda P, sx=sx: (P[:, 0] * sx > -0.01) & TORSO_LARG(P))
            f = fatia(z - 0.018, z + 0.018, filtro)
            c, rx, ry = f
            if zf >= 0.47:            # acima da virilha: meia bacia de cada lado
                c = Vector((sx * max(abs(c.x), rx * 0.5), c.y, z)); rx = rx * 0.55
            aneis.append((Vector((c.x, c.y, z)), EX, EF, rx * 1.02, ry * 1.02))
        aneis_tubo(bm, aneis, 8)


def sapatos(bm):
    for sx in (1, -1):
        p = REFV[(REFV[:, 2] < 0.06 * ALT) & (REFV[:, 0] * sx > 0.01)]
        lo, hi = np.percentile(p[:, :2], 3, axis=0), np.percentile(p[:, :2], 97, axis=0)
        cx, cy = (lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2
        rx, ry = (hi[0] - lo[0]) / 2 * 1.04, (hi[1] - lo[1]) / 2 * 1.04
        tor = fatia(0.06 * ALT, 0.09 * ALT, lambda P, sx=sx: P[:, 0] * sx > 0.004)
        aneis = [(Vector((cx, cy, 0.004)), EX, EF, rx, ry),
                 (Vector((cx, cy, 0.04)), EX, EF, rx * 0.96, ry * 0.97),
                 (Vector((tor[0].x, tor[0].y + 0.01, 0.085)), EX, EF, tor[1] * 0.95, tor[2] * 0.95)]
        aneis_tubo(bm, aneis, 8, tampa_ini=True)


def torso_aneis(zfs, escala, extra=0.0):
    out = []
    for zf in zfs:
        z = zf * ALT
        filtro = TORSO_LARG if zf < 0.78 else (lambda P: np.abs(P[:, 0]) < 0.11 * ALT)
        c, rx, ry = fatia(z - 0.02, z + 0.02, filtro)
        out.append((Vector((0.0, c.y, z)), EX, EF, rx * escala + extra, ry * escala + extra))
    return out


PESC = fatia(0.815 * ALT, 0.86 * ALT, lambda P: np.abs(P[:, 0]) < 0.05 * ALT)


def camisa(bm):
    a_ = torso_aneis((0.47, 0.56, 0.65, 0.74, 0.80), 0.92)
    a_.append((Vector((0, PESC[0].y, 0.835 * ALT)), EX, EF, PESC[1] * 1.25, PESC[2] * 1.25))
    aneis_tubo(bm, a_, 10)


# a boca da gola (vezes o pescoço): 1,7 abria para fora e, com o tronco inclinado (a corrida), a borda de trás virava
# uma ponta para cima (05/11); rente ao pescoço não tem ponta
GOLA = float(os.environ.get("GOLA", "1.2"))
ZJ = (0.455, 0.53, 0.62, 0.70, 0.765, 0.80, 0.818, 0.835)
ABRE = (0.34, 0.34, 0.36, 0.42, 0.50, 0.62, 0.80, 1.05)
OMBRO_X = {0.765: 0.226, 0.80: 0.188, 0.818: 0.13}
OMBRO_MAX = float(os.environ.get("OMBRO_MAX", "1.0"))  # o teto da meia largura do paletó nos ombros (fração da altura)     # a largura do paletó nos ombros (m), sem cava aberta        # meia abertura da frente (rad) em cada faixa


def jaqueta(bm):
    a_ = torso_aneis(ZJ[:-1], 1.0, 0.006)
    for i, zf in enumerate(ZJ[:-1]):
        if zf in OMBRO_X:
            c, e1, e2, rx, ry = a_[i]
            # o teto: a largura medida na IA inclui o começo dos braços em A; com o braço descido, o excesso virava ponta
            a_[i] = (c, e1, e2, min(max(rx, OMBRO_X[zf]), OMBRO_MAX * ALT), ry * (0.85 if zf > 0.81 else 1.0))
    a_.append((Vector((0, PESC[0].y + 0.004, ZJ[-1] * ALT)), EX, EF, PESC[1] * GOLA, PESC[2] * GOLA * 1.03))
    global ANEIS_J
    ANEIS_J = aneis_tubo(bm, a_, 16, abre=lambda i, ang: abs(ang) < ABRE[i])


def lapelas(bm):
    """As lapelas: abas por cima da borda da abertura, do colarinho até o peito, viradas para fora."""
    for sx in (1, -1):
        pts = []
        for zf, alt_a, larg in ((0.63, 0.38, 0.004), (0.69, 0.42, 0.020), (0.745, 0.50, 0.036), (0.79, 0.62, 0.034),
                                (0.825, 0.85, 0.016)):
            z = zf * ALT
            c, rx, ry = fatia(z - 0.02, z + 0.02, TORSO_LARG if zf < 0.78 else (lambda P: np.abs(P[:, 0]) < 0.11 * ALT))
            if zf > 0.8:
                rx, ry = PESC[1] * GOLA, PESC[2] * GOLA * 1.03
            borda = Vector((sx * (rx + 0.006) * math.sin(alt_a), c.y - (ry + 0.006) * math.cos(alt_a), z))
            fora = Vector((sx * math.cos(alt_a), math.sin(alt_a) * 0.6, 0)).normalized()
            pts.append((borda + EF * 0.004, borda + fora * larg + EF * 0.009))
        for frente_verso in (0, 1):
            vs = [(bm.verts.new(p0), bm.verts.new(p1)) for p0, p1 in pts]
            for (a0, a1), (b0, b1) in zip(vs, vs[1:]):
                q = (a0, a1, b1, b0) if frente_verso == 0 else (a0, b0, b1, a1)
                bm.faces.new(q)


def mangas(bm):
    for sx in (1, -1):
        o0 = Vector((OMB.x * sx, OMB.y, OMB.z)) * ALT
        p1 = Vector((PUN.x * sx, PUN.y, PUN.z)) * ALT
        d = (p1 - o0); L = d.length; d.normalize()
        ef = (EF - d * EF.dot(d)).normalized()
        el = d.cross(ef).normalized()
        rel = REFV - np.array(o0)
        t = rel @ np.array(d) / L
        perp = np.linalg.norm(rel - np.outer(t * L, np.array(d)), axis=1)
        aneis = []
        for ti in (float(os.environ.get("MANGA_T0", "-0.10")), 0.14, 0.34, 0.54, 0.72, 0.88, 1.0):
            m = (np.abs(t - ti) < 0.05) & (perp < 0.075) & (REFV[:, 0] * sx > 0.10 * ALT)
            if m.sum() >= 4 and ti > 0.05:
                q = rel[m]
                pl, pf = q @ np.array(el), q @ np.array(ef)
                cl, cf = (np.percentile(pl, 5) + np.percentile(pl, 95)) / 2, (np.percentile(pf, 5) + np.percentile(pf, 95)) / 2
                rl, rf = (np.percentile(pl, 95) - np.percentile(pl, 5)) / 2, (np.percentile(pf, 95) - np.percentile(pf, 5)) / 2
            else:
                cl, cf, rl, rf = 0.0, 0.0, 0.062 * float(os.environ.get("MANGA_R0", "1")), 0.058   # no ombro: largo, cobre a axila e a cava do paletó
            c = o0 + d * (ti * L) + el * cl + ef * cf
            r = 1.04 if ti < 0.95 else 1.12                  # o punho um pouco mais largo (a mão entra)
            aneis.append((c, el, ef, max(rl, 0.028) * r, max(rf, 0.028) * r))
        aneis_tubo(bm, aneis, 8)


def pescoco(bm):
    a_ = []
    for zf, k in ((0.80, 0.80), (0.84, 0.76), (0.876, 0.72)):
        a_.append((Vector((0, PESC[0].y, zf * ALT)), EX, EF, PESC[1] * k, PESC[2] * k))
    aneis_tubo(bm, a_, 8)


PECAS = [
    nova_peca("calca", [("calca", COR["calca"])], calca),
    nova_peca("sapatos", [("sapato", COR["sapato"])], sapatos),
    nova_peca("camisa", [("camisa", COR["camisa"])], camisa),
    nova_peca("paleto", [("terno", COR["terno"])], jaqueta),
    nova_peca("lapelas", [("lapela", COR["lapela"])], lapelas),
    nova_peca("mangas", [("manga", COR["terno"])], mangas),
    nova_peca("pescoco", [("pescoco", COR["pele"])], pescoco),
]


# ------------------------------------------------------------------ os pesos de cada peça: os 2 ossos mais perto entre os
# que podem mexer nela (a barra do paletó não segue a coxa; o sapato só o pé e a canela), peso ~ 1/d^4, no máximo 2
ossos = {b.name: (b.head_local.copy(), b.tail_local.copy()) for b in arm_d.bones}
OMBRO_TOPO = float(os.environ.get("OMBRO_TOPO", "1.0"))  # 1.0 = sem limite (o comportamento antigo)
LR = lambda *n: [f"{x}_{l}" for x in n for l in "lr"]
PODE = {"calca": ["hips"] + LR("thigh", "calf"), "sapatos": LR("foot", "calf"), "camisa": ["hips", "spine", "neck"],
        # a gola segue só o tronco: com o osso do pescoço, o canto de trás subia numa ponta quando a cabeça ia para a
        # frente (a corrida, o pulo; 05/11); quem acompanha o pescoço é a peça "pescoco"
        "paleto": ["hips", "spine"] + LR("upperarm"), "lapelas": ["spine"],
        "mangas": ["spine"] + LR("upperarm", "lowerarm", "hand"), "pescoco": ["spine", "neck", "head"], "cabeca": ["head", "neck"]}
def dist_seg(p, h0, t0):
    d = t0 - h0
    t = max(0.0, min(1.0, (p - h0).dot(d) / d.length_squared))
    return (h0 + d * t - p).length
for ob in PECAS + [corpo]:
    ob.parent = arm
    for g in list(ob.vertex_groups):
        ob.vertex_groups.remove(g)
    mod = ob.modifiers.new("esqueleto", "ARMATURE"); mod.object = arm
    pode = PODE[ob.name]
    grupos = {n: ob.vertex_groups.new(name=n) for n in pode}
    for v in ob.data.vertices:
        pv = pode
        if ob.name == "paleto" and not (abs(v.co.x) > 0.17 and 0.75 * ALT < v.co.z < OMB.z * ALT + OMBRO_TOPO):
            # só a ponta do ombro segue o braço; acima da junta (OMBRO_TOPO), o topo girava para fora e para cima
            # quando o braço descia da pose A (as "asas" do paletó, 05/11)
            pv = [n for n in pode if not n.startswith("upperarm")]
        ds = sorted((dist_seg(v.co, *ossos[n]), n) for n in pv)
        (d1, n1) = ds[0]
        w1 = 1 / max(d1, 0.004) ** 4
        w2 = 0.0
        if len(ds) > 1:
            d2, n2 = ds[1]
            w2 = 1 / max(d2, 0.004) ** 4 if d2 < d1 * 1.8 + 0.01 else 0.0
        grupos[n1].add([v.index], w1 / (w1 + w2), "REPLACE")
        if w2 > 0:
            grupos[n2].add([v.index], w2 / (w1 + w2), "REPLACE")


# ------------------------------------------------------------------ o cigarro (low poly: prisma de 6 lados, 4 trechos)
bone_hr = arm_d.bones["hand_r"]
h0 = bone_hr.head_local; t0 = bone_hr.tail_local
dedos = (t0 - h0).normalized()
frente = FRENTE_R  # atravessa os dedos, saindo pelo lado do indicador
dedos = DEDOS_R
lateral = dedos.cross(frente).normalized()
pega = PEGA_R  # entre o indicador e o médio
R = 0.0055   # raio (um pouco mais grosso que o real, para ler no PS2)
TRECHOS = [  # (comprimento, cor)
    (0.026, "C98A4B"),   # filtro
    (0.058, "EEEDE6"),   # papel
    (0.005, "6A6A6A"),   # cinza
    (0.007, "FF6A1C"),   # brasa (maior, para ler no PS2)
]
COMP = sum(c for c, _ in TRECHOS)
base_cig = pega - frente * 0.016  # o filtro do lado da palma, a brasa para fora  # o filtro sai um pouco para trás da mão
cig_me = bpy.data.meshes.new("cigarro")
bm = bmesh.new()
mats = []
anel_ant = None
pos = 0.0
LADOS = 6
for k, (comp, cor) in enumerate(TRECHOS):
    mats.append(mat_cor(f"cigarro_{k}", srgb(cor)))
    aneis = []
    for d in (pos, pos + comp):
        c = base_cig + frente * d
        anel = [bm.verts.new(c + (dedos * math.cos(2 * math.pi * i / LADOS) + lateral * math.sin(2 * math.pi * i / LADOS)) * R)
                for i in range(LADOS)]
        aneis.append(anel)
    a0, a1 = aneis
    for i in range(LADOS):
        f = bm.faces.new((a0[i], a0[(i + 1) % LADOS], a1[(i + 1) % LADOS], a1[i]))
        f.material_index = k
    if k == 0:
        f = bm.faces.new(list(reversed(a0))); f.material_index = k
    if k == len(TRECHOS) - 1:
        f = bm.faces.new(a1); f.material_index = k
    pos += comp
bmesh.ops.triangulate(bm, faces=bm.faces[:])
bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
bm.to_mesh(cig_me); bm.free()
cig = bpy.data.objects.new("cigarro", cig_me)
sc.collection.objects.link(cig)
for m in mats:
    cig_me.materials.append(m)
cig.parent = arm
mod = cig.modifiers.new("esqueleto", "ARMATURE"); mod.object = arm
cig.vertex_groups.new(name="hand_r").add(list(range(len(cig_me.vertices))), 1.0, "REPLACE")
PONTA_CIG = base_cig + frente * COMP  # a brasa, na pose de repouso
print("cigarro: triângulos", len(cig_me.polygons))

# ------------------------------------------------------------------ a brasa: um osso na ponta do cigarro, filho da mão
# direita, sem vértice. A fumaça é feita pelas partículas da engine (transparentes, sobem e somem), soltas pelo Lua
# na posição desse osso (ps2.osso_ponto).
FUM_NOMES = []
bpy.context.view_layer.objects.active = arm
for o in sc.objects:
    o.select_set(o == arm)
bpy.ops.object.mode_set(mode="EDIT")
b = arm_d.edit_bones.new("brasa")
b.head = PONTA_CIG
b.tail = PONTA_CIG + (PONTA_CIG - PEGA_R).normalized() * 0.02
b.parent = arm_d.edit_bones["hand_r"]
b.use_deform = True
bpy.ops.object.mode_set(mode="OBJECT")

# ------------------------------------------------------------------ a pose
pbs = arm.pose.bones
ORDEM = ["hips", "spine", "neck", "head", "upperarm_l", "lowerarm_l", "hand_l", "upperarm_r", "lowerarm_r", "hand_r",
         "thigh_l", "calf_l", "foot_l", "thigh_r", "calf_r", "foot_r"]
X, Y, Z = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))


def zerar():
    for pb in pbs:
        pb.rotation_mode = "QUATERNION"
        pb.rotation_quaternion = (1, 0, 0, 0)
        pb.location = (0, 0, 0)
        pb.scale = (1, 1, 1)
    bpy.context.view_layer.update()


def girar(nome, eixo, graus, centro=None):
    """Gira o osso em torno de um eixo do mundo, pela junta dele (os filhos vão juntos)."""
    pb = pbs[nome]
    M = pb.matrix.copy()
    c = M.translation if centro is None else centro
    R = Matrix.Rotation(math.radians(graus), 4, eixo)
    pb.matrix = Matrix.Translation(c) @ R @ Matrix.Translation(-c) @ M
    bpy.context.view_layer.update()


def mover(nome, d):
    pb = pbs[nome]
    M = pb.matrix.copy()
    M.translation += d
    pb.matrix = M
    bpy.context.view_layer.update()


def eixo_do_osso(nome):
    """O eixo para dobrar cotovelo e pulso para a frente: perpendicular ao osso e ao -Y."""
    pb = pbs[nome]
    d = (pb.tail - pb.head).normalized()
    e = Vector((0, -1, 0)).cross(d)
    return e.normalized() if e.length > 1e-4 else X


def pose_base(t_resp=0.0):
    """Os braços descem do A-pose para o lado do corpo; o corpo fica meio curvado (o jeito do desenho)."""
    girar("hips", Z, 0)
    girar("spine", X, 9 + t_resp)          # costas curvadas para a frente
    girar("neck", X, 4)
    girar("head", X, 6)                    # cabeça um pouco baixa
    # ombro caído: braços colados ao corpo
    girar("upperarm_l", Y, 26)
    girar("upperarm_r", Y, -26)


def ponta_cig():
    pb = pbs["hand_r"]; b = arm_d.bones["hand_r"]
    D = pb.matrix @ b.matrix_local.inverted()
    return D @ PONTA_CIG


def chave(quadro, nomes=None):
    for nome in (nomes or ORDEM):
        pb = pbs[nome]
        pb.keyframe_insert("rotation_quaternion", frame=quadro)
        pb.keyframe_insert("location", frame=quadro)
        pb.keyframe_insert("scale", frame=quadro)


def fumaca_clipe(nq, ondas, deriva_y, alto=1.0):
    """2ª passada do clipe: o corpo já tem as chaves; cada osso da fita vai para onde a brasa estava `atraso` quadros
    antes (o fio de cima fica para trás quando ele anda), mais a subida e uma onda que corre para cima e torce a fita.
    `ondas` = quantas voltas da onda no clipe (inteiro: o laço fecha)."""
    brasa = []
    for q in range(nq):
        sc.frame_set(q + 1)
        brasa.append(ponta_cig())
    for q in range(nq + 1):
        sc.frame_set(q + 1)
        fase = 2 * math.pi * ondas * (q % nq) / nq
        for f in range(NFITAS):
            for i in range(NOSF):
                u = i / (NOSF - 1)
                atraso = int(round(u * 9))                       # o alto da fita é a fumaça que saiu antes
                base = brasa[(q - atraso) % nq]
                amp = 0.003 + 0.055 * u ** 1.7                   # liso perto da brasa, ondulado em cima
                fi = fase * (1 if f == 0 else -1) - u * 7.5 + f * 2.1
                desvio = Vector((amp * math.sin(fi), amp * 0.8 * math.cos(fi * 0.9 + 1.0) + deriva_y * u ** 1.2, 0))
                pos = base + Vector((0, 0, HF * u * alto)) + desvio * (0.6 + 0.4 * alto)
                torce = Matrix.Rotation(f * 1.3 + 0.9 * u + 2.6 * u * math.sin(fi * 0.7), 4, Z)  # gira sempre: nunca de lado
                larg = 1.0 + 0.5 * u * math.sin(fi * 1.3 + f)      # a fita abre e fecha
                curva = Matrix.Rotation(0.5 * u * math.cos(fi), 4, X)
                nome = f"fumaca{f + 1}_{i}"
                b = arm_d.bones[nome]
                pbs[nome].matrix = (Matrix.Translation(pos) @ torce @ curva @ Matrix.Diagonal((larg, 1, 1, 1))
                                    @ Matrix.Translation(-b.head_local) @ b.matrix_local)
        bpy.context.view_layer.update()
        chave(q + 1, FUM_NOMES)


def nova_acao(nome):
    act = bpy.data.actions.new(nome)
    act.use_fake_user = True
    arm.animation_data_create()
    arm.animation_data.action = act
    return act


# ------------------------------------------------------------------ os clipes, por parâmetros (ângulos em graus)
# Convenções (conferidas nas prévias): coxa > 0 = para a frente; canela > 0 = joelho dobra; pé > 0 = ponta para baixo;
# braço > 0 = para trás; cotovelo > 0 = dobra para a frente. Cada clipe é uma função t (0..1) -> parâmetros.
def pose(pr):
    g = pr.get
    zerar()
    mover("hips", Vector((g("hx", 0), 0, g("hz", 0))))
    girar("hips", Z, g("guinada", 0))
    girar("hips", Y, g("rolagem", 0))
    girar("hips", X, g("bacia", 0))
    girar("spine", X, 5 + g("tronco", 0))        # o jeito do desenho: as costas um pouco curvadas
    girar("neck", X, 2)
    girar("head", X, 3 + g("cabeca", 0))
    girar("upperarm_l", Y, 26)                   # os braços descem do A-pose para o lado do corpo
    girar("upperarm_r", Y, -26)
    girar("spine", Z, g("tronco_giro", 0))
    girar("head", Z, g("cabeca_giro", 0))
    for l in "lr":
        girar(f"thigh_{l}", X, -g(f"coxa_{l}", 0))
        if g(f"coxa_{l}_y", 0):
            girar(f"thigh_{l}", Y, g(f"coxa_{l}_y", 0))
        girar(f"calf_{l}", X, g(f"canela_{l}", 0))
        girar(f"foot_{l}", X, g(f"pe_{l}", 0.85 * (g(f"coxa_{l}", 0) - g(f"canela_{l}", 0))))
    girar("upperarm_l", X, g("braco_l", 0))
    girar("lowerarm_l", eixo_do_osso("lowerarm_l"), -g("cotovelo_l", 10))
    girar("hand_l", eixo_do_osso("hand_l"), -8)
    girar("upperarm_r", X, g("braco_r", -6))
    girar("lowerarm_r", eixo_do_osso("lowerarm_r"), -g("cotovelo_r", 70))
    girar("hand_r", eixo_do_osso("hand_r"), 14)
    girar("hand_r", Z, 12)


def p_andar(t):
    """Andar devagar e firme: 2 passos de 0,55 m (a engine toca 1 volta a cada 1,1 m)."""
    w = 2 * math.pi * t
    pr = {"hz": -0.010 + 0.010 * math.cos(2 * w), "hx": 0.004 * math.sin(w), "guinada": 3 * math.sin(w),
          "rolagem": 1.2 * math.cos(w), "tronco_giro": -3.5 * math.sin(w), "cabeca_giro": 2 * math.sin(w),
          "braco_l": 14 * math.sin(w), "cotovelo_l": 10 + 10 * max(0.0, -math.sin(w)),
          "braco_r": -6 + 4 * math.sin(w + math.pi), "cotovelo_r": 68 + 3 * math.sin(w + math.pi)}
    for l, f in (("l", 0.0), ("r", math.pi)):
        s, c = math.sin(w + f), math.cos(w + f)
        coxa = 19 * s
        canela = 4 + 38 * max(0.0, c) ** 1.5 + 6 * max(0.0, -s) * max(0.0, -c)
        pr[f"coxa_{l}"], pr[f"canela_{l}"] = coxa, canela
        pr[f"pe_{l}"] = 0.85 * (coxa - canela) - 10 * max(0.0, s) ** 3 + 15 * max(0.0, -s) * max(0.0, c)
    return pr


def p_corrida(t):
    """Correr: tronco para a frente, fase de voo, joelho de trás encolhe, braço esquerdo bombeando."""
    w = 2 * math.pi * t
    pr = {"hz": -0.035 + 0.03 * (0.5 + 0.5 * math.cos(2 * w)), "guinada": 6 * math.sin(w), "rolagem": 2 * math.cos(w),
          "bacia": 4, "tronco": 10, "cabeca": -9, "tronco_giro": -9 * math.sin(w), "cabeca_giro": 4 * math.sin(w),
          "braco_l": 36 * math.sin(w), "cotovelo_l": 82 + 12 * math.sin(w),
          "braco_r": -10 + 24 * math.sin(w + math.pi), "cotovelo_r": 98 + 8 * math.sin(w + math.pi)}
    for l, f in (("l", 0.0), ("r", math.pi)):
        s, c = math.sin(w + f), math.cos(w + f)
        coxa = 12 + 40 * s
        canela = 14 + 82 * max(0.0, c) ** 1.2 + 10 * max(0.0, s)
        pr[f"coxa_{l}"], pr[f"canela_{l}"] = coxa, canela
        pr[f"pe_{l}"] = 0.7 * (coxa - canela) + 22 * max(0.0, -s) * max(0.0, c)
    return pr


def p_parado(t):
    """Parado (4 s): respira, e no meio leva o cigarro à boca, traga e baixa a mão."""
    w = 2 * math.pi * t
    # o gesto: 0,30-0,42 sobe, 0,42-0,58 traga, 0,58-0,72 desce (curva suave)
    def suave(a, b):
        u = min(1.0, max(0.0, (t - a) / (b - a)))
        return u * u * (3 - 2 * u)
    g = suave(0.30, 0.42) - suave(0.58, 0.72)
    return {"hx": 0.006 * math.sin(w), "hz": -0.012, "rolagem": 2.5, "coxa_l_y": 2, "coxa_r": 4, "canela_r": 9,
            "tronco": 1.6 * math.sin(4 * w) + 1.5 * g, "cabeca": 4 * g, "cabeca_giro": 3 * math.sin(w) * (1 - g),
            "braco_l": 2, "cotovelo_l": 10,
            "braco_r": -6 + MAO_BOCA[0] * g, "cotovelo_r": 70 + 2 * math.sin(4 * w) + MAO_BOCA[1] * g}


MAO_BOCA = (-32, 72)   # quanto o braço sobe (para a frente) e o cotovelo fecha até a mão chegar à boca


def chaves_suaves(keys):
    """Uma função t -> parâmetros que passa pelas chaves (t, dict), com curva suave entre elas."""
    nomes = set().union(*[k[1].keys() for k in keys])

    def f(t):
        for (t0, a), (t1, b) in zip(keys, keys[1:]):
            if t <= t1:
                u = (t - t0) / (t1 - t0) if t1 > t0 else 1.0
                u = u * u * (3 - 2 * u)
                return {n: a.get(n, b.get(n, 0)) * (1 - u) + b.get(n, a.get(n, 0)) * u for n in nomes}
        return dict(keys[-1][1])
    return f


def completa(pr):
    """Põe o pé plano onde a chave não disse o pé."""
    for l in "lr":
        pr.setdefault(f"pe_{l}", 0.85 * (pr.get(f"coxa_{l}", 0) - pr.get(f"canela_{l}", 0)))
    return pr


# parar de correr: o passo de freio (a perna da frente trava, o tronco joga para trás, os braços vão à frente),
# a perna de trás vem para junto e ele assenta no parado
p_parar = chaves_suaves([
    (0.00, completa(p_corrida(0.25))),
    (0.30, completa({"hz": -0.065, "tronco": -6, "bacia": -3, "cabeca": 2, "coxa_l": 34, "canela_l": 8, "coxa_r": -22,
                     "canela_r": 48, "braco_l": -28, "cotovelo_l": 45, "braco_r": -16, "cotovelo_r": 86})),
    (0.62, completa({"hz": -0.03, "tronco": 4, "coxa_l": 8, "canela_l": 10, "coxa_r": 12, "canela_r": 22,
                     "braco_l": 6, "cotovelo_l": 22, "braco_r": -8, "cotovelo_r": 74})),
    (1.00, completa(p_parado(0.0))),
])

# pular: agachado na saída e estica (o impulso), encolhe os joelhos no alto, estica as pernas para aterrissar
p_pular = chaves_suaves([
    (0.00, completa({"hz": -0.15, "tronco": 30, "cabeca": -14, "coxa_l": 56, "canela_l": 96, "coxa_r": 52, "canela_r": 92,
                     "braco_l": 38, "cotovelo_l": 25, "braco_r": 12, "cotovelo_r": 82})),
    (0.17, {"hz": 0.0, "tronco": 2, "cabeca": -4, "coxa_l": 10, "canela_l": 6, "coxa_r": -6, "canela_r": 10,
            "pe_l": 30, "pe_r": 35, "braco_l": -50, "cotovelo_l": 35, "braco_r": -25, "cotovelo_r": 92}),
    (0.45, completa({"hz": 0.02, "tronco": 9, "cabeca": -3, "coxa_l": 62, "canela_l": 88, "coxa_r": 48, "canela_r": 80,
                     "braco_l": -28, "cotovelo_l": 45, "braco_r": -16, "cotovelo_r": 92})),
    (0.80, {"hz": 0.0, "tronco": 6, "coxa_l": 26, "canela_l": 30, "coxa_r": 20, "canela_r": 28, "pe_l": 12, "pe_r": 12,
            "braco_l": -10, "cotovelo_l": 30, "braco_r": -10, "cotovelo_r": 84}),
    (1.00, {"hz": -0.01, "tronco": 7, "coxa_l": 22, "canela_l": 26, "coxa_r": 18, "canela_r": 24, "pe_l": 0, "pe_r": 0,
            "braco_l": -8, "cotovelo_l": 26, "braco_r": -8, "cotovelo_r": 80}),
])

CLIPES = [  # nome, quadros, função, laço, voltas da fumaça, deriva (+Y = para trás), altura da fumaça (1 = 36 cm)
    ("andar", 30, p_andar, True, 1, 0.06, 0.8),
    ("corrida", 20, p_corrida, True, 1, 0.22, 0.35),   # correndo: o fio curto, arrastado para trás, longe do rosto
    ("parar", 20, p_parar, False, 1, 0.10, 0.5),
    ("pular", 24, p_pular, False, 1, 0.12, 0.45),
    ("parado", 120, p_parado, True, 2, -0.12, 0.9),     # parado: o fio sobe à frente do rosto
]
acoes = []
for nome, nq, fn, laco, ondas, deriva, alto in CLIPES:
    act = nova_acao(nome)
    for q in range(nq + 1):
        t = (q % nq) / nq if laco else q / nq
        pose(fn(t))
        chave(q + 1)
    acoes.append(act)
    print("clipe", nome, nq, "quadros")

# o "andar" fica ativo (o primeiro na lista); os dois clipes vão para o .glb como animações separadas
for act in acoes:
    tr = arm.animation_data.nla_tracks.new()
    tr.name = act.name
    st = tr.strips.new(act.name, 1, act)
    st.name = act.name
arm.animation_data.action = None
sc.frame_start, sc.frame_end = 1, 61

tris = sum(len(o.data.polygons) for o in sc.objects if o.type == "MESH")
print("triângulos no total:", tris, "ossos:", len(arm_d.bones))
bpy.ops.export_scene.gltf(filepath=DST, export_format="GLB", export_animations=True, export_animation_mode="NLA_TRACKS",
                          export_force_sampling=True, export_frame_step=1, export_skins=True, export_all_influences=False,
                          export_def_bones=False, export_extras=True, export_yup=True, export_apply=False)
bpy.ops.wm.save_as_mainfile(filepath=DST.replace(".glb", ".blend"))
print("[MONTAR OK]", DST)
