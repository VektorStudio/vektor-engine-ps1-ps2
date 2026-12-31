"""Uma sessão sintética do Modelo 3D pelo jeito 1 (item 57: outra pessoa anda em volta com o celular), para os testes,
sem o celular: o corpo conhecido do sintetico.py (os elipsoides) com uma pele de manchas finas (o que a fotogrametria
precisa para casar as fotos), fotografado de 3 alturas em volta, com a pose de cada foto no formato do ARCore (a câmera
olha para -Z, o Y para cima) e a profundidade de cada foto (o .d16 do app). Sai a mesma pasta que o app grava no jeito 1:

  manifesto.json, fotogrametria/poses.json, fotogrametria/fotos/f_000.jpg..., fotogrametria/prof/f_000.d16...

e o relatorio_sintetico.json com o corpo verdadeiro (as peças), para o teste medir a malha da fotogrametria.
"""
from __future__ import annotations

import json
import math
import os

import numpy as np

from . import raster
from . import sintetico as S
from .fotogrametria import gravar_d16, quaternio_de_matriz

LARGURA, ALTURA = 480, 640       # em retrato, como a imagem do ARCore girada
FOCAL = 520.0
ALVO = np.array([0.0, 0.9, 0.0])  # para onde quem fotografa aponta (o meio do corpo)
LADO_PROF = (120, 160)            # a profundidade do ARCore é pequena (o A52s dá 160x120)


def pose_olhando(centro: np.ndarray, alvo: np.ndarray = ALVO) -> np.ndarray:
    """A matriz 3x3 da câmera no mundo (as colunas: a direita, o cima e o trás; a câmera olha para -Z, como no ARCore)."""
    tras = centro - alvo
    tras = tras / np.linalg.norm(tras)
    direita = np.cross(np.array([0.0, 1.0, 0.0]), tras)
    direita /= np.linalg.norm(direita)
    cima = np.cross(tras, direita)
    return np.stack([direita, cima, tras], axis=1)


def projetar_pinhole(p: np.ndarray, R: np.ndarray, c: np.ndarray, fx: float, fy: float, cx: float, cy: float):
    """Os pontos do mundo na imagem (pixels) e a distância à frente da câmera (metros)."""
    q = (p - c) @ R  # no espaço da câmera
    z = -q[:, 2]
    zz = np.where(z > 1e-6, z, 1e-6)
    return np.stack([cx + fx * q[:, 0] / zz, cy - fy * q[:, 1] / zz], axis=1), z


def _ruido(p: np.ndarray, escala: float, semente: int) -> np.ndarray:
    """O ruído de valor em 3D (a grade de números ao acaso, interpolada), 0..1: a pele igual vista de qualquer lado."""
    g = p / escala
    i0 = np.floor(g).astype(np.int64)
    f = g - i0
    f = f * f * (3 - 2 * f)

    def h(ix, iy, iz):
        n = (ix * 73856093) ^ (iy * 19349663) ^ (iz * 83492791) ^ semente
        n = (n ^ (n >> 13)) * 1274126177
        return ((n ^ (n >> 16)) & 0xFFFF) / 65535.0

    out = 0.0
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                w = (f[:, 0] if dx else 1 - f[:, 0]) * (f[:, 1] if dy else 1 - f[:, 1]) * (f[:, 2] if dz else 1 - f[:, 2])
                out = out + w * h(i0[:, 0] + dx, i0[:, 1] + dy, i0[:, 2] + dz)
    return out


def pele(p: np.ndarray, cor_base: np.ndarray) -> np.ndarray:
    """A cor da pele no ponto: a cor da peça com manchas de 4 cm e de 1,2 cm (o padrão que o SIFT acha nas fotos)."""
    m = 0.5 * _ruido(p, 0.04, 11) + 0.5 * _ruido(p, 0.012, 29)
    return np.clip(cor_base * (0.35 + 1.1 * m[:, None]), 0, 255)


def renderizar_vista(v, f, cor_v, R, c, fx=None, fy=None, largura=None, altura=None):
    """A foto (h, w, 3) e a profundidade (h, w) em metros (0 = nada) da câmera (R, c); sem os números, os do módulo."""
    fx = fx or FOCAL
    fy = fy or FOCAL
    largura = largura or LARGURA
    altura = altura or ALTURA
    cx, cy = largura / 2, altura / 2
    xy, z = projetar_pinhole(v, R, c, fx, fy, cx, cy)
    ids, _, bar = raster.rasterizar(xy, -z, f, largura, altura)  # o z maior na frente: -distância
    img = np.full((altura, largura, 3), 128.0)
    prof = np.zeros((altura, largura))
    m = ids >= 0
    if np.any(m):
        t = ids[m]
        b = bar[m]
        p3 = (v[f[t, 0]] * b[:, :1] + v[f[t, 1]] * b[:, 1:2] + v[f[t, 2]] * b[:, 2:3])
        base = cor_v[f[t, 0]] * b[:, :1] + cor_v[f[t, 1]] * b[:, 1:2] + cor_v[f[t, 2]] * b[:, 2:3]
        img[m] = pele(p3, base)
        prof[m] = -((p3 - c) @ R)[:, 2]
    return img.astype(np.uint8), prof


def cameras_em_volta(alturas=(0.6, 1.2, 1.75), por_volta: int = 24, raio: float = 1.7):
    """As câmeras do jeito 1: uma volta em cada altura (a faixa 0 baixa, 1 média, 2 alta), o setor de cada uma."""
    out = []
    for faixa, h in enumerate(alturas):
        for k in range(por_volta):
            a = 2 * math.pi * (k + 0.5 * faixa) / por_volta
            c = np.array([raio * math.sin(a), h, raio * math.cos(a)])
            out.append((faixa, int(math.degrees(a) % 360 // 10), c, pose_olhando(c), math.degrees(a) % 360))
    return out


def gerar(pasta: str, por_volta: int = 24, altura_pessoa: float = 1.75, n_lat: int = 14, n_lon: int = 20) -> dict:
    """Grava a sessão e devolve o relatório com o corpo verdadeiro."""
    from PIL import Image

    R = S.esqueleto_sintetico(altura_pessoa)
    pecas = S.corpo_verdadeiro(R)
    vs, fs, cs = [], [], []
    base = 0
    for p in pecas:
        v, f = S._elipsoide(np.array(p["centro"]), np.array(p["eixo"]), tuple(p["semi"]), n_lat, n_lon)
        vs.append(v)
        fs.append(f + base)
        cs += [p["cor"]] * len(v)
        base += len(v)
    v, f, cor = np.concatenate(vs), np.concatenate(fs), np.array(cs, float)
    dfoto = os.path.join(pasta, "fotogrametria", "fotos")
    dprof = os.path.join(pasta, "fotogrametria", "prof")
    os.makedirs(dfoto, exist_ok=True)
    os.makedirs(dprof, exist_ok=True)
    fotos = []
    for i, (faixa, setor, c, Rc, ang) in enumerate(cameras_em_volta(por_volta=por_volta)):
        img, prof = renderizar_vista(v, f, cor, Rc, c)
        nome = f"f_{i:03d}"
        Image.fromarray(img).save(os.path.join(dfoto, nome + ".jpg"), quality=95)
        # a profundidade do ARCore: pequena e em milímetros (o pixel do meio de cada bloco)
        pw, ph = LADO_PROF
        sub = prof[ALTURA // ph // 2::ALTURA // ph, LARGURA // pw // 2::LARGURA // pw][:ph, :pw]
        gravar_d16(os.path.join(dprof, nome + ".d16"), np.round(sub * 1000).astype(np.uint16))
        qx, qy, qz, qw = quaternio_de_matriz(Rc)
        fotos.append({"arquivo": f"fotogrametria/fotos/{nome}.jpg", "profundidade": f"fotogrametria/prof/{nome}.d16", "faixa": faixa,
                      "setor": setor, "angulo": ang, "t": i * 0.5, "nitidez": 100.0, "pose": [float(c[0]), float(c[1]), float(c[2]), qx, qy, qz, qw]})
    poses = {"versao": 1, "jeito": "volta", "arcore": True,
             "intrinsecos": {"fx": FOCAL, "fy": FOCAL, "cx": LARGURA / 2, "cy": ALTURA / 2, "largura": LARGURA, "altura": ALTURA},
             "profundidade": {"largura": LADO_PROF[0], "altura": LADO_PROF[1], "unidade": "mm"},
             "centro": [0.0, 0.0, 0.0], "fotos": fotos}
    with open(os.path.join(pasta, "fotogrametria", "poses.json"), "w", encoding="utf-8") as fp:
        json.dump(poses, fp, indent=1)
    man = {"versao": 1, "app": "sintetico", "aparelho": "teste", "modo": 4, "tipo": "modelo3d", "jeito": "volta",
           "Ignore_Audio_Gear": False, "Debug_Wireframe_Skin": False, "grade_rosto": False, "altura_pessoa": altura_pessoa,
           "esqueleto": "", "arquivos": []}
    with open(os.path.join(pasta, "manifesto.json"), "w", encoding="utf-8") as fp:
        json.dump(man, fp, indent=1)
    rel = {"pecas": pecas, "altura_m": float(v[:, 1].max() - v[:, 1].min()), "fotos": len(fotos)}
    with open(os.path.join(pasta, "relatorio_sintetico.json"), "w", encoding="utf-8") as fp:
        json.dump(rel, fp, indent=1)
    return rel


def amostrar_verdade(pecas: list[dict], n: int = 40000, semente: int = 3) -> np.ndarray:
    """Pontos da superfície verdadeira (a casca da união dos elipsoides: o ponto de um que fica dentro de outro sai)."""
    rng = np.random.default_rng(semente)
    out = []
    for p in pecas:
        v, f = S._elipsoide(np.array(p["centro"]), np.array(p["eixo"]), tuple(p["semi"]), 24, 32)
        a = np.linalg.norm(np.cross(v[f[:, 1]] - v[f[:, 0]], v[f[:, 2]] - v[f[:, 0]]), axis=1) / 2
        k = max(50, int(n * a.sum() / 2.2))
        t = rng.choice(len(f), k, p=a / a.sum())
        r1, r2 = rng.random(k), rng.random(k)
        s = np.sqrt(r1)
        out.append(v[f[t, 0]] * (1 - s)[:, None] + v[f[t, 1]] * (s * (1 - r2))[:, None] + v[f[t, 2]] * (s * r2)[:, None])
    pts = np.concatenate(out)
    dentro = np.zeros(len(pts), bool)
    for p in pecas:
        c, e = np.array(p["centro"]), np.array(p["eixo"])
        y = e / (np.linalg.norm(e) + 1e-12)
        ref = np.array([0.0, 0.0, 1.0]) if abs(y[2]) < 0.9 else np.array([0.0, 1.0, 0.0])
        z = ref - np.dot(ref, y) * y
        z /= np.linalg.norm(z)
        x = np.cross(y, z)
        d = pts - c
        u = ((d @ x) / p["semi"][0]) ** 2 + ((d @ y) / p["semi"][1]) ** 2 + ((d @ z) / p["semi"][2]) ** 2
        dentro |= u < 0.97
    return pts[~dentro]


def medir_contra_verdade(v: np.ndarray, f: np.ndarray, pecas: list[dict], limite: float = 0.015, semente: int = 5) -> dict:
    """A malha (já de pé: os pés em Y = 0, o meio da caixa em X = Z = 0) contra o corpo verdadeiro posto do mesmo jeito:
    a distância média e a de 90% dos pontos da malha até a verdade (a precisão), a fração da verdade que a malha cobre a
    menos de [limite] (a completude) e as medidas da caixa (a altura e a largura com os braços)."""
    from scipy.spatial import cKDTree

    pts = amostrar_verdade(pecas)
    pts = pts - np.array([(pts[:, 0].max() + pts[:, 0].min()) / 2, pts[:, 1].min(), (pts[:, 2].max() + pts[:, 2].min()) / 2])
    rng = np.random.default_rng(semente)
    a = np.linalg.norm(np.cross(v[f[:, 1]] - v[f[:, 0]], v[f[:, 2]] - v[f[:, 0]]), axis=1)
    k = 120000
    t = rng.choice(len(f), k, p=a / a.sum())
    r1, r2 = rng.random(k), rng.random(k)
    s = np.sqrt(r1)
    am = v[f[t, 0]] * (1 - s)[:, None] + v[f[t, 1]] * (s * (1 - r2))[:, None] + v[f[t, 2]] * (s * r2)[:, None]
    d_malha, _ = cKDTree(pts).query(am)
    d_verdade, _ = cKDTree(am).query(pts)
    return {"precisao_media_cm": float(d_malha.mean() * 100), "precisao_p90_cm": float(np.quantile(d_malha, 0.9) * 100),
            "completude": float((d_verdade < limite).mean()), "altura_m": float(v[:, 1].max() - v[:, 1].min()),
            "altura_verdade_m": float(pts[:, 1].max()), "largura_m": float(v[:, 0].max() - v[:, 0].min()),
            "largura_verdade_m": float(pts[:, 0].max() - pts[:, 0].min())}
