"""O ICP não rígido (item 36d), código próprio com o SciPy: a malha base de PS2 é deformada até a forma de um alvo (os
pontos de uma malha mais densa: o corpo Anny ajustado, ou uma malha que o usuário der) sem perder a forma limpa dela.

Em cada rodada, cada vértice procura o ponto mais perto do alvo (a árvore KD) e a malha nova sai de um sistema linear
esparso que pesa três coisas: chegar perto desses pontos, manter o laplaciano (a forma local: a malha não amassa nem
cria dentes) e manter as âncoras (os vértices presos: os laços das juntas seguem o esqueleto). A rigidez começa alta e
cai a cada rodada (primeiro a malha anda inteira, depois acerta os detalhes).
"""
from __future__ import annotations

import numpy as np
from scipy import sparse
from scipy.sparse.linalg import spsolve
from scipy.spatial import cKDTree


def soldar(v: np.ndarray, casas: int = 6) -> tuple[np.ndarray, np.ndarray]:
    """Os vértices repetidos (a costura do UV) viram um só: devolve (os únicos, o índice do único de cada vértice)."""
    chave = np.round(v, casas)
    _, primeiro, inverso = np.unique(chave, axis=0, return_index=True, return_inverse=True)
    return v[primeiro], inverso.reshape(-1)


def laplaciano(n: int, f: np.ndarray) -> sparse.csr_matrix:
    """O laplaciano uniforme: L·v = v menos a média dos vizinhos."""
    i = np.concatenate([f[:, 0], f[:, 1], f[:, 2], f[:, 1], f[:, 2], f[:, 0]])
    j = np.concatenate([f[:, 1], f[:, 2], f[:, 0], f[:, 0], f[:, 1], f[:, 2]])
    a = sparse.coo_matrix((np.ones(len(i)), (i, j)), shape=(n, n)).tocsr()
    a.data[:] = 1.0
    grau = np.asarray(a.sum(axis=1)).reshape(-1)
    grau[grau == 0] = 1
    return sparse.identity(n, format="csr") - sparse.diags(1.0 / grau) @ a


def icp_nao_rigido(v: np.ndarray, f: np.ndarray, alvo: np.ndarray, ancoras: np.ndarray | None = None,
                   rigidez: tuple[float, ...] = (20.0, 8.0, 3.0, 1.0, 0.5), rodadas_por_rigidez: int = 3,
                   peso_ancora: float = 10.0, corte: float = 3.0, grupos: np.ndarray | None = None,
                   grupos_alvo: np.ndarray | None = None) -> tuple[np.ndarray, list[float]]:
    """Deforma a malha (v, f) até os pontos do alvo (m, 3). ancoras: os índices dos vértices que não saem do lugar.
    grupos (n,) e grupos_alvo (m,): cada vértice só procura o ponto mais perto entre os do mesmo grupo (a parte do corpo:
    o pé procura no pé do alvo, não na canela; DT-139); o grupo -1 não procura (fica pela forma e pelas âncoras).
    Devolve os vértices novos e a distância média ao alvo depois de cada rodada (dos vértices que procuram)."""
    unicos, inv = soldar(v)
    fu = inv[f]
    n = len(unicos)
    L = laplaciano(n, fu)
    LtL = (L.T @ L).tocsr()
    forma = L @ unicos  # a forma local de antes, que o laplaciano mantém
    if grupos is None:
        arvores = {0: (cKDTree(alvo), np.arange(len(alvo)))}
        gu = np.zeros(n, dtype=np.int64)
    else:
        gu = np.full(n, -1, dtype=np.int64)
        gu[inv] = grupos  # o vértice soldado fica com o grupo de um dos repetidos (os repetidos são da mesma parte)
        arvores = {}
        for g in np.unique(gu[gu >= 0]):
            sel = np.flatnonzero(grupos_alvo == g)
            if len(sel):
                arvores[int(g)] = (cKDTree(alvo[sel]), sel)
    x = unicos.copy()
    anc = np.zeros(n)
    if ancoras is not None and len(ancoras):
        anc[np.unique(inv[ancoras])] = peso_ancora

    def procurar(x):
        d = np.full(n, np.inf)
        k = np.zeros(n, dtype=np.int64)
        for g, (arv, sel) in arvores.items():
            m = gu == g
            if np.any(m):
                dd, kk = arv.query(x[m])
                d[m], k[m] = dd, sel[kk]
        return d, k
    historico = []
    for alfa in rigidez:
        for _ in range(rodadas_por_rigidez):
            d, k = procurar(x)
            lim = corte * max(float(np.median(d[np.isfinite(d)])), 1e-4)
            w = np.where(d <= lim, 1.0, 0.0)
            A = sparse.diags(w) + alfa * LtL + sparse.diags(anc)
            A = A.tocsc()
            novo = np.empty_like(x)
            for c in range(3):
                b = w * alvo[k, c] + alfa * (L.T @ forma[:, c]) + anc * unicos[:, c]
                novo[:, c] = spsolve(A, b)
            x = novo
            dd = procurar(x)[0]
            historico.append(float(dd[np.isfinite(dd)].mean()))
    return x[inv], historico


def amostrar_superficie(v: np.ndarray, f: np.ndarray, n: int, semente: int = 0) -> np.ndarray:
    """n pontos espalhados na superfície (pela área de cada triângulo)."""
    rng = np.random.default_rng(semente)
    area = np.linalg.norm(np.cross(v[f[:, 1]] - v[f[:, 0]], v[f[:, 2]] - v[f[:, 0]]), axis=1)
    t = rng.choice(len(f), n, p=area / area.sum())
    a = rng.random((n, 2))
    fora = a.sum(axis=1) > 1
    a[fora] = 1 - a[fora]
    return v[f[t, 0]] + (v[f[t, 1]] - v[f[t, 0]]) * a[:, :1] + (v[f[t, 2]] - v[f[t, 0]]) * a[:, 1:]
