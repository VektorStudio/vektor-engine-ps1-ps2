"""Uma sessão de captura sintética (para os testes, sem o celular): um corpo conhecido, feito de elipsoides com cores e
listras, girando na frente de uma câmera de perspectiva de verdade (a do celular no tripé a 1,20 m, a 2,10 m da
pessoa). Sai a mesma pasta que o app grava: os quadros, as máscaras (.msk), os 32 pontos na imagem e em metros
(.skel32), os tempos, os clipes, as fotos do rosto com a grade de caneta e o manifesto.

O corpo verdadeiro (os raios de cada elipsoide) fica no relatorio_sintetico.json, para o teste medir o erro do ajuste.
"""
from __future__ import annotations

import json
import math
import os

import numpy as np

from . import esqueleto as E
from . import mascara as MK
from . import raster

LARGURA, ALTURA = 360, 640       # a imagem de análise do app, em retrato (9:16, como o vídeo)
FOCAL = 554.0                    # em pixels (uns 60° na vertical)
CAMERA_ALTURA = 1.20
CAMERA_DIST = 2.10


def esqueleto_sintetico(altura: float = 1.75, braco_graus: float = 40.0) -> np.ndarray:
    """Os 32 pontos em pose A (os braços a braco_graus do tronco), os pés no chão, de frente para +Z."""
    H = altura
    R = np.zeros((32, 3))
    R[0] = (0, 0.53 * H, 0)
    R[3] = (0, 0.82 * H, 0)
    R[1] = R[0] + (R[3] - R[0]) / 3
    R[2] = R[0] + (R[3] - R[0]) * 2 / 3
    a = math.radians(braco_graus)
    for s, (cl, om, co, pu, ma, de, po) in ((1, (4, 5, 6, 7, 8, 9, 10)), (-1, (11, 12, 13, 14, 15, 16, 17))):
        ombro = np.array((s * 0.11 * H, 0.815 * H, -0.01))
        d = np.array((s * math.sin(a), -math.cos(a), 0.0))
        R[om] = ombro
        R[cl] = (R[3] + ombro) / 2
        R[co] = ombro + 0.17 * H * d
        R[pu] = R[co] + 0.15 * H * d
        R[de] = R[pu] + 0.09 * d
        R[ma] = (R[pu] + R[de]) / 2
        R[po] = R[pu] + 0.05 * d + (0, 0, 0.03)
    for s, (qd, jo, to, pe) in ((1, (18, 19, 20, 21)), (-1, (22, 23, 24, 25))):
        R[qd] = (s * 0.052 * H, 0.52 * H, 0)
        R[jo] = (s * 0.054 * H, 0.285 * H, 0.01)
        R[to] = (s * 0.054 * H, 0.08, -0.01)
        R[pe] = (s * 0.057 * H, 0.02, 0.13)
    R[26] = (0, 0.91 * H, 0)
    R[27] = (0, 0.905 * H, 0.10)
    R[28] = (0.035, 0.925 * H, 0.08)
    R[29] = (0.075, 0.91 * H, 0)
    R[30] = (-0.035, 0.925 * H, 0.08)
    R[31] = (-0.075, 0.91 * H, 0)
    return R


# ------------------------------------------------------------------ o corpo verdadeiro (elipsoides)

def _elipsoide(centro, eixo_longo, semi: tuple[float, float, float], n_lat=10, n_lon=14):
    """Os vértices e as faces de um elipsoide com o semi-eixo semi[1] na direção eixo_longo (a frente é +Z)."""
    y = eixo_longo / (np.linalg.norm(eixo_longo) + 1e-12)
    ref = np.array([0.0, 0.0, 1.0]) if abs(y[2]) < 0.9 else np.array([0.0, 1.0, 0.0])
    z = ref - np.dot(ref, y) * y
    z /= np.linalg.norm(z)
    x = np.cross(y, z)
    vs = []
    for i in range(n_lat + 1):
        th = math.pi * i / n_lat
        for j in range(n_lon):
            ph = 2 * math.pi * j / n_lon
            p = (semi[0] * math.sin(th) * math.cos(ph)) * x + (semi[1] * -math.cos(th)) * y + (semi[2] * math.sin(th) * math.sin(ph)) * z
            vs.append(centro + p)
    fs = []
    for i in range(n_lat):
        for j in range(n_lon):
            a, b = i * n_lon + j, i * n_lon + (j + 1) % n_lon
            c, d = (i + 1) * n_lon + (j + 1) % n_lon, (i + 1) * n_lon + j
            fs.append((a, d, c))
            fs.append((a, c, b))
    return np.array(vs), np.array(fs)


def corpo_verdadeiro(R: np.ndarray) -> list[dict]:
    """As peças do corpo: (o nome, os dois pontos, os semi-eixos lado/frente, a cor e o osso que a leva)."""
    pecas = [
        ("tronco", 0, 3, (0.16, 0.10), (60, 90, 200), "Chest"),
        ("quadril", 0, 0, (0.165, 0.11), (60, 90, 200), "Hips"),
        ("cabeca", 26, 26, (0.085, 0.10), (225, 180, 150), "Head"),
        ("pescoco", 3, 26, (0.05, 0.05), (225, 180, 150), "Neck"),
    ]
    for lado, (om, co, pu, de, qd, jo, to, pe) in (("Left", (5, 6, 7, 9, 18, 19, 20, 21)), ("Right", (12, 13, 14, 16, 22, 23, 24, 25))):
        pecas += [
            ("braco_" + lado, om, co, (0.055, 0.055), (210, 60, 50), lado + "Arm"),
            ("antebraco_" + lado, co, pu, (0.042, 0.042), (210, 60, 50), lado + "ForeArm"),
            ("mao_" + lado, pu, de, (0.022, 0.045), (225, 180, 150), lado + "Hand"),
            ("coxa_" + lado, qd, jo, (0.085, 0.085), (50, 170, 70), lado + "UpLeg"),
            ("canela_" + lado, jo, to, (0.055, 0.058), (50, 170, 70), lado + "Leg"),
            ("pe_" + lado, to, pe, (0.045, 0.035), (40, 40, 40), lado + "Foot"),
        ]
    out = []
    for nome, a, b, (lado, frente), cor, osso in pecas:
        pa, pb = R[a], R[b]
        if a == b:  # a cabeça e o quadril: um elipsoide em pé no ponto
            centro = pa + (np.array([0, 0.02, 0]) if nome == "cabeca" else np.array([0, -0.04, 0]))
            eixo = np.array([0.0, 1.0, 0.0])
            longo = 0.12 if nome == "cabeca" else 0.13
        else:
            centro = (pa + pb) / 2
            eixo = pb - pa
            longo = np.linalg.norm(eixo) / 2 * (1.12 if nome != "tronco" else 0.95)
        if nome.startswith("pe_"):
            centro = centro + np.array([0, 0.02, 0])
        out.append({"nome": nome, "centro": centro.tolist(), "eixo": eixo.tolist(), "semi": [lado, longo, frente], "cor": cor, "osso": osso})
    return out


def malha_verdadeira(pecas: list[dict]):
    vs, fs, cor, peca = [], [], [], []
    base = 0
    for i, p in enumerate(pecas):
        v, f = _elipsoide(np.array(p["centro"]), np.array(p["eixo"]), tuple(p["semi"]))
        vs.append(v)
        fs.append(f + base)
        cor += [p["cor"]] * len(v)
        peca += [i] * len(v)
        base += len(v)
    return np.concatenate(vs), np.concatenate(fs), np.array(cor, float), np.array(peca)


def girar_y(p: np.ndarray, ang: float) -> np.ndarray:
    c, s = math.cos(ang), math.sin(ang)
    m = np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]])
    return p @ m.T


def projetar(p: np.ndarray, cam=None) -> tuple[np.ndarray, np.ndarray]:
    """A câmera do celular: no tripé a CAMERA_ALTURA, a CAMERA_DIST da pessoa, olhando reto (perspectiva).
    cam = (distância, altura, largura, altura da imagem, focal) para outra câmera (o close do rosto)."""
    dist, alt, lw, lh, foc = cam or (CAMERA_DIST, CAMERA_ALTURA, LARGURA, ALTURA, FOCAL)
    zc = dist - p[:, 2]
    u = lw / 2 + foc * p[:, 0] / zc  # a esquerda da pessoa (+X) fica à direita da imagem quando ela olha para a câmera
    v = lh / 2 - foc * (p[:, 1] - alt) / zc
    return np.stack([u, v], axis=1), -zc


GRADE_CABECA = 0.018  # o passo da grade de caneta no rosto (1,8 cm)


def renderizar(v, f, cor, fundo: np.ndarray, listras: bool = True, luz: bool = True, cam=None, peca=None, cabeca: int = -1,
               rest=None):
    xy, z = projetar(v, cam)
    lh, lw = fundo.shape[:2]
    ids, _, bar = raster.rasterizar(xy, z, f, lw, lh)
    img = fundo.copy()
    m = ids >= 0
    fi = ids[m]
    b = bar[m]
    pts = (v[f[fi, 0]] * b[:, :1] + v[f[fi, 1]] * b[:, 1:2] + v[f[fi, 2]] * b[:, 2:3])
    c = cor[f[fi, 0]]
    if listras:
        c = c * (0.82 + 0.18 * (np.sin(pts[:, 1] * 2 * math.pi / 0.12) > 0))[:, None]
    if luz:
        nf, _ = raster.normais(v, f)
        lum = np.clip(nf[fi] @ np.array([0.3, 0.5, 0.81]), 0, 1)
        c = c * (0.7 + 0.3 * lum)[:, None]
    if peca is not None and cabeca >= 0 and rest is not None:
        # a grade de caneta na frente da cabeça (no espaço da pessoa, sem a rotação)
        pr = (rest[f[fi, 0]] * b[:, :1] + rest[f[fi, 1]] * b[:, 1:2] + rest[f[fi, 2]] * b[:, 2:3])
        na_cabeca = (peca[f[fi, 0]] == cabeca) & (pr[:, 2] > 0.02)
        fx = np.mod(pr[:, 0] / GRADE_CABECA, 1.0)
        fy = np.mod(pr[:, 1] / GRADE_CABECA, 1.0)
        risco = na_cabeca & ((fx < 0.1) | (fy < 0.1))
        c[risco] = (95, 50, 120)
    img[m] = np.clip(c, 0, 255)
    return img.astype(np.uint8), m


def fundo_padrao(rng) -> np.ndarray:
    f = np.zeros((ALTURA, LARGURA, 3)) + np.array([128, 124, 118])
    f += rng.normal(0, 4, f.shape)
    f[int(ALTURA * 0.86):] = np.array([95, 85, 75])  # o chão
    return np.clip(f, 0, 255)


def pontos_imagem(p_mundo_cam: np.ndarray, vis_costas: bool) -> np.ndarray:
    xy, _ = projetar(p_mundo_cam)
    out = np.zeros((32, 4))
    out[:, 0] = xy[:, 0] / LARGURA
    out[:, 1] = xy[:, 1] / ALTURA
    out[:, 2] = 0.0
    out[:, 3] = 0.95
    if vis_costas:
        out[27:29, 3] = 0.3
        out[30, 3] = 0.3
    return out


def andar(R: np.ndarray, t: float) -> np.ndarray:
    """A caminhada no lugar (para os clipes): as coxas e os braços balançam a 1 Hz."""
    p = R.copy()
    fase = 2 * math.pi * t
    for s, (qd, jo, to, pe), (om, co, pu, ma, de, po) in ((1, (18, 19, 20, 21), (5, 6, 7, 8, 9, 10)), (-1, (22, 23, 24, 25), (12, 13, 14, 15, 16, 17))):
        ang = 0.35 * math.sin(fase) * s
        c, sn = math.cos(ang), math.sin(ang)
        rot = np.array([[1, 0, 0], [0, c, -sn], [0, sn, c]])
        for k in (jo, to, pe):
            p[k] = R[qd] + (R[k] - R[qd]) @ rot.T
        rot2 = np.array([[1, 0, 0], [0, math.cos(-ang), -math.sin(-ang)], [0, math.sin(-ang), math.cos(-ang)]])
        for k in (co, pu, ma, de, po):
            p[k] = R[om] + (R[k] - R[om]) @ rot2.T
    return p


def gerar(pasta: str, vistas: int = 24, semente: int = 7, grade: bool = True, acessorios: bool = True, malha=None) -> dict:
    """malha = (vértices, faces, cor por vértice, esqueleto de 32) para usar outro corpo verdadeiro (o teste do Anny)."""
    rng = np.random.default_rng(semente)
    os.makedirs(pasta, exist_ok=True)
    if malha is None:
        R = esqueleto_sintetico()
        pecas = corpo_verdadeiro(R)
        v0, f0, cor, peca = malha_verdadeira(pecas)
        cab = [p["nome"] for p in pecas].index("cabeca") if grade else -1
    else:
        v0, f0, cor, R = malha
        pecas, peca, cab = [], None, -1
    fundo = fundo_padrao(rng)
    quadros_dir = os.path.join(pasta, "videos", "rotacao")
    os.makedirs(quadros_dir, exist_ok=True)
    tempos_mundo, pts_mundo, pts_img, mascaras = [], [], [], []
    fps_video = vistas / 16.0
    t0 = 10.0
    from PIL import Image
    Image.fromarray(fundo.astype(np.uint8)).save(os.path.join(pasta, "fundo.jpg"), quality=92)
    for k in range(vistas):
        ang = 2 * math.pi * k / vistas
        t = t0 + k / fps_video
        vk = girar_y(v0, ang)
        img, m = renderizar(vk, f0, cor, fundo, peca=peca, cabeca=cab, rest=v0)
        if acessorios:
            # o fone na orelha esquerda: uma bolinha preta perto do ponto 29
            orelha = girar_y(R[29:30], ang)
            xy, z = projetar(orelha)
            if z[0] > -CAMERA_DIST - 0.02 and math.cos(ang) > -0.2:
                cx, cy = xy[0]
                yy, xx = np.mgrid[0:ALTURA, 0:LARGURA]
                bola = (xx - cx) ** 2 + (yy - cy) ** 2 < 25
                img[bola] = (20, 20, 20)
                m = m | bola
        Image.fromarray(img).save(os.path.join(quadros_dir, f"{k:04d}.png"))
        mascaras.append((t, m))
        pk = girar_y(R, ang)
        pts_img.append(pontos_imagem(pk, math.cos(ang) < 0))
        w = pk - pk[0]
        w = w + rng.normal(0, 0.004, w.shape)
        pts_mundo.append(np.concatenate([w, np.full((32, 1), 0.95)], axis=1))
        tempos_mundo.append(t)
    # o movimento: 3 s parado (respirando) e 4 s andando no lugar, sem imagens (só o esqueleto)
    t1 = t0 + 16 + 2
    clipes = []
    for nome, dur, fn in (("parado", 3.0, lambda tt: R), ("andar", 4.0, lambda tt: andar(R, tt))):
        ini = t1
        for i in range(int(dur * 15)):
            tt = i / 15.0
            pk = fn(tt)
            w = pk - pk[0]
            pts_mundo.append(np.concatenate([w, np.full((32, 1), 0.95)], axis=1))
            pts_img.append(pontos_imagem(pk, False))
            tempos_mundo.append(t1 + tt)
        clipes.append({"nome": nome, "inicio": ini, "fim": t1 + dur, "laco": True, "velocidade": 1.0})
        t1 += dur + 0.5
    fotos = []
    os.makedirs(os.path.join(pasta, "fotos"), exist_ok=True)
    # o close do rosto (a Marca B, 0,65 m): a câmera na altura do nariz, a foto no dobro da resolução da análise
    cam_close = (R[27][2] + 0.65, R[27][1], LARGURA * 2, ALTURA * 2, FOCAL * 2)
    fundo_close = np.zeros((ALTURA * 2, LARGURA * 2, 3)) + np.array([128, 124, 118])
    for e, nome in enumerate(("neutro", "sorriso", "boca_aberta", "franzido")):
        tf = t0 + 16 + 0.5 + e * 0.3
        fotos.append({"arquivo": f"fotos/rosto_{e}.png", "expressao": nome, "t": tf, "largura": LARGURA * 2, "altura": ALTURA * 2})
        # a expressão mexe a pele da frente da cabeça (a grade de caneta vai junto: ela é pintada pela pose sem a expressão)
        ve = v0
        if peca is not None and cab >= 0:
            ve = v0.copy()
            na_cabeca = peca == cab
            ve[na_cabeca] += expressao_verdadeira(nome, v0[na_cabeca], R)
        img, _ = renderizar(ve, f0, cor, fundo_close, cam=cam_close, peca=peca, cabeca=cab, rest=v0)
        Image.fromarray(img).save(os.path.join(pasta, fotos[-1]["arquivo"]))
        # o quadro do esqueleto na hora da foto: a pessoa de frente; os pontos na imagem de análise (a mesma lente)
        xy, _ = projetar(R, (cam_close[0], cam_close[1], LARGURA, ALTURA, FOCAL))
        pi = np.zeros((32, 4))
        pi[:, 0], pi[:, 1], pi[:, 3] = xy[:, 0] / LARGURA, xy[:, 1] / ALTURA, 0.95
        pts_img.append(pi)
        w = R - R[0]
        pts_mundo.append(np.concatenate([w, np.full((32, 1), 0.95)], axis=1))
        tempos_mundo.append(tf)
    # o .skel32 em ordem de tempo (o close fica entre a volta e o movimento)
    ordem = np.argsort(tempos_mundo, kind="stable")
    tm = np.array(tempos_mundo)[ordem]
    open(os.path.join(pasta, "skeleton_32joints.skel32"), "wb").write(E.gravar_skel32(15, tm, np.array(pts_mundo)[ordem]))
    open(os.path.join(pasta, "skeleton_imagem.skel32"), "wb").write(E.gravar_skel32(15, tm, np.array(pts_img)[ordem]))
    os.makedirs(os.path.join(pasta, "mascaras"), exist_ok=True)
    open(os.path.join(pasta, "mascaras", "rotacao.msk"), "wb").write(MK.gravar_msk(LARGURA, ALTURA, mascaras))
    tempos = {
        "analise": {"largura": LARGURA, "altura": ALTURA, "focal_px": FOCAL},
        "videos": [{"etapa": "ROTACAO", "arquivo": "videos/rotacao", "inicio": t0, "fim": t0 + 16, "fps": fps_video, "mascaras": "mascaras/rotacao.msk"}],
        "fotos": fotos,
    }
    json.dump(tempos, open(os.path.join(pasta, "tempos.json"), "w", encoding="utf-8"), indent=1)
    json.dump(clipes, open(os.path.join(pasta, "clipes.json"), "w", encoding="utf-8"), indent=1)
    man = {"versao": 1, "app": "sintetico", "aparelho": "teste", "modo": 1, "Ignore_Audio_Gear": acessorios, "Debug_Wireframe_Skin": False,
           "grade_rosto": grade, "altura_pessoa": 1.75, "esqueleto": "skeleton_32joints.skel32", "arquivos": []}
    json.dump(man, open(os.path.join(pasta, "manifesto.json"), "w", encoding="utf-8"), indent=1)
    rel = {"pecas": pecas, "esqueleto": R.tolist()}
    if malha is not None:
        np.savez(os.path.join(pasta, "verdade.npz"), v=v0, f=f0)
    json.dump(rel, open(os.path.join(pasta, "relatorio_sintetico.json"), "w", encoding="utf-8"), indent=1)
    return rel


def expressao_verdadeira(nome: str, p: np.ndarray, R: np.ndarray) -> np.ndarray:
    """O quanto a pele da frente da cabeça anda (n, 3) em metros em cada expressão do close sintético (DT-136), pelos
    pontos p (n, 3) da cabeça sem a expressão: o sorriso abre a parte de baixo do rosto para os lados, a boca aberta
    desce o queixo e o franzido aperta a testa para o meio. Só em X e Y (a grade não vê a profundidade)."""
    d = np.zeros_like(p)
    frente = np.clip((p[:, 2] - 0.02) / 0.04, 0, 1)  # some atrás do rosto
    nariz, olhos = R[27][1], R[28][1]
    baixo = np.clip((nariz - p[:, 1]) / 0.05, 0, 1)
    if nome == "sorriso":
        d[:, 0] = 0.18 * p[:, 0] * baixo * frente
    elif nome == "boca_aberta":
        d[:, 1] = -0.012 * np.clip((nariz - 0.015 - p[:, 1]) / 0.05, 0, 1) * np.clip(1 - np.abs(p[:, 0]) / 0.06, 0, 1) * frente
    elif nome == "franzido":
        d[:, 0] = -0.15 * p[:, 0] * np.clip((p[:, 1] - olhos) / 0.04, 0, 1) * frente
    return d


# ------------------------------------------------------------------ a foto do rosto com a grade de caneta (36g)

ROSTO_L, ROSTO_A, GRADE_PASSO = 480, 640, 34


def grade_verdadeira(expressao: int) -> np.ndarray:
    """As interseções verdadeiras da grade (linhas, colunas, 2) na foto, deformadas pela expressão: o sorriso estica as
    bochechas para os lados, a boca aberta desce o queixo, o franzido aperta a testa."""
    cx, cy = ROSTO_L / 2, ROSTO_A / 2
    ys = np.arange(-5, 6) * GRADE_PASSO
    xs = np.arange(-4, 5) * GRADE_PASSO
    gx, gy = np.meshgrid(xs, ys)
    px = cx + gx.astype(float)
    py = cy + gy.astype(float)
    if expressao == 1:
        px += 0.06 * gx * (gy > 20)
    elif expressao == 2:
        py += 0.12 * np.maximum(gy - 40, 0)
    elif expressao == 3:
        px -= 0.05 * gx * (gy < -60)
    return np.stack([px, py], axis=-1)


def foto_rosto_com_grade(expressao: int) -> np.ndarray:
    img = np.zeros((ROSTO_A, ROSTO_L, 3)) + np.array([90, 95, 100])
    yy, xx = np.mgrid[0:ROSTO_A, 0:ROSTO_L]
    rosto = ((xx - ROSTO_L / 2) / 190.0) ** 2 + ((yy - ROSTO_A / 2) / 250.0) ** 2 < 1
    img[rosto] = (215, 170, 140)
    g = grade_verdadeira(expressao)
    tinta = np.array([95, 50, 120])  # a violeta de genciana
    # as linhas: os segmentos entre as interseções vizinhas, com 2 px de grossura
    for i in range(g.shape[0]):
        for j in range(g.shape[1]):
            for di, dj in ((0, 1), (1, 0)):
                if i + di >= g.shape[0] or j + dj >= g.shape[1]:
                    continue
                a, b = g[i, j], g[i + di, j + dj]
                for t in np.linspace(0, 1, 80):
                    p = a + (b - a) * t
                    x0, y0 = int(round(p[0])), int(round(p[1]))
                    sl = (slice(max(y0 - 1, 0), y0 + 1), slice(max(x0 - 1, 0), x0 + 1))
                    if rosto[min(max(y0, 0), ROSTO_A - 1), min(max(x0, 0), ROSTO_L - 1)]:
                        img[sl] = tinta
    return img.astype(np.uint8)
