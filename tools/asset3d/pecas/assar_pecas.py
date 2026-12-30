# blender -b <personagem.blend> --factory-startup --python assar_pecas.py -- <alta_cor.glb> <saida.glb> [lado=512] [cabeca=2.0]
# A cor das peças da roupa (05/11/2026): o montar_personagem.py faz cada peça com uma cor chapada; aqui todas as peças
# e a cabeça ganham UMA UV em comum (as peças por Smart UV, a cabeça com a UV dela, "cabeca" vezes mais densa) e a
# textura final é assada:
#   - nas peças, a cor da malha alta do Pixal3D (a cor nos vértices, que veio das vistas: as dobras, a luz, o tom),
#     "selected to active", com a malha alta na mesma escala da montagem (1,70 m, pés no chão, centro);
#   - na cabeça, a textura que ela já tinha (a projeção do rosto), da UV antiga para a nova.
# As peças continuam objetos separados (regra 14); só passam a usar o mesmo material com a textura. Sai <saida>.glb
# (os mesmos clipes), <saida>.blend e <saida>_tex<lado>.png / _tex256.png (a do PS2: 256, o conversor reduz a 8 bits).
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Matrix

a = sys.argv[sys.argv.index("--") + 1:]
ALTA_P, DST = a[0], a[1]
LADO = int(a[2]) if len(a) > 2 else 512
K_CAB = float(a[3]) if len(a) > 3 else 2.0
ALT = 1.70
PECAS = ["calca", "sapatos", "camisa", "paleto", "lapelas", "mangas", "pescoco"]  # as mãos com dedos não coincidem com as da alta: ficam com a cor da pele
sc = bpy.context.scene
arm = [o for o in sc.objects if o.type == "ARMATURE"][0]
arm.data.pose_position = "REST"   # as peças na pose de montagem (a mesma da malha alta)
for o in sc.objects:
    o.select_set(False)

# ------------------------------------------------------------------ a malha alta, normalizada como no montar_personagem
antes = set(sc.objects)
bpy.ops.import_scene.gltf(filepath=ALTA_P)
novos = [o for o in sc.objects if o not in antes]
alta = max([o for o in novos if o.type == "MESH"], key=lambda o: len(o.data.vertices))
mw = np.array(alta.matrix_world)
v = np.zeros(len(alta.data.vertices) * 3, np.float32)
alta.data.vertices.foreach_get("co", v)
v = v.reshape(-1, 3)
v = (mw[:3, :3] @ v.T).T + mw[:3, 3]
lo, hi = v.min(0), v.max(0)
v = (v - np.array([(lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, lo[2]])) * (ALT / (hi[2] - lo[2]))
alta.parent = None
alta.matrix_world = Matrix.Identity(4)
alta.data.vertices.foreach_set("co", v.astype(np.float32).ravel())
alta.data.update()
for o in novos:
    if o is not alta:
        bpy.data.objects.remove(o, do_unlink=True)
if not alta.data.color_attributes:
    sys.exit("ERRO: a malha alta não tem cor nos vértices (o PaintMesh do trellis2.py)")


def pintar_pelas_vistas(me, pts, vistas):
    """Repinta a cor da alta pelas 4 vistas (frente, esquerda, costas, direita; a figura em fundo branco): cada vértice
    recebe a cor da vista que o enxerga de frente (peso = cosseno^2, só se não está escondido: o z-buffer daquela vista).
    A cor do Pixal3D é desbotada; a das vistas é a do desenho. Nas laterais os braços ficam de fora (a pose deles nas
    vistas de lado não bate com a malha). O que nenhuma vista vê fica com a cor do Pixal3D."""
    # as normais pelas faces (as do arquivo ficam no referencial antigo, antes da rotação do glTF)
    tri = np.zeros(len(me.loop_triangles) * 3, np.int32) if me.loop_triangles else None
    if tri is None:
        me.calc_loop_triangles()
        tri = np.zeros(len(me.loop_triangles) * 3, np.int32)
    me.loop_triangles.foreach_get("vertices", tri)
    tri = tri.reshape(-1, 3)
    fn = np.cross(pts[tri[:, 1]] - pts[tri[:, 0]], pts[tri[:, 2]] - pts[tri[:, 0]])
    nrm = np.zeros_like(pts)
    for k in range(3):
        np.add.at(nrm, tri[:, k], fn)
    nrm /= np.maximum(np.linalg.norm(nrm, axis=1, keepdims=True), 1e-12)
    # o sentido das faces da malha do Pixal3D não é coerente: vale o |cosseno| (o z-buffer já diz quem está na frente)
    # (imagem, eixo horizontal da imagem, eixo da profundidade, sentido para a câmera)
    cams = [(vistas[0], np.array([1, 0, 0]), np.array([0, 1, 0]), np.array([0, -1, 0])),    # frente: a câmera em -Y
            (vistas[1], np.array([0, 1, 0]), np.array([-1, 0, 0]), np.array([1, 0, 0])),    # esquerda: em +X
            (vistas[2], np.array([-1, 0, 0]), np.array([0, -1, 0]), np.array([0, 1, 0])),   # costas: em +Y
            (vistas[3], np.array([0, -1, 0]), np.array([1, 0, 0]), np.array([-1, 0, 0]))]   # direita: em -X
    if os.environ.get("DEPURAR"):
        np.save(os.environ["DEPURAR"], np.concatenate([pts, nrm], 1))
    soma = np.zeros((len(pts), 3))
    peso = np.zeros(len(pts))
    for i, (p, ux, dz, olho) in enumerate(cams):
        bi = bpy.data.images.load(p)             # os pixels vêm no espaço da imagem (sRGB), de baixo para cima
        W, H = bi.size
        im = np.array(bi.pixels[:], np.float32).reshape(H, W, 4)[::-1, :, :3].copy()
        bpy.data.images.remove(bi)
        fig = im.min(2) < 0.94
        # a borda da figura tem o contorno preto do desenho: amostra só a 4 px para dentro
        nucleo = fig.copy()
        for _ in range(4):
            nucleo[1:] &= nucleo[:-1].copy(); nucleo[:-1] &= nucleo[1:].copy()
            nucleo[:, 1:] &= nucleo[:, :-1].copy(); nucleo[:, :-1] &= nucleo[:, 1:].copy()
        rows = np.where(fig.any(1))[0]
        r0, r1 = rows.min(), rows.max()
        s = (r1 - r0) / ALT                      # pixels por metro (a altura da figura)
        u_m = pts @ ux
        # o centro horizontal: pelas pernas (z 15% a 45%), onde a pose das vistas e a da malha batem
        banda = (pts[:, 2] > 0.15 * ALT) & (pts[:, 2] < 0.45 * ALT)
        rb = np.arange(int(r1 - 0.45 * ALT * s), int(r1 - 0.15 * ALT * s))
        cols = np.where(fig[rb].any(0))[0]
        c_img = (np.percentile(cols, 3) + np.percentile(cols, 97)) / 2   # percentis: a malha tem pontas soltas
        c_m = (np.percentile(u_m[banda], 3) + np.percentile(u_m[banda], 97)) / 2
        col = np.round(c_img + (u_m - c_m) * s).astype(int)
        row = np.round(r1 - pts[:, 2] * s).astype(int)
        ok = (col >= 0) & (col < W) & (row >= 0) & (row < H)
        col, row = col.clip(0, W - 1), row.clip(0, H - 1)
        prof = pts @ dz
        zb = np.full(H * W, np.inf, np.float32)
        np.minimum.at(zb, row * W + col, prof.astype(np.float32))
        zb = zb.reshape(H, W)
        pad = np.pad(zb, 3, constant_values=np.inf)
        zmin = np.min([pad[3 + dy:3 + dy + H, 3 + dx:3 + dx + W] for dy in range(-3, 4) for dx in range(-3, 4)], axis=0)
        vis = prof <= zmin[row, col] + 0.02
        w = np.abs(nrm @ olho) ** 2 * vis * ok * nucleo[row, col]
        print(f"  vista {i}: dentro {ok.mean():.2f} | silhueta {fig[row, col][ok].mean():.2f} | visível {vis.mean():.2f} | "
              f"de frente {(np.abs(nrm @ olho) > 0.5).mean():.2f} | peso>0 {(w > 0).mean():.2f}")
        if i in (1, 3):
            w = w * (np.abs(pts[:, 0]) < 0.12 * ALT)
        soma += w[:, None] * im[row, col]
        peso += w
    tem = peso > 0.05
    print("pintados pelas vistas:", round(float(tem.mean()) * 100, 1), "% dos vértices")
    # o resto (a camada de dentro, as bordas, o que nenhuma vista vê) recebe a cor do vértice pintado mais perto
    from mathutils.kdtree import KDTree
    kd = KDTree(int(tem.sum()))
    ids = np.where(tem)[0]
    for j, k in enumerate(ids):
        kd.insert(pts[k], j)
    kd.balance()
    cor_v = np.zeros((len(pts), 3))
    cor_v[tem] = soma[tem] / peso[tem, None]
    for k in np.where(~tem)[0]:
        cor_v[k] = cor_v[ids[kd.find(pts[k])[1]]]
    soma, peso, tem = cor_v, np.ones(len(pts)), np.ones(len(pts), bool)
    attr = me.color_attributes[0]
    nl = len(me.loops)
    vi = np.zeros(nl, np.int32)
    me.loops.foreach_get("vertex_index", vi)
    dom_vert = attr.domain == "POINT"
    n_el = len(me.vertices) if dom_vert else nl
    cor = np.zeros(n_el * 4, np.float32)
    attr.data.foreach_get("color_srgb", cor)
    cor = cor.reshape(-1, 4)
    idx = np.arange(len(me.vertices)) if dom_vert else vi
    nova = np.where(tem[idx, None], soma[idx] / np.maximum(peso[idx], 1e-6)[:, None], cor[:, :3])
    cor[:, :3] = nova
    attr.data.foreach_set("color_srgb", cor.ravel())
    me.update()
    return soma


VISTAS = os.environ.get("VISTAS")   # "frente.png;esquerda.png;costas.png;direita.png" (fundo branco)
cor_alta = None
if VISTAS:
    cor_alta = pintar_pelas_vistas(alta.data, v, VISTAS.split(";"))
    # as mãos (com dedos, não coincidem com as da alta) ficam com a cor chapada: a mediana das mãos pintadas da alta
    maos_alta = np.abs(v[:, 0]) > 0.26 * ALT
    if "maos" in sc.objects and maos_alta.sum() > 50:
        pele = np.median(cor_alta[maos_alta], 0)
        for mm in sc.objects["maos"].data.materials:
            bsdf = [n for n in mm.node_tree.nodes if n.type == "BSDF_PRINCIPLED"][0]
            bsdf.inputs["Base Color"].default_value = (*pele, 1)   # o conversor lê a cor como sRGB (o srgb() do montar)
        print("pele das mãos:", (pele * 255).astype(int).tolist())
m = bpy.data.materials.new("alta_emite")
m.use_nodes = True
nt = m.node_tree
for n in list(nt.nodes):
    if n.type != "OUTPUT_MATERIAL":
        nt.nodes.remove(n)
saida_n = [n for n in nt.nodes if n.type == "OUTPUT_MATERIAL"][0]
vc = nt.nodes.new("ShaderNodeVertexColor")
vc.layer_name = alta.data.color_attributes[0].name
em = nt.nodes.new("ShaderNodeEmission")
nt.links.new(vc.outputs[0], em.inputs[0])
nt.links.new(em.outputs[0], saida_n.inputs[0])
alta.data.materials.clear()
alta.data.materials.append(m)
print("alta:", len(alta.data.polygons), "faces; altura", round(float(v[:, 2].max()), 3))

# ------------------------------------------------------------------ a UV comum
cab = sc.objects["cabeca"]
pecas = [sc.objects[n] for n in PECAS]
cab.data.uv_layers[0].name = "antiga"
cab.data.uv_layers.active = cab.data.uv_layers.new(name="final")   # começa como cópia da antiga
for o in pecas:
    for uv in list(o.data.uv_layers):
        o.data.uv_layers.remove(uv)
    o.data.uv_layers.active = o.data.uv_layers.new(name="final")
sc.tool_settings.use_uv_select_sync = True


def editar(objs, fn):
    for o in sc.objects:
        o.select_set(o in objs)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    fn()
    bpy.ops.object.mode_set(mode="OBJECT")


editar(pecas, lambda: bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.0, scale_to_bounds=False))
editar(pecas + [cab], lambda: bpy.ops.uv.average_islands_scale())
uvc = cab.data.uv_layers["final"].data
q = np.zeros(len(uvc) * 2, np.float32)
uvc.foreach_get("uv", q)
q = q.reshape(-1, 2)
q = (q - q.mean(0)) * K_CAB + q.mean(0)   # o rosto com mais pixels
uvc.foreach_set("uv", q.ravel())
editar(pecas + [cab], lambda: bpy.ops.uv.pack_islands(rotate=True, margin=0.006))

# ------------------------------------------------------------------ o assado
img = bpy.data.images.new("fumante_tex", LADO, LADO)
img.generated_color = (1, 0, 1, 1)   # magenta: marca o texel que o raio do assado não achou (preenchido depois)
sc.render.engine = "CYCLES"
sc.cycles.device = "CPU"
sc.cycles.samples = 4
bk = sc.render.bake
bk.margin = 4
bk.use_clear = False

# 1) a cabeça: a textura antiga (pela UV antiga) emitida e gravada na nova
mc = cab.data.materials[0]
nt = mc.node_tree
tx_old = [n for n in nt.nodes if n.type == "TEX_IMAGE"][0]
uvn = nt.nodes.new("ShaderNodeUVMap")
uvn.uv_map = "antiga"
nt.links.new(uvn.outputs[0], tx_old.inputs[0])
em = nt.nodes.new("ShaderNodeEmission")
nt.links.new(tx_old.outputs[0], em.inputs[0])
out_c = [n for n in nt.nodes if n.type == "OUTPUT_MATERIAL"][0]
bsdf_link = [l for l in nt.links if l.to_node == out_c]
nt.links.new(em.outputs[0], out_c.inputs[0])
alvo = nt.nodes.new("ShaderNodeTexImage")
alvo.image = img
nt.nodes.active = alvo
for o in sc.objects:
    o.select_set(o is cab)
bpy.context.view_layer.objects.active = cab
bk.use_selected_to_active = False
bpy.ops.object.bake(type="EMIT")
print("cabeça assada")

# 2) as peças: a cor da alta, de fora para dentro
mp = bpy.data.materials.new("alvo_pecas")
mp.use_nodes = True
tn = mp.node_tree.nodes.new("ShaderNodeTexImage")
tn.image = img
mp.node_tree.nodes.active = tn
bk.use_clear = False
bk.use_selected_to_active = True
bk.cage_extrusion = 0.03
bk.max_ray_distance = 0.08
for o in pecas:
    o.data.materials.clear()
    o.data.materials.append(mp)
    for x in sc.objects:
        x.select_set(x is o or x is alta)
    bpy.context.view_layer.objects.active = o
    # o punho é mais largo que o pulso da alta: nas mangas o raio vai mais longe (senão o punho sai preto)
    bk.cage_extrusion, bk.max_ray_distance = (0.06, 0.2) if o.name == "mangas" else (0.03, 0.08)
    bpy.ops.object.bake(type="EMIT")
    print("peça assada:", o.name)

# ------------------------------------------------------------------ o que o raio não achou (o punho, mais largo que o
# pulso da alta): a cor do vértice da alta mais perto do ponto 3D daquele texel (rasterizando a UV de cada peça)
from mathutils.kdtree import KDTree
if cor_alta is None:
    _c = np.zeros(len(alta.data.color_attributes[0].data) * 4, np.float32)
    alta.data.color_attributes[0].data.foreach_get("color_srgb", _c)
    _c = _c.reshape(-1, 4)[:, :3]
    if alta.data.color_attributes[0].domain != "POINT":
        _vi = np.zeros(len(alta.data.loops), np.int32); alta.data.loops.foreach_get("vertex_index", _vi)
        cor_alta = np.zeros((len(v), 3)); cor_alta[_vi] = _c
    else:
        cor_alta = _c
kd = KDTree(len(v))
for k in range(len(v)):
    kd.insert(v[k], k)
kd.balance()
P = np.array(img.pixels[:], np.float32).reshape(LADO, LADO, 4)
# o magenta puro e o misturado nas bordas (a margem do assado mistura): vermelho e azul bem acima do verde
falta = (P[..., 0] - P[..., 1] > 0.08) & (P[..., 2] - P[..., 1] > 0.08)   # pele e terno nunca têm o azul acima do verde
n_fix = 0
for o in pecas + [cab]:   # a cabeça também (as bordas das ilhas dela)
    me = o.data
    me.calc_loop_triangles()
    uvd = me.uv_layers["final"].data
    mw = o.matrix_world
    for t in me.loop_triangles:
        uv = np.array([uvd[l].uv[:] for l in t.loops]) * LADO - 0.5
        xyz = np.array([(mw @ me.vertices[i].co)[:] for i in t.vertices])
        x0, y0 = np.floor(uv.min(0)).astype(int).clip(0, LADO - 1)
        x1, y1 = np.ceil(uv.max(0)).astype(int).clip(0, LADO - 1)
        xs, ys = np.meshgrid(np.arange(x0, x1 + 1), np.arange(y0, y1 + 1))
        pp = np.stack([xs.ravel(), ys.ravel()], 1).astype(np.float64)
        a_, b_, c_ = uv
        d = (b_[1] - c_[1]) * (a_[0] - c_[0]) + (c_[0] - b_[0]) * (a_[1] - c_[1])
        if abs(d) < 1e-12:
            continue
        l1 = ((b_[1] - c_[1]) * (pp[:, 0] - c_[0]) + (c_[0] - b_[0]) * (pp[:, 1] - c_[1])) / d
        l2 = ((c_[1] - a_[1]) * (pp[:, 0] - c_[0]) + (a_[0] - c_[0]) * (pp[:, 1] - c_[1])) / d
        l3 = 1 - l1 - l2
        dentro = (l1 >= -0.3) & (l2 >= -0.3) & (l3 >= -0.3)   # as bordas das ilhas também (a costura)
        for (px, py), b1, b2, b3 in zip(pp[dentro].astype(int), l1[dentro], l2[dentro], l3[dentro]):
            if falta[py, px]:
                q = xyz[0] * b1 + xyz[1] * b2 + xyz[2] * b3
                P[py, px, :3] = cor_alta[kd.find(q)[1]]
                falta[py, px] = False
                n_fix += 1
# o magenta que sobrou (fora das ilhas): cresce a cor das ilhas por cima (a redução para 256 não puxa o magenta)
for _ in range(12):
    if not falta.any():
        break
    viz = np.zeros_like(P[..., :3]); cnt = np.zeros(falta.shape)
    for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
        ok_ = np.roll(~falta, (dy, dx), (0, 1))
        viz += np.roll(P[..., :3], (dy, dx), (0, 1)) * ok_[..., None]; cnt += ok_
    novo = falta & (cnt > 0)
    P[novo, :3] = viz[novo] / cnt[novo, None]
    falta &= ~novo
P[falta, :3] = 0
img.pixels[:] = P.ravel()
print("texels sem raio preenchidos:", n_fix)

base = os.path.splitext(DST)[0]
img.filepath_raw = f"{base}_tex{LADO}.png"
img.file_format = "PNG"
img.save()
img256 = img.copy()
img256.name = "fumante_tex256"
if LADO != 256:
    img256.scale(256, 256)
img256.filepath_raw = f"{base}_tex256.png"
img256.save()
img256.pack()

# ------------------------------------------------------------------ o material final (o da cabeça, com a textura nova)
for n in (uvn, em, alvo):
    nt.nodes.remove(n)
tx_old.image = img256
tx_old.interpolation = "Closest"
bs = [n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"][0]
nt.links.new(tx_old.outputs[0], bs.inputs["Base Color"])
nt.links.new(bs.outputs[0], out_c.inputs[0])
mc.name = "fumante_textura"
for o in pecas:
    o.data.materials.clear()
    o.data.materials.append(mc)
cab.data.uv_layers.remove(cab.data.uv_layers["antiga"])
bpy.data.objects.remove(alta, do_unlink=True)
bpy.data.materials.remove(mp)
arm.data.pose_position = "POSE"

tris = sum(len(o.data.polygons) for o in sc.objects if o.type == "MESH")
print("triângulos no total:", tris)
bpy.ops.export_scene.gltf(filepath=DST, export_format="GLB", export_animations=True, export_animation_mode="NLA_TRACKS",
                          export_force_sampling=True, export_frame_step=1, export_skins=True, export_all_influences=False,
                          export_def_bones=False, export_extras=True, export_yup=True, export_apply=False)
bpy.ops.wm.save_as_mainfile(filepath=base + ".blend")
print("[ASSAR PECAS OK]", DST)
