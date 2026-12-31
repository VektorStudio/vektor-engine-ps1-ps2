"""A textura do personagem (fase B e item 36e), código próprio:

1. o mapa dos texels: cada texel do atlas (o UV da malha base) sabe o triângulo e o ponto dele;
2. a projeção das vistas: em cada vista, a malha é posada pelos 32 pontos do quadro, o z-buffer diz o que a câmera vê, e
   cada texel visível pega a cor do pixel dele. O peso é o quanto a superfície olha para a câmera (o cosseno ao
   quadrado); um pixel de acessório (o fone, a lapela) quase não pesa;
3. o ganho de cada vista é igualado ao das outras (a mesma pele com o mesmo tom em todas, além da trava do branco do
   celular);
4. "tirar a luz" (delighting): a sombra grossa (a variação lenta do brilho dentro de cada parte do corpo) é dividida para
   fora; as listras e os detalhes, que variam rápido, ficam;
5. os texels que nenhuma vista viu são preenchidos pelos vizinhos, e os que só viram o acessório são apagados (inpaint.py);
6. a oclusão de ambiente assada no Blender (blender_ao.py), se ele estiver instalado, multiplicada de leve.
"""
from __future__ import annotations

import numpy as np
from scipy import ndimage

from . import esqueleto as E
from . import raster
from .malha_base import Malha, Parte
from .sessao import Vista, direcao_camera, projetar


def mapa_texels(m: Malha, lado: int) -> dict:
    """Para cada texel coberto: o triângulo, as baricêntricas e a parte."""
    xy = m.uv * lado
    ids, _, bar = raster.rasterizar(xy, np.zeros(len(m.v)), m.f, lado, lado)
    ys, xs = np.nonzero(ids >= 0)
    tri = ids[ys, xs]
    return {"ys": ys, "xs": xs, "tri": tri, "bar": bar[ys, xs], "parte": m.parte[m.f[tri, 0]], "lado": lado}


def _interp(vals: np.ndarray, f: np.ndarray, tri: np.ndarray, bar: np.ndarray) -> np.ndarray:
    return (vals[f[tri, 0]] * bar[:, :1] + vals[f[tri, 1]] * bar[:, 1:2] + vals[f[tri, 2]] * bar[:, 2:3])


def _bilinear(img: np.ndarray, xy: np.ndarray) -> np.ndarray:
    h, w = img.shape[:2]
    x = np.clip(xy[:, 0] - 0.5, 0, w - 1.001)
    y = np.clip(xy[:, 1] - 0.5, 0, h - 1.001)
    x0, y0 = x.astype(int), y.astype(int)
    fx, fy = (x - x0)[:, None], (y - y0)[:, None]
    i = img.astype(np.float64)
    return (i[y0, x0] * (1 - fx) * (1 - fy) + i[y0, x0 + 1] * fx * (1 - fy) + i[y0 + 1, x0] * (1 - fx) * fy + i[y0 + 1, x0 + 1] * fx * fy)


def projetar_vista(m: Malha, rest: np.ndarray, v: Vista, tm: dict, acessorio: np.ndarray | None = None,
                   tolerancia: float = 0.015) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """A cor (n, 3), o peso (n,) e o peso do acessório (n,) de cada texel do mapa, por esta vista."""
    g = E.rotacoes_globais(rest, v.pts_mundo)
    vp = E.posar(m.v, m.ossos, m.pesos, rest, g, v.pts_mundo)
    xy = projetar(v, vp)
    # a profundidade: menos a distância à câmera (o maior fica na frente)
    if v.focal > 0:
        cam = np.array([-v.tx, -v.ty, v.tz])
        prof = -np.linalg.norm(vp - cam, axis=1)
    else:
        prof = vp[:, 2]
    h, w = v.mascara.shape
    ids, zbuf, _ = raster.rasterizar(xy, prof, m.f, w, h)
    tri, bar = tm["tri"], tm["bar"]
    pt = _interp(vp, m.f, tri, bar)
    pxy = _interp(xy, m.f, tri, bar)
    pz = _interp(prof[:, None], m.f, tri, bar)[:, 0]
    nf, _ = raster.normais(vp, m.f)
    vc = direcao_camera(v, pt)
    cos = np.sum(nf[tri] * vc, axis=1)
    xi = np.clip(pxy[:, 0].astype(int), 0, w - 1)
    yi = np.clip(pxy[:, 1].astype(int), 0, h - 1)
    dentro = (pxy[:, 0] >= 0) & (pxy[:, 0] < w) & (pxy[:, 1] >= 0) & (pxy[:, 1] < h)
    visivel = dentro & (cos > 0.15) & (pz >= zbuf[yi, xi] - tolerancia) & v.mascara[yi, xi]
    # longe da borda da silhueta (a borda mistura o fundo)
    borda = ~ndimage.binary_erosion(v.mascara, iterations=2)
    visivel &= ~borda[yi, xi]
    peso = np.where(visivel, cos ** 2, 0.0)
    cor = np.zeros((len(tri), 3))
    cor[visivel] = _bilinear(v.imagem, pxy[visivel])
    acc = np.zeros(len(tri))
    if acessorio is not None:
        a = acessorio[yi, xi] & visivel
        acc[a] = peso[a]
        peso = np.where(a, peso * 0.02, peso)
    return cor, peso, acc


def _lum(c: np.ndarray) -> np.ndarray:
    return c @ np.array([0.299, 0.587, 0.114])


def juntar(cores: list[np.ndarray], pesos: list[np.ndarray]) -> tuple[np.ndarray, np.ndarray, list[float]]:
    """A média ponderada das vistas, com o ganho de cada vista igualado ao do conjunto (2 passadas)."""
    ganhos = [1.0] * len(cores)
    for _ in range(2):
        soma = sum(c * (p * g)[:, None] for c, p, g in zip(cores, pesos, ganhos))
        tot = sum(p for p in pesos)
        media = soma / np.maximum(tot, 1e-9)[:, None]
        lm = _lum(media)
        novos = []
        for c, p in zip(cores, pesos):
            forte = p > 0.3
            if forte.sum() < 30:
                novos.append(1.0)
                continue
            novos.append(float(np.clip(np.median(lm[forte] / np.maximum(_lum(c[forte]), 1.0)), 0.7, 1.4)))
        ganhos = novos
    soma = sum(c * (p * g)[:, None] for c, p, g in zip(cores, pesos, ganhos))
    tot = sum(p for p in pesos)
    return soma / np.maximum(tot, 1e-9)[:, None], tot, ganhos


def imagem_do_mapa(tm: dict, valores: np.ndarray, fundo: float = 0.0) -> np.ndarray:
    lado = tm["lado"]
    img = np.full((lado, lado) + valores.shape[1:], fundo, dtype=np.float64)
    img[tm["ys"], tm["xs"]] = valores
    return img


def tirar_luz(img: np.ndarray, tm: dict, sigma: float = 10.0, forca: float = 0.6) -> np.ndarray:
    """Divide a variação lenta do brilho (a sombra grossa) dentro de cada parte; as variações rápidas ficam."""
    lado = tm["lado"]
    parte = np.full((lado, lado), -1)
    parte[tm["ys"], tm["xs"]] = tm["parte"]
    out = img.copy()
    lum = _lum(img.reshape(-1, 3)).reshape(lado, lado)
    for p in np.unique(tm["parte"]):
        m = parte == p
        num = ndimage.gaussian_filter(np.where(m, lum, 0.0), sigma)
        den = ndimage.gaussian_filter(m.astype(float), sigma)
        lenta = num / np.maximum(den, 1e-6)
        alvo = float(np.median(lum[m]))
        fator = (alvo / np.maximum(lenta, 1.0)) ** forca
        out[m] = img[m] * fator[m][:, None]
    return np.clip(out, 0, 255)


def preencher_buracos(img: np.ndarray, conhecido: np.ndarray, tm: dict) -> np.ndarray:
    from .inpaint import difusao
    lado = tm["lado"]
    coberto = np.zeros((lado, lado), bool)
    coberto[tm["ys"], tm["xs"]] = True
    return difusao(img, coberto & ~conhecido, rodadas=60, valida=coberto)


def margem(img: np.ndarray, coberto: np.ndarray, px: int = 3) -> np.ndarray:
    """Estende as cores das partes alguns pixels para fora (o filtro da textura não puxa o preto do fundo do atlas)."""
    out = img.copy()
    feito = coberto.copy()
    for _ in range(px):
        viz = ndimage.binary_dilation(feito) & ~feito
        if not np.any(viz):
            break
        for c in range(img.shape[2]):
            soma = ndimage.uniform_filter(np.where(feito, out[..., c], 0.0), 3)
            cont = ndimage.uniform_filter(feito.astype(float), 3)
            out[..., c][viz] = soma[viz] / np.maximum(cont[viz], 1e-9)
        feito |= viz
    return out


# ------------------------------------------------------------------ a oclusão de ambiente pelo Blender (36e)

BLENDER_PADRAO = r"C:\Program Files\Blender Foundation\Blender 5.0\blender.exe"


def achar_blender() -> str | None:
    import os
    import shutil
    if os.path.isfile(BLENDER_PADRAO):
        return BLENDER_PADRAO
    return shutil.which("blender")


def gravar_obj(caminho: str, m: Malha) -> None:
    with open(caminho, "w", encoding="ascii") as fh:
        for p in m.v:
            fh.write(f"v {p[0]:.6f} {p[1]:.6f} {p[2]:.6f}\n")
        for t in m.uv:
            fh.write(f"vt {t[0]:.6f} {1 - t[1]:.6f}\n")  # o OBJ tem o v para cima
        for a, b, c in m.f + 1:
            fh.write(f"f {a}/{a} {b}/{b} {c}/{c}\n")


def oclusao_blender(m: Malha, lado: int, pasta_tmp: str, blender: str | None = None, limite_s: float = 600) -> np.ndarray | None:
    """A oclusão (lado, lado) em 0..1 assada pelo Cycles do Blender no UV da malha; None sem o Blender."""
    import os
    import subprocess
    blender = blender or achar_blender()
    if not blender:
        return None
    obj = os.path.join(pasta_tmp, "ao_malha.obj")
    png = os.path.join(pasta_tmp, "ao.png")
    gravar_obj(obj, m)
    script = os.path.join(os.path.dirname(os.path.abspath(__file__)), "blender_ao.py")
    r = subprocess.run([blender, "-b", "--factory-startup", "-P", script, "--", obj, png, str(lado)],
                       capture_output=True, text=True, timeout=limite_s, encoding="utf-8", errors="replace")
    if r.returncode != 0 or not os.path.isfile(png):
        raise RuntimeError("o Blender não assou a oclusão: " + (r.stderr or r.stdout)[-400:])
    from PIL import Image
    return np.asarray(Image.open(png).convert("L"), np.float64) / 255.0
