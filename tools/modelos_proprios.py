#!/usr/bin/env python3
"""Os modelos próprios da biblioteca (30/10): feitos aqui, com código e texturas nossas, para o jogo poder ser vendido sem
o risco dos pacotes baixados sem licença (árvores, arbustos, capim, pedras, toras, fogueira, muro, cerca, cruz de túmulo).

    python tools/modelos_proprios.py <pasta_saida>
    ps1cli biblioteca importar <pasta_saida> --pacote Proprio --comercial sim --credito "feito na engine"

Cada modelo sai como OBJ + MTL + PNG (Y para cima, metros); o ps1cli corta, põe em pé e guarda na biblioteca. As texturas
são pixel art de 64x64 desenhada por ruído com semente fixa, em até 15 cores e o transparente (cabem na TIM de 4 bits do
PS1). Os cartões (folhas, capim) têm as duas faces (o PS1 desenha um lado só). Rodar de novo dá os mesmos arquivos.
"""
from __future__ import annotations

import math
import os
import random
import sys

import numpy as np
from PIL import Image

T = 64


# ------------------------------------------------------------------ texturas (pixel art por ruído, semente fixa)

def ruido(sem, escala, oitavas=3):
    rng = np.random.default_rng(sem)
    r = np.zeros((T, T))
    amp = 1.0
    for o in range(oitavas):
        n = max(2, int(escala * 2 ** o))
        g = rng.random((n + 1, n + 1))
        g[-1, :] = g[0, :]
        g[:, -1] = g[:, 0]  # repete sem costura
        y, x = np.mgrid[0:T, 0:T] * (n / T)
        x0, y0 = x.astype(int), y.astype(int)
        fx, fy = x - x0, y - y0
        fx, fy = fx * fx * (3 - 2 * fx), fy * fy * (3 - 2 * fy)
        a = g[y0, x0] * (1 - fx) + g[y0, x0 + 1] * fx
        b = g[y0 + 1, x0] * (1 - fx) + g[y0 + 1, x0 + 1] * fx
        r += (a * (1 - fy) + b * fy) * amp
        amp *= 0.5
    r -= r.min()
    return r / max(r.max(), 1e-6)


def paleta(v, cores):
    """v (0..1) -> as cores da rampa (escuro para claro)."""
    c = np.array(cores, dtype=np.float64)
    i = np.clip(v * (len(cores) - 1), 0, len(cores) - 1)
    k = np.floor(i).astype(int)
    k1 = np.minimum(k + 1, len(cores) - 1)
    f = (i - k)[..., None]
    return c[k] * (1 - f) + c[k1] * f


def gravar(nome, rgb, alfa, pasta):
    img = Image.fromarray(np.clip(rgb, 0, 255).astype(np.uint8), "RGB")
    q = img.quantize(colors=15, method=Image.MEDIANCUT, dither=Image.NONE).convert("RGB")
    a = np.asarray(q)
    rgba = np.dstack([a, np.where(alfa, 255, 0).astype(np.uint8)])
    Image.fromarray(rgba, "RGBA").save(os.path.join(pasta, nome + ".png"))


def tex_casca(pasta, nome, cores, sem):
    y, x = np.mgrid[0:T, 0:T]
    v = 0.55 * ruido(sem, 2) + 0.45 * (0.5 + 0.5 * np.sin(x * 0.9 + 3 * ruido(sem + 1, 3)))  # sulcos na vertical
    gravar(nome, paleta(v, cores), np.ones((T, T), bool), pasta)


def tex_folhas(pasta, nome, cores, sem, buracos=0.42):
    v = ruido(sem, 5, 3)
    a = ruido(sem + 7, 9, 2) > buracos
    gravar(nome, paleta(v, cores), a, pasta)


def tex_capim(pasta, nome, cores, sem):
    rng = random.Random(sem)
    a = np.zeros((T, T), bool)
    v = np.zeros((T, T))
    for _ in range(46):  # folhas finas de capim, da base para cima, um pouco tortas
        x0, alto, torto = rng.uniform(1, T - 2), rng.uniform(0.35, 1.0) * T, rng.uniform(-0.35, 0.35)
        for k in range(int(alto)):
            xx = int(x0 + torto * k * k / alto) % T
            yy = T - 1 - k
            a[yy, xx] = True
            v[yy, xx] = k / alto
    gravar(nome, paleta(v, cores), a, pasta)


def tex_pedra(pasta, nome, cores, sem, juntas=False):
    v = 0.7 * ruido(sem, 3) + 0.3 * ruido(sem + 3, 9)
    if juntas:  # o muro: pedras em fiadas com a argamassa escura entre elas
        y, x = np.mgrid[0:T, 0:T]
        fiada = y // 16
        desl = (fiada % 2) * 10
        borda = ((y % 16) < 2) | (((x + desl) % 21) < 2)
        v = np.where(borda, 0.05, 0.25 + 0.75 * v)
    gravar(nome, paleta(v, cores), np.ones((T, T), bool), pasta)


def tex_tabua(pasta, nome, cores, sem):
    y, x = np.mgrid[0:T, 0:T]
    veio = 0.5 + 0.5 * np.sin(y * 0.55 + 4 * ruido(sem, 2))
    v = 0.6 * veio + 0.4 * ruido(sem + 2, 6)
    v = np.where((x % 16) == 0, 0.0, v)  # a fresta entre as tábuas
    gravar(nome, paleta(v, cores), np.ones((T, T), bool), pasta)


def tex_tora(pasta, nome, cores_casca, cores_anel, sem):
    """Metade de cima a casca, metade de baixo os anéis do corte (a UV escolhe a metade)."""
    rgb = np.zeros((T, T, 3))
    y, x = np.mgrid[0:T, 0:T]
    casca = 0.55 * ruido(sem, 2) + 0.45 * (0.5 + 0.5 * np.sin(x * 0.9 + 3 * ruido(sem + 1, 3)))
    rgb[:] = paleta(casca, cores_casca)
    cx, cy = T / 2, T * 3 / 4
    d = np.hypot((x - cx) * 2, (y - cy) * 2) / (T / 2)
    anel = 0.5 + 0.5 * np.cos(d * 22 + 2 * ruido(sem + 5, 4))
    baixo = y >= T // 2
    rgb[baixo] = paleta(np.where(d > 0.92, 0.0, 0.3 + 0.6 * anel), cores_anel)[baixo]
    gravar(nome, rgb, np.ones((T, T), bool), pasta)


def tex_brasa(pasta, nome, sem):
    v = ruido(sem, 4)
    gravar(nome, paleta(v, [(30, 12, 6), (120, 30, 8), (220, 90, 20), (255, 190, 60)]), ruido(sem + 2, 6) > 0.25, pasta)


# ------------------------------------------------------------------ malhas

class Malha:
    def __init__(self):
        self.v, self.vt, self.f = [], [], []  # f: (material, [(iv, ivt) x3])

    def vert(self, p):
        self.v.append(p)
        return len(self.v)

    def uv(self, u, w):
        self.vt.append((u, w))
        return len(self.vt)

    def tri(self, mat, a, b, c, duas_faces=False):
        self.f.append((mat, [a, b, c]))
        if duas_faces:
            self.f.append((mat, [a, c, b]))

    def quad(self, mat, p, uvs, duas_faces=False):
        ids = [(self.vert(p[i]), self.uv(*uvs[i])) for i in range(4)]
        self.tri(mat, ids[0], ids[1], ids[2], duas_faces)
        self.tri(mat, ids[0], ids[2], ids[3], duas_faces)

    def gravar(self, pasta, nome, mats):
        with open(os.path.join(pasta, nome + ".mtl"), "w", encoding="utf-8") as m:
            for k in mats:
                m.write(f"newmtl {k}\nKd 1 1 1\nmap_Kd {k}.png\n\n")
        with open(os.path.join(pasta, nome + ".obj"), "w", encoding="utf-8") as o:
            o.write(f"# {nome}: modelo próprio da engine (tools/modelos_proprios.py)\nmtllib {nome}.mtl\n")
            for p in self.v:
                o.write("v %.4f %.4f %.4f\n" % p)
            for t in self.vt:
                o.write("vt %.4f %.4f\n" % t)
            atual = None
            for mat, f in self.f:
                if mat != atual:
                    o.write(f"usemtl {mat}\n")
                    atual = mat
                o.write("f " + " ".join(f"{a}/{b}" for a, b in f) + "\n")


def cilindro(m, mat, a, b, r0, r1, lados=6, v0=0.0, v1=1.0, tampa=False):
    """Um tronco de a até b (raios r0 e r1); a UV dá a volta em U e vai de v0 a v1 no comprimento."""
    a, b = np.array(a, float), np.array(b, float)
    eixo = b - a
    eixo /= np.linalg.norm(eixo)
    ref = np.array([1.0, 0, 0]) if abs(eixo[0]) < 0.9 else np.array([0, 0, 1.0])
    u = np.cross(eixo, ref)
    u /= np.linalg.norm(u)
    w = np.cross(eixo, u)
    anel = lambda c, r, k: tuple(c + r * (math.cos(2 * math.pi * k / lados) * u + math.sin(2 * math.pi * k / lados) * w))
    for k in range(lados):
        p = [anel(a, r0, k), anel(a, r0, k + 1), anel(b, r1, k + 1), anel(b, r1, k)]
        m.quad(mat, p, [(k / lados, v0), ((k + 1) / lados, v0), ((k + 1) / lados, v1), (k / lados, v1)])
    if tampa:  # o corte (a metade de baixo da textura da tora)
        for c, r, sinal in ((a, r0, -1), (b, r1, 1)):
            centro = (m.vert(tuple(c)), m.uv(0.5, 0.25))
            for k in range(lados):
                ang0, ang1 = 2 * math.pi * k / lados, 2 * math.pi * (k + 1) / lados
                p0 = (m.vert(anel(c, r, k)), m.uv(0.5 + 0.45 * math.cos(ang0), 0.25 + 0.22 * math.sin(ang0)))
                p1 = (m.vert(anel(c, r, k + 1)), m.uv(0.5 + 0.45 * math.cos(ang1), 0.25 + 0.22 * math.sin(ang1)))
                if sinal > 0:
                    m.tri(mat, centro, p0, p1)
                else:
                    m.tri(mat, centro, p1, p0)


def cartoes(m, mat, centro, larg, alto, n=3, giro=0.0):
    """n cartões cruzados em volta do eixo Y (folhas, capim), com as duas faces."""
    cx, cy, cz = centro
    for k in range(n):
        ang = giro + math.pi * k / n
        dx, dz = math.cos(ang) * larg / 2, math.sin(ang) * larg / 2
        p = [(cx - dx, cy, cz - dz), (cx + dx, cy, cz + dz), (cx + dx, cy + alto, cz + dz), (cx - dx, cy + alto, cz - dz)]
        m.quad(mat, p, [(0, 0), (1, 0), (1, 1), (0, 1)], duas_faces=True)


def pedra_forma(m, mat, centro, raio, rng, achatar=0.65, subdividir=True):
    """Um octaedro subdividido uma vez e amassado (uma pedra de 32 triângulos; sem subdividir, 8)."""
    base = [(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)]
    faces = [(0, 2, 4), (4, 2, 1), (1, 2, 5), (5, 2, 0), (4, 3, 0), (1, 3, 4), (5, 3, 1), (0, 3, 5)]
    pts = [np.array(p, float) for p in base]
    meio = {}

    def mid(i, j):
        k = (min(i, j), max(i, j))
        if k not in meio:
            p = pts[i] + pts[j]
            pts.append(p / np.linalg.norm(p))
            meio[k] = len(pts) - 1
        return meio[k]
    novas = [] if subdividir else list(faces)
    for a, b, c in (faces if subdividir else []):
        ab, bc, ca = mid(a, b), mid(b, c), mid(c, a)
        novas += [(a, ab, ca), (ab, b, bc), (ca, bc, c), (ab, bc, ca)]
    deform = [p * raio * rng.uniform(0.8, 1.15) * np.array([1, achatar, 1]) for p in pts]
    for a, b, c in novas:
        ids = []
        for i in (a, b, c):
            p = deform[i] + np.array(centro)
            p[1] = max(p[1], centro[1] - 0.05)  # a base afunda um pouco no chão
            ids.append((m.vert(tuple(p)), m.uv(0.5 + 0.5 * pts[i][0], 0.5 + 0.5 * pts[i][2])))
        m.tri(mat, *ids)


# ------------------------------------------------------------------ os modelos

CASCA = [(28, 22, 16), (52, 40, 28), (78, 62, 44), (104, 86, 62)]
CASCA_SECA = [(30, 30, 30), (58, 56, 52), (88, 84, 76), (122, 116, 104)]
FOLHA = [(14, 24, 12), (28, 46, 20), (46, 66, 28), (70, 88, 40)]
FOLHA_SECA = [(30, 22, 10), (62, 44, 18), (98, 72, 30), (130, 104, 52)]
CAPIM = [(34, 40, 18), (66, 72, 30), (110, 104, 48), (150, 138, 76)]
PEDRA = [(34, 34, 36), (62, 62, 64), (92, 90, 88), (124, 122, 116)]
TABUA = [(30, 20, 12), (64, 44, 26), (96, 70, 42), (124, 96, 62)]
ANEL = [(40, 26, 14), (120, 88, 52), (170, 132, 84), (196, 162, 108)]


def arvore_seca(pasta, nome, sem, altura):
    """O tronco e 4 ou 5 galhos sem ramos (cerca de 50 triângulos: as árvores do campo são muitas)."""
    rng = random.Random(sem)
    m = Malha()
    topo = (rng.uniform(-0.15, 0.15), altura * 0.62, rng.uniform(-0.15, 0.15))
    cilindro(m, "casca_seca", (0, 0, 0), topo, 0.22 * altura / 5, 0.1 * altura / 5, 6, 0, 2)

    def galho(a, direcao, comp, r, nivel):
        b = tuple(np.array(a) + np.array(direcao) * comp)
        cilindro(m, "casca_seca", a, b, r, r * 0.45, 4, 0, 1)
        if nivel > 0:
            for _ in range(2):
                d = np.array(direcao) + np.array([rng.uniform(-0.8, 0.8), rng.uniform(0.0, 0.6), rng.uniform(-0.8, 0.8)])
                galho(b, tuple(d / np.linalg.norm(d)), comp * 0.6, r * 0.5, nivel - 1)
    for k in range(rng.randint(3, 4)):
        ang = 2 * math.pi * k / 4 + rng.uniform(-0.4, 0.4)
        h = altura * rng.uniform(0.35, 0.6)
        d = np.array([math.cos(ang), rng.uniform(0.5, 1.0), math.sin(ang)])
        galho((topo[0] * h / topo[1], h, topo[2] * h / topo[1]), tuple(d / np.linalg.norm(d)), altura * 0.32, 0.06 * altura / 5, 0)
    galho(topo, (0.1, 1, 0.05), altura * 0.3, 0.08 * altura / 5, 0)
    m.gravar(pasta, nome, ["casca_seca"])


def arvore(pasta, nome, sem, altura, folha="folha"):
    rng = random.Random(sem)
    m = Malha()
    cilindro(m, "casca", (0, 0, 0), (0, altura * 0.55, 0), 0.18, 0.1, 6, 0, 2)
    for k in range(3):  # três tufos de copa (cartões cruzados) em alturas e lados diferentes
        c = (rng.uniform(-0.5, 0.5), altura * (0.4 + 0.18 * k), rng.uniform(-0.5, 0.5))
        cartoes(m, folha, c, altura * (0.62 - 0.12 * k), altura * (0.45 - 0.06 * k), 3, rng.uniform(0, 1))
    m.gravar(pasta, nome, ["casca", folha])


def arbusto(pasta, nome, sem, larg, alto, folha="folha"):
    m = Malha()
    cartoes(m, folha, (0, 0, 0), larg, alto, 3, random.Random(sem).uniform(0, 1))
    m.gravar(pasta, nome, [folha])


def capim(pasta, nome, sem, larg, alto):
    m = Malha()
    cartoes(m, "capim", (0, 0, 0), larg, alto, 3, random.Random(sem).uniform(0, 1))
    m.gravar(pasta, nome, ["capim"])


def pedras(pasta, nome, sem, n, raio):
    rng = random.Random(sem)
    m = Malha()
    for k in range(n):
        c = (rng.uniform(-raio, raio) * (k > 0), raio * 0.3, rng.uniform(-raio, raio) * (k > 0))
        pedra_forma(m, "pedra", c, raio * (1.0 if k == 0 else rng.uniform(0.4, 0.7)), rng, subdividir=n == 1)
    m.gravar(pasta, nome, ["pedra"])


def toras(pasta, nome, sem):
    rng = random.Random(sem)
    m = Malha()
    pos = [(-0.22, 0.16), (0.22, 0.16), (0.0, 0.46)]  # duas embaixo e uma em cima
    for x, y in pos:
        z = rng.uniform(-0.08, 0.08)
        cilindro(m, "tora", (x, y, -0.9 + z), (x, y, 0.9 + z), 0.16, 0.15, 6, 0, 0.5, tampa=True)
    m.gravar(pasta, nome, ["tora"])


def fogueira(pasta, nome, sem):
    rng = random.Random(sem)
    m = Malha()
    for k in range(8):  # a roda de pedras
        a = 2 * math.pi * k / 8
        pedra_forma(m, "pedra", (0.55 * math.cos(a), 0.06, 0.55 * math.sin(a)), 0.14, rng, 0.7, subdividir=False)
    for k in range(4):  # a cabana de lenha
        a = 2 * math.pi * k / 4 + 0.3
        cilindro(m, "tora", (0.38 * math.cos(a), 0.02, 0.38 * math.sin(a)), (0.03 * math.cos(a), 0.55, 0.03 * math.sin(a)), 0.05, 0.04, 4, 0, 0.5)
    m.quad("brasa", [(-0.3, 0.02, -0.3), (0.3, 0.02, -0.3), (0.3, 0.02, 0.3), (-0.3, 0.02, 0.3)], [(0, 0), (1, 0), (1, 1), (0, 1)], duas_faces=True)
    m.gravar(pasta, nome, ["pedra", "tora", "brasa"])


def muro(pasta, nome):
    m = Malha()
    w, h, d = 2.0, 1.0, 0.35
    x0, x1, z0, z1 = -w / 2, w / 2, -d / 2, d / 2
    m.quad("muro", [(x0, 0, z1), (x1, 0, z1), (x1, h, z1), (x0, h, z1)], [(0, 0), (1, 0), (1, 0.5), (0, 0.5)])
    m.quad("muro", [(x1, 0, z0), (x0, 0, z0), (x0, h, z0), (x1, h, z0)], [(0, 0), (1, 0), (1, 0.5), (0, 0.5)])
    m.quad("muro", [(x0, h, z1), (x1, h, z1), (x1, h, z0), (x0, h, z0)], [(0, 0.5), (1, 0.5), (1, 0.62), (0, 0.62)])
    m.quad("muro", [(x0, 0, z0), (x0, 0, z1), (x0, h, z1), (x0, h, z0)], [(0, 0), (0.18, 0), (0.18, 0.5), (0, 0.5)])
    m.quad("muro", [(x1, 0, z1), (x1, 0, z0), (x1, h, z0), (x1, h, z1)], [(0, 0), (0.18, 0), (0.18, 0.5), (0, 0.5)])
    m.gravar(pasta, nome, ["muro"])


def caixa(m, mat, a, b, uv_escala=1.0):
    (x0, y0, z0), (x1, y1, z1) = a, b
    def L(s):
        return [(0, 0), (s, 0), (s, uv_escala), (0, uv_escala)]
    m.quad(mat, [(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)], L(min(1, (x1 - x0))))
    m.quad(mat, [(x1, y0, z0), (x0, y0, z0), (x0, y1, z0), (x1, y1, z0)], L(min(1, (x1 - x0))))
    m.quad(mat, [(x0, y0, z0), (x0, y0, z1), (x0, y1, z1), (x0, y1, z0)], L(min(1, (z1 - z0))))
    m.quad(mat, [(x1, y0, z1), (x1, y0, z0), (x1, y1, z0), (x1, y1, z1)], L(min(1, (z1 - z0))))
    m.quad(mat, [(x0, y1, z1), (x1, y1, z1), (x1, y1, z0), (x0, y1, z0)], L(min(1, (x1 - x0))))


def cerca(pasta, nome):
    m = Malha()
    for x in (-0.95, 0.95):  # os dois mourões
        caixa(m, "tabua", (x - 0.06, 0, -0.06), (x + 0.06, 1.15, 0.06), 0.6)
    for y in (0.45, 0.9):  # as duas ripas
        caixa(m, "tabua", (-1.0, y - 0.07, -0.025), (1.0, y + 0.07, 0.025), 0.12)
    m.gravar(pasta, nome, ["tabua"])


def cruz(pasta, nome, sem):
    rng = random.Random(sem)
    m = Malha()
    pedra_forma(m, "terra", (0, 0.0, 0.5), 0.55, rng, 0.25)  # o monte de terra
    caixa(m, "tabua", (-0.04, 0, -0.04), (0.04, 1.0, 0.04), 0.5)
    caixa(m, "tabua", (-0.3, 0.62, -0.035), (0.3, 0.72, 0.035), 0.1)
    m.gravar(pasta, nome, ["terra", "tabua"])


def main():
    pasta = sys.argv[1] if len(sys.argv) > 1 else "modelos_proprios"
    os.makedirs(pasta, exist_ok=True)
    tex_casca(pasta, "casca", CASCA, 11)
    tex_casca(pasta, "casca_seca", CASCA_SECA, 12)
    tex_folhas(pasta, "folha", FOLHA, 13)
    tex_folhas(pasta, "folha_seca", FOLHA_SECA, 14, 0.48)
    tex_capim(pasta, "capim", CAPIM, 15)
    tex_pedra(pasta, "pedra", PEDRA, 16)
    tex_pedra(pasta, "terra", [(26, 20, 14), (48, 36, 24), (70, 54, 36), (90, 72, 50)], 17)
    tex_pedra(pasta, "muro", PEDRA, 18, juntas=True)
    tex_tabua(pasta, "tabua", TABUA, 19)
    tex_tora(pasta, "tora", CASCA, ANEL, 20)
    tex_brasa(pasta, "brasa", 21)
    for k, h in enumerate((5.5, 4.0, 6.5), 1):
        arvore_seca(pasta, f"arvore_seca_{k}", 100 + k, h)
    for k, h in enumerate((4.5, 3.2), 1):
        arvore(pasta, f"arvore_{k}", 200 + k, h)
    arvore(pasta, "arvore_outono", 210, 4.0, "folha_seca")
    arbusto(pasta, "arbusto_1", 300, 1.3, 0.9)
    arbusto(pasta, "arbusto_2", 301, 0.9, 0.6)
    arbusto(pasta, "arbusto_seco", 302, 1.1, 0.8, "folha_seca")
    capim(pasta, "capim_1", 400, 0.8, 0.55)
    capim(pasta, "capim_alto", 401, 1.0, 1.1)
    pedras(pasta, "pedra_1", 500, 1, 0.45)
    pedras(pasta, "pedras_grupo", 501, 4, 0.4)
    pedras(pasta, "rocha_grande", 502, 1, 1.1)
    toras(pasta, "toras", 600)
    fogueira(pasta, "fogueira", 700)
    muro(pasta, "muro_pedra")
    cerca(pasta, "cerca_madeira")
    cruz(pasta, "cruz_tumulo", 800)
    print("modelos próprios em", pasta)


if __name__ == "__main__":
    main()
