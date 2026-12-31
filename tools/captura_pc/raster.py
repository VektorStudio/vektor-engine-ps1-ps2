"""Um rasterizador pequeno em NumPy (código próprio): o z-buffer das vistas (o que cada câmera vê da malha), o mapa dos
texels da textura (qual triângulo e qual ponto dele cada texel do UV cobre) e as imagens sintéticas dos testes.
"""
from __future__ import annotations

import numpy as np


def rasterizar(xy: np.ndarray, z: np.ndarray, faces: np.ndarray, largura: int, altura: int,
               mais_perto_maior: bool = True) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """Desenha os triângulos (faces (t, 3) nos vértices xy (n, 2) em pixels, z (n,) a profundidade).

    Devolve (id (h, w) do triângulo em cada pixel, -1 = vazio; a profundidade (h, w); as coordenadas baricêntricas
    (h, w, 3)). O centro do pixel (i, j) é (i + 0,5, j + 0,5). Com mais_perto_maior, o z maior fica na frente."""
    ids = np.full((altura, largura), -1, dtype=np.int32)
    prof = np.full((altura, largura), -np.inf if mais_perto_maior else np.inf)
    bar = np.zeros((altura, largura, 3))
    p = xy[faces]  # (t, 3, 2)
    zz = z[faces]
    x0 = np.clip(np.floor(p[:, :, 0].min(1)).astype(int), 0, largura)
    x1 = np.clip(np.ceil(p[:, :, 0].max(1)).astype(int) + 1, 0, largura)
    y0 = np.clip(np.floor(p[:, :, 1].min(1)).astype(int), 0, altura)
    y1 = np.clip(np.ceil(p[:, :, 1].max(1)).astype(int) + 1, 0, altura)
    for t in range(len(faces)):
        if x1[t] <= x0[t] or y1[t] <= y0[t]:
            continue
        (ax, ay), (bx, by), (cx, cy) = p[t]
        den = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
        if abs(den) < 1e-12:
            continue
        gx, gy = np.meshgrid(np.arange(x0[t], x1[t]) + 0.5, np.arange(y0[t], y1[t]) + 0.5)
        w0 = ((by - cy) * (gx - cx) + (cx - bx) * (gy - cy)) / den
        w1 = ((cy - ay) * (gx - cx) + (ax - cx) * (gy - cy)) / den
        w2 = 1 - w0 - w1
        dentro = (w0 >= -1e-9) & (w1 >= -1e-9) & (w2 >= -1e-9)
        if not np.any(dentro):
            continue
        d = w0 * zz[t, 0] + w1 * zz[t, 1] + w2 * zz[t, 2]
        sub = prof[y0[t]:y1[t], x0[t]:x1[t]]
        melhor = dentro & ((d > sub) if mais_perto_maior else (d < sub))
        if not np.any(melhor):
            continue
        sub[melhor] = d[melhor]
        ids[y0[t]:y1[t], x0[t]:x1[t]][melhor] = t
        b = bar[y0[t]:y1[t], x0[t]:x1[t]]
        b[melhor, 0] = w0[melhor]
        b[melhor, 1] = w1[melhor]
        b[melhor, 2] = w2[melhor]
    return ids, prof, bar


def normais(v: np.ndarray, f: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """As normais das faces e dos vértices (a média das faces em volta, pela área)."""
    n = np.cross(v[f[:, 1]] - v[f[:, 0]], v[f[:, 2]] - v[f[:, 0]])
    nv = np.zeros_like(v)
    for k in range(3):
        np.add.at(nv, f[:, k], n)
    nf = n / (np.linalg.norm(n, axis=1, keepdims=True) + 1e-12)
    nv /= np.linalg.norm(nv, axis=1, keepdims=True) + 1e-12
    return nf, nv
