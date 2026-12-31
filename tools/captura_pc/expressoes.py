"""As expressões do rosto pela grade de caneta (DT-136, código próprio com o SciPy): a grade (grade.py) dá o quanto
cada interseção andou em cada expressão, em pixels da foto do close; aqui esse deslocamento vira o alvo de morph do
personagem (o "morph target" do glTF, que o Ps2Personagem do Studio lê e o jogo mistura pelo ps2.morph_pesos, DT-102).

1. A malha (já ajustada) é posta na pose da foto neutra e projetada com a câmera dela (a mesma da textura); ficam os
   vértices do rosto que a câmera vê (virados para ela e na frente no z-buffer).
2. O campo de deslocamento da grade (definido nas interseções da foto neutra) é interpolado na posição de cada vértice
   na foto: linear dentro da grade; fora dela, o da interseção mais perto, sumindo em um passo da grade.
3. O pixel vira metro pela profundidade do vértice (a distância dele à câmera, que é a da própria malha): um ponto a
   zc metros que anda du pixels numa câmera de focal f anda du·zc/f metros. A câmera do close fica reta (sem rotação):
   o deslocamento vai em X e Y da câmera.
4. O deslocamento na pose da foto volta para o espaço de ligação pela parte linear do skin dos 2 ossos do vértice. O que
   a grade não mede (o quanto a pele vai para a frente ou para trás) fica 0 no espaço do rosto: a pele anda no plano
   dele (com a cabeça um pouco virada na foto, o movimento ainda sai inteiro).
"""
from __future__ import annotations

import numpy as np
from scipy.interpolate import LinearNDInterpolator
from scipy.spatial import cKDTree

from . import esqueleto as E
from . import raster
from .sessao import Vista, direcao_camera, projetar


def campo_na_foto(xy: np.ndarray, pontos: np.ndarray, desloc: np.ndarray, passo: float | None = None) -> np.ndarray:
    """O deslocamento (n, 2) em pixels nos pontos xy (n, 2) da foto, pelo campo conhecido nas interseções (k, 2) -> (k, 2):
    linear dentro da grade; fora, o da interseção mais perto vezes um peso que some em um passo da grade."""
    if len(pontos) < 3:
        return np.zeros((len(xy), 2))
    arv = cKDTree(pontos)
    if passo is None:
        d, _ = arv.query(pontos, 2)
        passo = float(np.median(d[:, 1]))
    dentro = LinearNDInterpolator(pontos, desloc, fill_value=np.nan)(xy)
    d, k = arv.query(xy)
    fora = np.isnan(dentro[:, 0])
    peso = np.exp(-(np.maximum(d - 0.5 * passo, 0.0) / max(passo, 1e-6)) ** 2)
    out = np.where(fora[:, None], desloc[k] * peso[:, None], dentro)
    return np.nan_to_num(out)


def tirar_saltos(chaves: list[tuple[int, int]], desloc: np.ndarray, limiar_px: float = 2.0) -> tuple[np.ndarray, int]:
    """A pele não dá saltos de uma interseção para a vizinha: a que anda diferente da mediana das vizinhas na grade (as
    8 em volta, com 3 ou mais achadas) por mais que o limiar e mais que 3 vezes a variação delas foi mal achada na foto
    (um risco borrado, o cruzamento perto da borda do rosto) e fica com a mediana das vizinhas. Devolve o deslocamento
    corrigido e quantas foram trocadas."""
    pos = {c: i for i, c in enumerate(chaves)}
    out = desloc.copy()
    trocadas = 0
    for c, i in pos.items():
        viz = [pos[(c[0] + a, c[1] + b)] for a in (-1, 0, 1) for b in (-1, 0, 1) if (a or b) and (c[0] + a, c[1] + b) in pos]
        if len(viz) < 3:
            continue
        med = np.median(desloc[viz], axis=0)
        var = float(np.median(np.linalg.norm(desloc[viz] - med, axis=1)))
        if np.linalg.norm(desloc[i] - med) > max(limiar_px, 3 * var):
            out[i] = med
            trocadas += 1
    return out, trocadas


def pixel_para_metro(desloc_px: np.ndarray, zc: np.ndarray, focal: float) -> np.ndarray:
    """O deslocamento na imagem (n, 2) de pontos a zc (n,) metros da câmera vira metros (n, 3) no espaço da câmera reta:
    X para a direita da imagem, Y para cima (a imagem conta para baixo), Z = 0 (a grade não vê a profundidade)."""
    out = np.zeros((len(desloc_px), 3))
    out[:, 0] = desloc_px[:, 0] * zc / focal
    out[:, 1] = -desloc_px[:, 1] * zc / focal
    return out


def para_ligacao(delta: np.ndarray, ossos: np.ndarray, pesos: np.ndarray, g: np.ndarray) -> np.ndarray:
    """O deslocamento visto na câmera (n, 3; só o X e o Y valem) volta para o espaço de ligação. A grade não vê o quanto
    a pele foi para a frente ou para trás; a suposição é a da pele do rosto: ela anda no plano do rosto (o Z de ligação,
    a frente da pessoa, fica 0). Com a parte linear do skin de cada vértice M (a soma dos pesos x a rotação de cada
    osso), o X e o Y de ligação saem de M[:2, :2]·d = o X e o Y vistos. O vértice virado demais para o lado (o plano do
    rosto quase de perfil para a câmera) fica com a inversa inteira (o Z da câmera = 0)."""
    rot = np.stack([E.q_matriz(q) for q in g])  # (ossos, 3, 3)
    m = np.einsum("nk,nkij->nij", pesos, rot[ossos])
    out = np.zeros_like(delta)
    m2 = m[:, :2, :2]
    det = np.linalg.det(m2)
    ok = np.abs(det) > 0.3
    if np.any(ok):
        out[ok, :2] = np.einsum("nij,nj->ni", np.linalg.inv(m2[ok]), delta[ok, :2])
    if np.any(~ok):
        d = delta[~ok].copy()
        d[:, 2] = 0.0
        out[~ok] = np.einsum("nij,nj->ni", np.linalg.inv(m[~ok]), d)
    return out


def vertices_vistos(m, rest: np.ndarray, v: Vista, sel: np.ndarray, tolerancia: float = 0.01) -> tuple[np.ndarray, np.ndarray, np.ndarray, np.ndarray]:
    """Os vértices de sel (máscara (n,)) que a câmera da vista enxerga. Devolve (vistos (n,) bool, xy (n, 2), zc (n,) a
    distância de cada vértice ao plano da câmera, g as rotações do quadro)."""
    g = E.rotacoes_globais(rest, v.pts_mundo)
    vp = E.posar(m.v, m.ossos, m.pesos, rest, g, v.pts_mundo)
    xy = projetar(v, vp)
    zc = np.maximum(v.tz - vp[:, 2], 0.05)
    h, w = v.imagem.shape[:2]
    ids, prof, _ = raster.rasterizar(xy, -zc, m.f, w, h)
    _, nv = raster.normais(vp, m.f)
    olha = np.sum(nv * direcao_camera(v, vp), axis=1) > 0.2
    xi = np.clip(xy[:, 0].astype(int), 0, w - 1)
    yi = np.clip(xy[:, 1].astype(int), 0, h - 1)
    dentro = (xy[:, 0] >= 0) & (xy[:, 0] < w) & (xy[:, 1] >= 0) & (xy[:, 1] < h)
    na_frente = -zc >= prof[yi, xi] - tolerancia
    return sel & dentro & olha & na_frente, xy, zc, g


def morphs_da_grade(m, rest: np.ndarray, v_neutra: Vista, sel: np.ndarray,
                    expressoes: list[tuple[str, np.ndarray, np.ndarray]]) -> list[dict]:
    """Os alvos de morph pela grade. expressoes: [(nome, as interseções (k, 2) na foto neutra, o deslocamento (k, 2) em
    pixels de cada uma nessa expressão)]. sel: os vértices que podem andar (o rosto). Devolve
    [{"nome", "delta" (n, 3) no espaço de ligação, "vertices" (quantos andaram), "maximo_m"}]."""
    vistos, xy, zc, g = vertices_vistos(m, rest, v_neutra, sel)
    out = []
    for nome, neutro_px, desl in expressoes:
        delta = np.zeros_like(m.v)
        if np.any(vistos):
            px = campo_na_foto(xy[vistos], neutro_px, desl)
            d_cam = pixel_para_metro(px, zc[vistos], v_neutra.focal)
            delta[vistos] = para_ligacao(d_cam, m.ossos[vistos], m.pesos[vistos], g)
        # os vértices repetidos da costura do UV andam juntos (o mesmo ponto): o que tem o maior deslocamento vale
        chave = np.round(m.v, 6)
        _, inv = np.unique(chave, axis=0, return_inverse=True)
        inv = inv.reshape(-1)
        norma = np.linalg.norm(delta, axis=1)
        melhor = {}
        for i in np.flatnonzero(norma > 0):
            k = int(inv[i])
            if k not in melhor or norma[i] > norma[melhor[k]]:
                melhor[k] = i
        for i in range(len(delta)):
            k = int(inv[i])
            if k in melhor:
                delta[i] = delta[melhor[k]]
        n = np.linalg.norm(delta, axis=1)
        out.append({"nome": nome, "delta": delta, "vertices": int((n > 1e-5).sum()), "maximo_m": float(n.max()) if len(n) else 0.0})
    return out
