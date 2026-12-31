"""O ajuste da malha base às silhuetas das vistas (o casco visual, código próprio).

Para cada ponto da malha (o anel i de uma parte, na coluna j), o raio é procurado ao longo da direção dele: em cada vista,
o ponto posado (o skin pelos 32 pontos daquele quadro) é projetado pela câmera fraca da vista e anda para fora até sair da
máscara da pessoa. Uma vista só mede bem a direção que fica de lado para ela (no plano da imagem); as outras dão raios
maiores, que não atrapalham porque fica o menor (com folga para uma falha da máscara). A silhueta da pessoa é a
interseção de todas as vistas: é o que a volta de 360° do roteiro dá.
"""
from __future__ import annotations

import numpy as np

from . import esqueleto as E
from . import malha_base as MB
from .sessao import Vista, direcao_camera, projetar


def _amostrar(m: np.ndarray, xy: np.ndarray) -> np.ndarray:
    h, w = m.shape
    x = np.floor(xy[..., 0]).astype(int)
    y = np.floor(xy[..., 1]).astype(int)
    dentro = (x >= 0) & (x < w) & (y >= 0) & (y < h)
    out = np.zeros(x.shape, bool)
    out[dentro] = m[y[dentro], x[dentro]]
    return out


def medir_raios(partes: list[MB.Parte], rest: np.ndarray, vistas: list[Vista], passo: float = 0.0025,
                lado_minimo: float = 0.8, quantil: float = 0.1) -> list[np.ndarray]:
    """Os raios medidos (anéis, n_theta) de cada parte; NaN onde nenhuma vista mediu."""
    gs = [E.rotacoes_globais(rest, v.pts_mundo) for v in vistas]
    medidas: list[list[np.ndarray]] = [[] for _ in partes]
    usadas: list[list[np.ndarray]] = [[] for _ in partes]
    for v, g in zip(vistas, gs):
        mats = np.stack([E.q_matriz(q) for q in g])
        for ip, p in enumerate(partes):
            na, nt = p.raio.shape
            th = MB.angulos(nt)
            d = np.cos(th)[None, :, None] * p.n[:, None, :] + np.sin(th)[None, :, None] * p.b[:, None, :]  # (na, nt, 3)
            # o centro e a direção posados pelo osso de cada anel (a mistura dos 2 pesos)
            cpos = np.zeros((na, 3))
            dpos = np.zeros((na, nt, 3))
            jr = E.juntas_repouso(rest)
            for k in range(2):
                ob = p.peso_ossos[:, k]
                w = p.peso_valores[:, k]
                m = mats[ob]  # (na, 3, 3)
                cj = np.array([v.pts_mundo[E.OSSOS[b][1]] for b in ob])
                cpos += w[:, None] * (np.einsum("aij,aj->ai", m, p.centros - jr[ob]) + cj)
                dpos += w[:, None, None] * np.einsum("aij,atj->ati", m, d)
            # o quanto a direção fica de lado para a câmera (1 = no plano da imagem)
            vc = direcao_camera(v, cpos)[:, None, :]
            no_plano = np.sqrt(np.maximum(1 - np.sum(dpos * vc, axis=-1) ** 2, 0))
            rmax = 2.2 * np.max(p.raio, axis=1)  # (na,)
            nper = int(np.ceil(rmax.max() / passo)) + 1
            rr = np.arange(nper) * passo
            pts3 = cpos[:, None, None, :] + rr[None, None, :, None] * dpos[:, :, None, :]  # (na, nt, nper, 3)
            dentro = _amostrar(v.mascara, projetar(v, pts3))
            centro_ok = dentro[:, :, 0]
            fora = ~dentro
            fora[:, :, -1] = True
            primeiro = np.argmax(fora, axis=2)
            r = rr[primeiro]
            r = np.minimum(r, rmax[:, None])
            valido = centro_ok & (no_plano > lado_minimo) & (r < rmax[:, None] - passo)
            medidas[ip].append(np.where(valido, r, np.nan))
            usadas[ip].append(valido)
    out = []
    for ip in range(len(partes)):
        a = np.stack(medidas[ip])  # (vistas, na, nt)
        n = np.sum(~np.isnan(a), axis=0)
        with np.errstate(all="ignore"):
            q = np.nanquantile(a, quantil, axis=0) if a.shape[0] > 0 else np.full(a.shape[1:], np.nan)
        q[n < 2] = np.nan
        out.append(q)
    return out


def suavizar_anel(r: np.ndarray, vezes: int = 2) -> np.ndarray:
    """A média com os vizinhos do anel (circular) e dos anéis de cima e de baixo."""
    for _ in range(vezes):
        r = (np.roll(r, 1, axis=1) + 2 * r + np.roll(r, -1, axis=1)) / 4
        r2 = r.copy()
        r2[1:-1] = (r[:-2] + 2 * r[1:-1] + r[2:]) / 4
        r = r2
    return r


def ajustar(partes: list[MB.Parte], rest: np.ndarray, vistas: list[Vista], minimo: float = 0.35, maximo: float = 1.8,
            medidos: list[np.ndarray] | None = None) -> dict:
    """Troca os raios padrão pelos medidos (o que não foi medido fica o padrão), dentro de minimo..maximo vezes o padrão
    e suavizado. Devolve quantos pontos cada parte mediu. Com o Anny como o padrão, a folga é menor (corpo_anny)."""
    if medidos is None:
        medidos = medir_raios(partes, rest, vistas)
    rel = {}
    for p, m in zip(partes, medidos):
        ok = ~np.isnan(m)
        novo = np.where(ok, np.clip(m, p.raio * minimo, p.raio * maximo), p.raio)
        p.raio = suavizar_anel(novo, 1)
        rel[p.nome] = {"medidos": int(ok.sum()), "total": int(ok.size)}
    return rel
