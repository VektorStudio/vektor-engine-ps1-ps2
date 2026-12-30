"""Textura do personagem pela projeção das ilustrações (frente e costas) na UV da malha low-poly.

    python tools/projetar.py <malha.npz> <frente.png> <costas.png> <saida.png> [lado]

- frente/costas: a figura em fundo branco, no mesmo quadro (A-pose), vista de frente e de costas.
- Cada texel recebe a cor da vista que o enxerga de frente (peso = cosseno^2, só se visível no z-buffer daquela vista).
- O alinhamento é por linha: a cada altura, as bordas de fora da silhueta da malha casam com as da ilustração
  (corrige o braço um pouco mais aberto da malha do Pixal3D).
- O que nenhuma vista vê bem (laterais) recebe a cor da malha do Pixal3D limpa pela paleta tirada da ilustração.
"""
import sys
from collections import deque

import numpy as np
from PIL import Image, ImageFilter
from scipy import ndimage

npz, f_frente, f_costas, saida = sys.argv[1:5]
LADO = int(sys.argv[5]) if len(sys.argv) > 5 else 512
d = np.load(npz)
V, T, UV, N, TEX = d["V"], d["T"], d["UV"], d["N"], d["tex"]
UVa = d["UVa"] if "UVa" in d else UV  # a UV da textura do Pixal3D
GRUPO = d["grupo"] if "grupo" in d else np.zeros(len(T), int)
TEX = TEX[::-1, :, :3]  # Blender guarda de baixo para cima


def fundo_ligado(a):
    claro = a.min(axis=2) > 232
    h, w = claro.shape
    lab, _ = ndimage.label(claro)
    bordas = set(np.unique(np.concatenate([lab[0], lab[-1], lab[:, 0], lab[:, -1]]))) - {0}
    return np.isin(lab, list(bordas))


def carregar(p):
    a = np.asarray(Image.open(p).convert("RGB")).astype(np.float32) / 255.0
    fig = ~fundo_ligado(a * 255)
    seguro = ndimage.binary_erosion(fig, iterations=5)  # tira o contorno preto da borda da silhueta
    # as linhas finas de dobra na roupa (abaixo do queixo) viram pontilhado na textura: troca pela cor do entorno,
    # um pouco mais escura (a dobra continua como sombra leve). Rosto e cabelo ficam intactos.
    ys = np.where(fig.any(1))[0]
    queixo = int(ys.min() + (ys.max() - ys.min()) * 0.20)
    lum = a.mean(2)
    entorno = np.stack([ndimage.median_filter(a[..., c], size=11) for c in range(3)], -1)
    linha = (lum < entorno.mean(2) - 0.12) & (entorno.mean(2) > 0.2) & fig
    linha[:queixo] = False
    linha_fina = linha & ~ndimage.binary_opening(linha, iterations=3)  # só o traço fino, não as áreas pretas
    a = np.where(linha_fina[..., None], entorno * 0.82, a)
    return a, fig, seguro


# ---------------------------------------------------------------- rasterização genérica (bbox + baricêntricas)
def raster(P2, vals, W, H, zbuf=None, z=None):
    """P2: (n,3,2) em pixels; vals: (n,3,k). Devolve imagem (H,W,k) e máscara; com z, faz z-buffer (menor = mais perto)."""
    k = vals.shape[2]
    out = np.zeros((H, W, k), np.float32)
    msk = np.zeros((H, W), bool)
    zb = np.full((H, W), np.inf, np.float32)
    for i in range(len(P2)):
        p = P2[i]
        x0, y0 = np.floor(p.min(0)).astype(int)
        x1, y1 = np.ceil(p.max(0)).astype(int)
        x0, y0 = max(x0, 0), max(y0, 0)
        x1, y1 = min(x1, W - 1), min(y1, H - 1)
        if x1 < x0 or y1 < y0:
            continue
        xs, ys = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
        (ax, ay), (bx, by), (cx, cy) = p
        den = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
        if abs(den) < 1e-12:
            continue
        l0 = ((by - cy) * (xs - cx) + (cx - bx) * (ys - cy)) / den
        l1 = ((cy - ay) * (xs - cx) + (ax - cx) * (ys - cy)) / den
        l2 = 1 - l0 - l1
        e = -1e-4
        dentro = (l0 >= e) & (l1 >= e) & (l2 >= e)
        if not dentro.any():
            continue
        lam = np.stack([l0, l1, l2], -1)
        v = lam @ vals[i]
        sl = (slice(y0, y1 + 1), slice(x0, x1 + 1))
        if z is not None:
            zz = lam @ z[i]
            melhor = dentro & (zz < zb[sl])
            zb[sl][melhor] = zz[melhor]
            out[sl][melhor] = v[melhor]
            msk[sl] |= melhor
        else:
            out[sl][dentro] = v[dentro]
            msk[sl] |= dentro
    return out, msk, zb


# ---------------------------------------------------------------- de que lado é a frente (o rosto: pele no alto da cabeça)
zmin, zmax = V[:, 2].min(), V[:, 2].max()
alt = zmax - zmin
LCAB = np.abs(V[V[:, 2] > zmax - alt * 0.13, 0]).max() * 1.05  # meia largura da cabeça
cent = V[T].mean(1)
uvc = UV.mean(1)
cor_face = TEX[np.clip(((1 - uvc[:, 1]) * TEX.shape[0]).astype(int), 0, TEX.shape[0] - 1),
               np.clip((uvc[:, 0] * TEX.shape[1]).astype(int), 0, TEX.shape[1] - 1)]
cabeca = (cent[:, 2] > zmax - alt * 0.12) & (cent[:, 2] < zmax - alt * 0.05)
pele = cabeca & (cor_face[:, 0] > 0.45) & (cor_face[:, 0] > cor_face[:, 2] + 0.05)
sinal = float(d["sinal"]) if "sinal" in d else (np.sign((N[pele, 1]).mean()) if pele.any() else -1.0)
print("frente da malha para", "+Y" if sinal > 0 else "-Y", "(triângulos de pele no rosto:", int(pele.sum()), ")")


def vista(img_path, olhar):
    """olhar = o lado (em Y) onde fica o observador: sinal = a frente."""
    a, fig, seguro = carregar(img_path)
    H, W = fig.shape
    ys, xs = np.where(fig)
    iy0, iy1 = ys.min(), ys.max()
    s = (iy1 - iy0) / alt
    # observador em y = olhar*inf; a direita da imagem: frente (-Y olha) => +X; costas => -X
    espelho = 1.0 if olhar < 0 else -1.0
    cx_img = (xs.min() + xs.max()) / 2

    def proj(P):
        u = cx_img + espelho * P[..., 0] * s
        v = iy0 + (zmax - P[..., 2]) * s
        return np.stack([u, v], -1)

    P2 = proj(V[T])
    prof = (V[T][..., 1] * olhar)[..., None]  # maior = mais perto do observador; o raster quer menor
    _, msk_m, zb = raster(P2, -prof, W, H, z=-prof[..., 0])
    # alinhamento por linha: bordas de fora da malha -> bordas de fora da ilustração
    esq_m = np.full(H, np.nan); dir_m = np.full(H, np.nan)
    esq_i = np.full(H, np.nan); dir_i = np.full(H, np.nan)
    for y in range(H):
        r = np.where(msk_m[y])[0]
        if len(r):
            esq_m[y], dir_m[y] = r.min(), r.max()
        r = np.where(fig[y])[0]
        if len(r):
            esq_i[y], dir_i[y] = r.min(), r.max()
    ok = ~np.isnan(esq_m) & ~np.isnan(esq_i) & ((dir_m - esq_m) > 3)
    esc = np.ones(H); des = np.zeros(H)
    esc[ok] = (dir_i[ok] - esq_i[ok]) / (dir_m[ok] - esq_m[ok])
    des[ok] = esq_i[ok] - esq_m[ok] * esc[ok]
    # suaviza ao longo da altura
    yy = np.arange(H)
    if ok.sum() > 10:
        esc = np.interp(yy, yy[ok], ndimage.median_filter(esc[ok], 15))
        des = np.interp(yy, yy[ok], ndimage.median_filter(des[ok], 15))
    return dict(a=a, seguro=seguro, proj=proj, zb=zb, esc=esc, des=des, olhar=olhar, H=H, W=W)


vF = vista(f_frente, sinal)
vC = vista(f_costas, -sinal)

# ---------------------------------------------------------------- texels: posição 3D e normal
L = LADO
UVp = np.stack([UV[..., 0] * L, (1 - UV[..., 1]) * L], -1)
vals = np.concatenate([V[T], np.repeat(N[:, None, :], 3, 1), UVa], -1)
# onde a frente (ou as costas) se sobrepõe na UV plana, fica a superfície que a vista daquele grupo enxerga
lado = np.where(np.isin(GRUPO, [0, 2]), sinal, np.where(np.isin(GRUPO, [1, 3]), -sinal, 0.0))
prio = -(V[T][..., 1] * lado[:, None])
pos_n, msk_t, _ = raster(UVp, vals, L, L, z=prio)
P = pos_n[..., :3]; Nn = pos_n[..., 3:6]; UVold = pos_n[..., 6:8]
print("texels cobertos:", int(msk_t.sum()))


def amostrar(v):
    uvx = v["proj"](P)
    y = np.clip(uvx[..., 1], 0, v["H"] - 1)
    yi = y.astype(int)
    x = uvx[..., 0] * v["esc"][yi] + v["des"][yi]
    xi = np.clip(x.astype(int), 0, v["W"] - 1)
    # z-buffer: o texel está na superfície mais perto daquela vista?
    # (o z-buffer foi feito antes do ajuste por linha, então usa a posição sem ajuste)
    xr = np.clip(uvx[..., 0].astype(int), 0, v["W"] - 1)
    prof = -(P[..., 1] * v["olhar"])
    visivel = np.abs(prof - v["zb"][yi, xr]) < 0.012
    cos = np.clip(Nn[..., 1] * v["olhar"], 0, 1)
    # na cabeça, só o que está bem de frente (o lado da cabeça é cabelo; a projeção rasante borra o rosto)
    zt_ = (P[..., 2] - zmin) / alt
    lado_cab = (zt_ > 0.80) & (np.abs(Nn[..., 0]) > 0.62) & (np.abs(P[..., 0]) < LCAB)
    peso = np.where(visivel & v["seguro"][yi, xi] & ~lado_cab, np.clip((cos - 0.2) / 0.35, 0, 1) ** 1.5, 0)
    return v["a"][yi, xi], peso


cF, wF = amostrar(vF)
cC, wC = amostrar(vC)

# ---------------------------------------------------------------- reserva: a cor do Pixal3D na paleta da ilustração
a, fig, seguro = carregar(f_frente)
px = a[seguro]
lum = px.mean(1)
pal = {
    "terno": np.median(px[(px[:, 1] > px[:, 0]) & (px[:, 1] > px[:, 2] + 0.03) & (lum > 0.25)], 0),
    "pele": np.median(px[(lum > 0.6) & (px[:, 0] >= px[:, 2])], 0),
    "preto": np.median(px[lum < 0.12], 0),
}
print("paleta:", {k: (v * 255).astype(int).tolist() for k, v in pal.items()})
TEXf = np.asarray(Image.fromarray((TEX * 255).clip(0, 255).astype(np.uint8)).filter(ImageFilter.MedianFilter(7))).astype(np.float32) / 255
th, tw = TEXf.shape[:2]
tex = TEXf[np.clip(((1 - UVold[..., 1]) * th).astype(int), 0, th - 1), np.clip((UVold[..., 0] * tw).astype(int), 0, tw - 1)]
tl = tex.mean(2)
classe = np.where((tex[..., 0] > tex[..., 2] + 0.06) & (tl > 0.35), 1,          # pele
                  np.where((tex[..., 1] >= tex[..., 0] - 0.02) & (tex[..., 1] > tex[..., 2] + 0.01) & (tl > 0.07), 0, 2))
classe = ndimage.median_filter(classe, 5)
# a altura manda: cabelo e sapato são pretos; a pele só nas mãos e no rosto
zt = (P[..., 2] - zmin) / alt
cores = np.stack([pal["terno"], pal["pele"], pal["preto"]])
# as laterais pela regra do corpo (a cor do Pixal3D é manchada): terno por padrão; preto no sapato e no cabelo;
# pele só onde o Pixal3D diz pele nas mãos, no pescoço e nas orelhas
xr = np.abs(P[..., 0]) / np.abs(V[:, 0]).max()
reserva = np.broadcast_to(pal["terno"], P.shape).copy()
pele_px = classe == 1
reserva[pele_px & ((xr > 0.62) | ((zt > 0.80) & (zt < 0.90)))] = pal["pele"]
reserva[zt < 0.055] = pal["preto"]
reserva[(zt > 0.872) & ~(pele_px & (Nn[..., 1] * sinal > 0.3))] = pal["preto"]  # o lado e o alto da cabeça: cabelo
# o pescoço (do colarinho ao queixo) é pele dos lados; só a nuca, em cima, tem cabelo
pesc = (zt > 0.795) & (zt <= 0.872) & (np.abs(P[..., 0]) < LCAB * 0.8)
reserva[pesc] = pal["pele"]
reserva[pesc & (Nn[..., 1] * sinal < -0.35) & (zt > 0.84)] = pal["preto"]
# lateral da cabeça: maxilar e pescoço em pele, acima disso cabelo (o desenho cobre as orelhas)
lado_c = (zt > 0.80) & (np.abs(Nn[..., 0]) > 0.62) & (np.abs(P[..., 0]) < LCAB)
reserva[lado_c] = np.where((zt[lado_c] < 0.872)[:, None], pal["pele"], pal["preto"])
w = wF + wC
cor = (cF * wF[..., None] + cC * wC[..., None] + reserva * np.clip(1 - w, 0, 1)[..., None]) / np.maximum(w, 1)[..., None]
cor = np.where(msk_t[..., None], cor, 0)
# estende a cor 4 texels para fora das ilhas (sem costura no filtro e no mip)
for _ in range(4):
    viz = ndimage.grey_dilation(msk_t.astype(np.uint8), size=3).astype(bool) & ~msk_t
    soma = sum(np.roll(np.roll(cor * msk_t[..., None], dy, 0), dx, 1) for dy in (-1, 0, 1) for dx in (-1, 0, 1))
    cnt = sum(np.roll(np.roll(msk_t, dy, 0), dx, 1) for dy in (-1, 0, 1) for dx in (-1, 0, 1))
    cor[viz] = soma[viz] / np.maximum(cnt[viz], 1)[:, None]
    msk_t = msk_t | viz
Image.fromarray((cor * 255).clip(0, 255).astype(np.uint8)).save(saida)
print("cobertura: frente", float((wF > 0.5).sum() / msk_t.sum()), "costas", float((wC > 0.5).sum() / msk_t.sum()))
print("[PROJETAR OK]", saida)
np.save(saida + ".zt.npy", np.where(msk_t, zt, -1).astype(np.float32))  # a altura de cada texel (o acabamento usa)
