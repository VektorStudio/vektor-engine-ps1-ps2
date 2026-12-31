"""A grade de caneta no rosto (item 36g), código próprio com o SciPy (a mesma ideia do goodFeaturesToTrack do OpenCV):

1. os riscos: o "chapéu preto" (o fechamento da imagem menos ela) acende as linhas finas e escuras sobre a pele;
2. as interseções: o menor autovalor do tensor de estrutura (Shi-Tomasi) é alto onde duas linhas se cruzam e baixo ao
   longo de uma linha só; os máximos locais acima de um limiar são as interseções;
3. a grade: as duas direções das linhas saem dos vizinhos mais perto, e cada interseção ganha a coluna e a linha dela
   (i, j), andando de vizinho em vizinho;
4. as expressões: a mesma interseção (i, j) em cada foto dá o quanto a pele andou (o sorriso estica, a boca abre).

A máscara dos riscos também serve para apagar a grade da textura (inpaint.py), a não ser no "Debug Wireframe Skin".
"""
from __future__ import annotations

import numpy as np
from scipy import ndimage
from scipy.spatial import cKDTree


def cinza(img: np.ndarray) -> np.ndarray:
    return img[..., :3].astype(np.float64) @ np.array([0.299, 0.587, 0.114])


def riscos(img: np.ndarray, largura_px: int = 7, limiar: float | None = None) -> tuple[np.ndarray, np.ndarray]:
    """O chapéu preto (as linhas finas e escuras ficam claras) e a máscara dos riscos."""
    g = cinza(img)
    bh = ndimage.grey_closing(g, size=(largura_px, largura_px)) - g
    if limiar is None:
        limiar = max(12.0, float(np.quantile(bh, 0.97)) * 0.5)
    m = bh > limiar
    return bh, ndimage.binary_dilation(m, iterations=1)


def intersecoes(img: np.ndarray, passo_px: float | None = None, sigma: float = 2.0, relativo: float = 0.15) -> np.ndarray:
    """As interseções da grade (n, 2) em pixels (x, y), pelos cantos de Shi-Tomasi no chapéu preto."""
    bh, _ = riscos(img)
    gx = ndimage.sobel(bh, axis=1)
    gy = ndimage.sobel(bh, axis=0)
    jxx = ndimage.gaussian_filter(gx * gx, sigma)
    jyy = ndimage.gaussian_filter(gy * gy, sigma)
    jxy = ndimage.gaussian_filter(gx * gy, sigma)
    tr = jxx + jyy
    det = jxx * jyy - jxy * jxy
    menor = tr / 2 - np.sqrt(np.maximum(tr * tr / 4 - det, 0))
    viz = int(max(5, (passo_px or 20) * 0.45))
    pico = (menor == ndimage.maximum_filter(menor, size=viz)) & (menor > relativo * menor.max())
    ys, xs = np.nonzero(pico)
    if len(xs) == 0:
        return np.zeros((0, 2))
    # os platôs dão vários picos colados: fica o mais forte de cada grupo
    ordem = np.argsort(-menor[ys, xs])
    ficam: list[int] = []
    for i in ordem:
        if all((xs[i] - xs[k]) ** 2 + (ys[i] - ys[k]) ** 2 > (viz * 0.6) ** 2 for k in ficam):
            ficam.append(int(i))
    xs, ys = xs[ficam], ys[ficam]
    # o centro de massa do canto em volta do pico (meio pixel de precisão)
    pts = []
    for x, y in zip(xs, ys):
        y0, y1 = max(y - 2, 0), min(y + 3, menor.shape[0])
        x0, x1 = max(x - 2, 0), min(x + 3, menor.shape[1])
        w = menor[y0:y1, x0:x1]
        yy, xx = np.mgrid[y0:y1, x0:x1]
        pts.append((float((xx * w).sum() / w.sum()), float((yy * w).sum() / w.sum())))
    return refinar(bh, np.array(pts), max(3, int((passo_px or 20) * 0.3)))


def refinar(bh: np.ndarray, pts: np.ndarray, raio: int, voltas: int = 6) -> np.ndarray:
    """A interseção com fração de pixel (DT-136: o deslocamento da grade vira o morph, e meio pixel de erro é ~0,3 mm),
    a mesma ideia do cornerSubPix do OpenCV: na janela em volta, o gradiente g de cada pixel p é perpendicular à borda
    do risco que passa por ele, então o ponto q procurado cumpre gᵀ(q - p) = 0 para todos; os mínimos quadrados dão q.
    As duas bordas de cada risco puxam para lados opostos e o resultado cai no meio dele: o cruzamento dos riscos.
    O ponto que andaria mais do que meia janela (a janela sem cruzamento) fica onde estava."""
    if len(pts) == 0:
        return pts
    g = ndimage.gaussian_filter(bh, 1.0)
    gx = ndimage.sobel(g, axis=1)
    gy = ndimage.sobel(g, axis=0)
    h, w = bh.shape
    yy, xx = np.mgrid[-raio:raio + 1, -raio:raio + 1]
    peso_janela = np.exp(-(xx ** 2 + yy ** 2) / (2 * (raio * 0.6) ** 2))
    out = pts.copy()
    for i, p0 in enumerate(pts):
        q = p0.copy()
        for _ in range(voltas):
            cx, cy = int(round(q[0])), int(round(q[1]))
            if cx - raio < 0 or cy - raio < 0 or cx + raio >= w or cy + raio >= h:
                break
            sx = gx[cy - raio:cy + raio + 1, cx - raio:cx + raio + 1]
            sy = gy[cy - raio:cy + raio + 1, cx - raio:cx + raio + 1]
            a11 = (peso_janela * sx * sx).sum()
            a12 = (peso_janela * sx * sy).sum()
            a22 = (peso_janela * sy * sy).sum()
            px, py = xx + cx, yy + cy
            b1 = (peso_janela * (sx * sx * px + sx * sy * py)).sum()
            b2 = (peso_janela * (sx * sy * px + sy * sy * py)).sum()
            det = a11 * a22 - a12 * a12
            if det <= 1e-9 * max(a11 * a22, 1e-30):
                break
            novo = np.array([(a22 * b1 - a12 * b2) / det, (a11 * b2 - a12 * b1) / det])
            if np.linalg.norm(novo - p0) > raio * 0.5:
                q = p0
                break
            if np.linalg.norm(novo - q) < 0.01:
                q = novo
                break
            q = novo
        out[i] = q
    return out


def organizar(pts: np.ndarray) -> tuple[dict[tuple[int, int], int], np.ndarray, np.ndarray]:
    """Dá a cada interseção a sua (coluna, linha) na grade. Devolve o dicionário (i, j) -> índice do ponto e as duas
    direções (os vetores de um passo da grade)."""
    if len(pts) < 5:
        return {}, np.zeros(2), np.zeros(2)
    arv = cKDTree(pts)
    d, k = arv.query(pts, 5)
    vet = (pts[k[:, 1:]] - pts[:, None, :]).reshape(-1, 2)
    passo = float(np.median(d[:, 1]))
    vet = vet[np.linalg.norm(vet, axis=1) < 1.5 * passo]
    # as direções: o ângulo dobrado (a reta não tem sentido) e as duas famílias, a 90° uma da outra
    ang = np.mod(np.arctan2(vet[:, 1], vet[:, 0]), np.pi)
    h, b = np.histogram(ang, bins=36, range=(0, np.pi))
    a1 = (b[np.argmax(h)] + b[np.argmax(h) + 1]) / 2
    a2 = np.mod(a1 + np.pi / 2, np.pi)

    def media(a):
        sel = np.abs(np.angle(np.exp(1j * (ang - a)))) < np.radians(20)
        vv = vet[sel]
        vv = np.where((vv @ np.array([np.cos(a), np.sin(a)]))[:, None] < 0, -vv, vv)
        return vv.mean(axis=0) if len(vv) else passo * np.array([np.cos(a), np.sin(a)])
    u, v = media(a1), media(a2)
    if abs(u[0]) < abs(v[0]):
        u, v = v, u  # u: a direção mais horizontal (as colunas); v: a mais vertical (as linhas)
    if u[0] < 0:
        u = -u
    if v[1] < 0:
        v = -v
    # anda de vizinho em vizinho a partir do ponto mais perto do meio
    inicio = int(np.argmin(np.linalg.norm(pts - pts.mean(axis=0), axis=1)))
    idx = {(0, 0): inicio}
    onde = {inicio: (0, 0)}
    fila = [inicio]
    while fila:
        a = fila.pop(0)
        ia, ja = onde[a]
        for di, dj, dv in ((1, 0, u), (-1, 0, -u), (0, 1, v), (0, -1, -v)):
            alvo = pts[a] + dv
            dd, kk = arv.query(alvo)
            if dd > 0.35 * passo or kk in onde or (ia + di, ja + dj) in idx:
                continue
            idx[(ia + di, ja + dj)] = int(kk)
            onde[int(kk)] = (ia + di, ja + dj)
            fila.append(int(kk))
    return idx, u, v


def comparar(neutro: np.ndarray, outra: np.ndarray, idx_n: dict, idx_o: dict) -> dict:
    """O quanto cada interseção andou da foto neutra para a outra (alinhadas pela média dos pontos em comum)."""
    # a organização de cada foto começa no ponto mais perto do meio dela: o (0, 0) pode cair noutra interseção.
    # O deslocamento de índices certo é o que deixa os pontos em comum mais perto.
    melhor, desl = None, (0, 0)
    for di in range(-3, 4):
        for dj in range(-3, 4):
            c = [k for k in idx_n if (k[0] + di, k[1] + dj) in idx_o]
            if len(c) < 4:
                continue
            e = float(np.median([np.linalg.norm(neutro[idx_n[k]] - outra[idx_o[(k[0] + di, k[1] + dj)]]) for k in c]))
            if melhor is None or e < melhor:
                melhor, desl = e, (di, dj)
    idx_o = {(i - desl[0], j - desl[1]): p for (i, j), p in idx_o.items()}
    comum = sorted(set(idx_n) & set(idx_o))
    if not comum:
        return {"pontos": 0}
    a = np.array([neutro[idx_n[c]] for c in comum])
    b = np.array([outra[idx_o[c]] for c in comum])
    # o mesmo (0, 0) nas duas: a organização pode começar num ponto diferente; o deslocamento médio tira isso
    d = b - a
    desloc = d - np.median(d, axis=0)
    return {"pontos": len(comum), "media_px": float(np.linalg.norm(desloc, axis=1).mean()),
            "maximo_px": float(np.linalg.norm(desloc, axis=1).max()),
            "por_ponto": {f"{i},{j}": [float(x) for x in dv] for (i, j), dv in zip(comum, desloc)}}
