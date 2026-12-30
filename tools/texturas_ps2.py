#!/usr/bin/env python3
"""As texturas do PS2 por regra (GP5, aprovado pelo usuário em 16/11/2026; a análise em
docs/pesquisas/2026-11-16_geracao_procedural_ps2.md): o chão e as paredes que repetem, feitos aqui por ruído com semente,
sem pacote de terceiros e sem a placa de vídeo. É uma fonte a mais ao lado do NanoBanana, do FLUX e do TRELLIS.2 (a
regra 11): a textura segue a linguagem visual do jogo (a regra 10, pelas cores que o usuário passa) e só vai para o
disco depois de aprovada (as regras 6 e 11).

    python tools/texturas_ps2.py <material> --saida <pasta> [--lado 128|256] [--bits 4|8] [--semente S]
                                 [--cores "#3b2a1a,#6b4f2f,#9c7a4a"] [--escala E]
    python tools/texturas_ps2.py --lista

O que sai em <pasta>:
  - <material>_<lado>_<bits>b_s<semente>.png: a textura com a paleta (16 cores para o PSMT4, 256 para o PSMT8), sem
    pontilhado (o ruído do pontilhado brilha no PS2 como no PS1); vira TIM2 por `ps1cli ps2 tm2 de-png`;
  - ..._lado_a_lado.png: a mesma 2 x 2, para ver a emenda (a regra 11);
  - ..._receita.json: o material, a semente, o lado, os bits, as cores e a medida da emenda (a regra 8: o catálogo diz
    o que foi gerado e como refazer).

A emenda: o ruído é periódico (a grade do ruído dá a volta no lado da textura), então a borda direita continua na
esquerda e a de baixo na de cima. A conferência mede a diferença entre as colunas que se tocam na emenda e compara com a
diferença média entre colunas vizinhas de dentro: a emenda tem de ficar na mesma faixa (razão até 1,6).

O sorteio é um hash próprio (não o random do numpy, que pode mudar de uma versão para outra): a mesma semente dá a mesma
textura byte a byte.
"""
from __future__ import annotations

import argparse
import json
import os
import sys

import numpy as np
from PIL import Image

# os materiais: a rampa de cores de partida (escuro para claro) e a receita; as cores podem vir do jogo (--cores)
MATERIAIS = {
    "terra":    {"cores": ["#2e2116", "#4a3522", "#6b4e31", "#8a6a45"], "escala": 4, "desc": "terra batida com manchas"},
    "cascalho": {"cores": ["#2b2a28", "#4d4a45", "#77726a", "#a39d93"], "escala": 10, "desc": "pedrinhas soltas (células)"},
    "asfalto":  {"cores": ["#1c1c1e", "#2c2c2f", "#3e3e42", "#55555a"], "escala": 16, "desc": "asfalto gasto com grão fino"},
    "musgo":    {"cores": ["#1d2a16", "#2f4422", "#4a6631", "#6d8a45"], "escala": 6, "desc": "musgo sobre pedra"},
    "madeira":  {"cores": ["#2a1b10", "#4a301b", "#6e4a2a", "#93683d"], "escala": 4, "desc": "tábuas com veio (4 por lado)"},
    "ferrugem": {"cores": ["#2a1a12", "#5a2e17", "#8a4a22", "#b0703a"], "escala": 6, "desc": "metal enferrujado em placas"},
    "concreto": {"cores": ["#3a3a38", "#575753", "#77766f", "#98968d"], "escala": 8, "desc": "concreto com poros"},
    "grama":    {"cores": ["#14200f", "#243a17", "#3a5a22", "#57782f"], "escala": 12, "desc": "grama rala com falhas de terra"},
    # (AQ, 20/11/2026) a areia da praia com as ondinhas que a água deixa (a escala é quantas ondinhas por lado)
    "areia":    {"cores": ["#6e6248", "#93845f", "#b5a57a", "#d2c39a"], "escala": 8, "desc": "areia da praia com ondinhas"},
}


# ------------------------------------------------------------------------------------------------ o ruído periódico
def _hash(ix: np.ndarray, iy: np.ndarray, semente: int) -> np.ndarray:
    """Um número de 0 a 1 para cada ponto (ix, iy) da grade, pela semente (hash inteiro de 32 bits, sem o random)."""
    h = (ix.astype(np.uint64) * np.uint64(0x8DA6B343) ^ iy.astype(np.uint64) * np.uint64(0xD8163841)
         ^ np.uint64((semente * 0xCB1AB31F) & 0xFFFFFFFF)) & np.uint64(0xFFFFFFFF)
    h ^= h >> np.uint64(15)
    h = (h * np.uint64(0x2C1B3C6D)) & np.uint64(0xFFFFFFFF)
    h ^= h >> np.uint64(12)
    h = (h * np.uint64(0x297A2D39)) & np.uint64(0xFFFFFFFF)
    h ^= h >> np.uint64(15)
    return (h & np.uint64(0xFFFFFF)).astype(np.float64) / float(0xFFFFFF)


def ruido(lado: int, semente: int, celulas: int, oitavas: int = 4, aspereza: float = 0.5) -> np.ndarray:
    """O ruído de valor em camadas, periódico no lado da textura: a camada o tem celulas * 2^o células por lado, e a
    célula n é a mesma que a 0 (a volta). Sai de 0 a 1."""
    y, x = np.mgrid[0:lado, 0:lado].astype(np.float64)
    soma = np.zeros((lado, lado))
    amp, total = 1.0, 0.0
    for o in range(oitavas):
        n = max(1, int(celulas * 2 ** o))
        fx, fy = x * n / lado, y * n / lado
        x0, y0 = np.floor(fx).astype(np.int64), np.floor(fy).astype(np.int64)
        tx, ty = fx - x0, fy - y0
        tx, ty = tx * tx * (3 - 2 * tx), ty * ty * (3 - 2 * ty)
        s = semente * 31 + o
        a = _hash(x0 % n, y0 % n, s)
        b = _hash((x0 + 1) % n, y0 % n, s)
        c = _hash(x0 % n, (y0 + 1) % n, s)
        d = _hash((x0 + 1) % n, (y0 + 1) % n, s)
        soma += amp * ((a * (1 - tx) + b * tx) * (1 - ty) + (c * (1 - tx) + d * tx) * ty)
        total += amp
        amp *= aspereza
    v = soma / total
    v -= v.min()
    return v / max(v.max(), 1e-9)


def celulas(lado: int, semente: int, n: int) -> tuple[np.ndarray, np.ndarray]:
    """As células de Worley periódicas: um ponto sorteado em cada uma das n x n células (com a volta). Devolve a
    distância ao ponto mais perto (0 a ~1, em células) e o número da célula dona (para dar um tom a cada pedra)."""
    y, x = np.mgrid[0:lado, 0:lado].astype(np.float64)
    fx, fy = x * n / lado, y * n / lado
    cx, cy = np.floor(fx).astype(np.int64), np.floor(fy).astype(np.int64)
    melhor = np.full((lado, lado), 9.0)
    dono = np.zeros((lado, lado), np.int64)
    for dy in (-1, 0, 1):
        for dx in (-1, 0, 1):
            gx, gy = cx + dx, cy + dy
            wx, wy = gx % n, gy % n
            px = gx + _hash(wx, wy, semente * 7 + 1)
            py = gy + _hash(wx, wy, semente * 7 + 2)
            d = np.sqrt((fx - px) ** 2 + (fy - py) ** 2)
            menor = d < melhor
            melhor = np.where(menor, d, melhor)
            dono = np.where(menor, wy * n + wx, dono)
    return melhor, dono


# ------------------------------------------------------------------------------------------------ os materiais
def _rampa(v: np.ndarray, cores: list[str]) -> np.ndarray:
    c = np.array([[int(h[1:3], 16), int(h[3:5], 16), int(h[5:7], 16)] for h in cores], np.float64)
    i = np.clip(v, 0, 1) * (len(c) - 1)
    k = np.floor(i).astype(int)
    k1 = np.minimum(k + 1, len(c) - 1)
    f = (i - k)[..., None]
    return c[k] * (1 - f) + c[k1] * f


def gerar(material: str, lado: int, semente: int, cores: list[str] | None = None, escala: int | None = None) -> np.ndarray:
    """A textura RGB (lado x lado x 3, de 0 a 255, float) do material, periódica nas duas direções."""
    if material not in MATERIAIS:
        raise ValueError(f"material desconhecido: {material} (veja --lista)")
    if lado not in (64, 128, 256):
        raise ValueError(f"o lado é 64, 128 ou 256 (pedido: {lado})")
    m = MATERIAIS[material]
    cores = cores or m["cores"]
    e = max(1, int(escala or m["escala"]))
    if material == "terra":
        v = 0.65 * ruido(lado, semente, e, 5, 0.55) + 0.35 * ruido(lado, semente + 1, e * 4, 3, 0.5)
    elif material == "cascalho":
        d, dono = celulas(lado, semente, e)
        tom = _hash(dono % e, dono // e, semente + 3)
        borda = np.clip(d * 1.6, 0, 1)
        v = np.clip(0.25 + 0.6 * tom - 0.45 * borda ** 2 + 0.15 * ruido(lado, semente + 4, e * 4, 2), 0, 1)
    elif material == "asfalto":
        v = 0.45 + 0.25 * ruido(lado, semente, 4, 3) + 0.3 * (ruido(lado, semente + 1, e * 4, 2, 0.7) - 0.5)
        v = np.clip(v, 0, 1)
    elif material == "musgo":
        pedra = ruido(lado, semente, e, 4)
        musgo = ruido(lado, semente + 1, e * 2, 4, 0.6)
        v = np.where(musgo > 0.45, 0.55 + 0.45 * musgo, 0.15 + 0.35 * pedra)
    elif material == "madeira":
        y, x = np.mgrid[0:lado, 0:lado].astype(np.float64)
        # as tábuas deslocadas meia tábua: a emenda de cima com a de baixo cai no meio de uma tábua só (com a junta na
        # borda da textura, cada lado da emenda era uma tábua diferente: a razão da emenda dava 13)
        meia = lado / (2 * e)
        tabua = (((y + meia) * e // lado) % e).astype(int)
        desloc = _hash(tabua, np.zeros_like(tabua), semente) * lado
        u = (x + desloc) % lado
        veio = 0.5 + 0.5 * np.sin((u / lado) * 2 * np.pi * 6 + 3 * ruido(lado, semente + 1, 3, 3))
        junta = (((y + meia) * e) % lado) < max(1, lado // 128) * e
        v = np.clip(0.25 + 0.5 * veio * (0.6 + 0.4 * _hash(tabua % e, np.ones_like(tabua), semente)), 0, 1)
        v = np.where(junta, 0.05, v)
    elif material == "ferrugem":
        placa = ruido(lado, semente, e, 3)
        manchas = ruido(lado, semente + 1, e * 2, 5, 0.6)
        v = np.clip(0.2 + 0.5 * manchas + 0.3 * (placa > 0.55), 0, 1)
    elif material == "concreto":
        base = ruido(lado, semente, e // 2 + 1, 4, 0.5)
        poro = ruido(lado, semente + 1, e * 8, 1) < 0.12
        v = np.where(poro, 0.1, 0.35 + 0.5 * base)
    elif material == "areia":
        # as ondinhas: um seno com um número inteiro de voltas por lado (a emenda fecha), entortado pelo ruído periódico
        # (as cristas não ficam retas) e com o lado de trás mais suave (a crista da ondinha de areia é assimétrica)
        y, x = np.mgrid[0:lado, 0:lado].astype(np.float64)
        torto = ruido(lado, semente, 2, 3, 0.5)
        fase = (y / lado) * e + 0.9 * torto
        onda = fase - np.floor(fase)
        crista = np.where(onda < 0.7, onda / 0.7, (1 - onda) / 0.3)
        grao = ruido(lado, semente + 1, e * 8, 2, 0.6)
        v = np.clip(0.2 + 0.55 * crista + 0.25 * grao, 0, 1)
    else:  # grama
        fios = ruido(lado, semente, e * 4, 2, 0.7)
        falha = ruido(lado, semente + 1, max(2, e // 3), 3) < 0.3
        v = np.where(falha, 0.15 + 0.2 * fios, 0.35 + 0.65 * fios)
    return _rampa(v, cores)


def quantizar(rgb: np.ndarray, bits: int) -> Image.Image:
    """A paleta do PS2: 16 cores (PSMT4) ou 256 (PSMT8), sem pontilhado."""
    if bits not in (4, 8):
        raise ValueError(f"os bits são 4 (16 cores) ou 8 (256 cores), não {bits}")
    img = Image.fromarray(np.clip(np.round(rgb), 0, 255).astype(np.uint8), "RGB")
    return img.quantize(colors=1 << bits, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE)


def emenda(img: Image.Image) -> dict:
    """A conferência da emenda (a regra 11): a diferença entre as colunas (e as linhas) que se tocam quando a textura
    repete, sobre a diferença média entre vizinhas de dentro. Até 1,6 = a emenda não aparece."""
    a = np.asarray(img.convert("RGB"), np.float64)
    dentro_x = np.abs(np.diff(a, axis=1)).mean()
    dentro_y = np.abs(np.diff(a, axis=0)).mean()
    borda_x = np.abs(a[:, 0] - a[:, -1]).mean()
    borda_y = np.abs(a[0, :] - a[-1, :]).mean()
    rx = borda_x / max(dentro_x, 1e-6)
    ry = borda_y / max(dentro_y, 1e-6)
    return {"razao_x": round(float(rx), 3), "razao_y": round(float(ry), 3), "ok": bool(rx <= 1.6 and ry <= 1.6)}


def salvar(material: str, pasta: str, lado: int = 128, bits: int = 8, semente: int = 1, cores: list[str] | None = None,
           escala: int | None = None) -> dict:
    os.makedirs(pasta, exist_ok=True)
    img = quantizar(gerar(material, lado, semente, cores, escala), bits)
    base = os.path.join(pasta, f"{material}_{lado}_{bits}b_s{semente}")
    img.save(base + ".png", optimize=True)
    rgb = img.convert("RGB")
    grade = Image.new("RGB", (lado * 2, lado * 2))
    for dy in (0, lado):
        for dx in (0, lado):
            grade.paste(rgb, (dx, dy))
    grade.save(base + "_lado_a_lado.png")
    e = emenda(img)
    receita = {"gerador": "tools/texturas_ps2.py", "material": material, "semente": semente, "lado": lado, "bits": bits,
               "cores": cores or MATERIAIS[material]["cores"], "escala": escala or MATERIAIS[material]["escala"],
               "cores_usadas": len(img.getcolors(maxcolors=1 << 16) or []), "emenda": e, "estado": "gerada (falta aprovar)"}
    with open(base + "_receita.json", "w", encoding="utf-8") as f:
        json.dump(receita, f, ensure_ascii=False, indent=2)
    receita["arquivo"] = base + ".png"
    return receita


def main() -> int:
    for f in (sys.stdout, sys.stderr):
        try:
            f.reconfigure(encoding="utf-8")
        except (AttributeError, ValueError):
            pass
    ap = argparse.ArgumentParser(description="As texturas do PS2 por regra (GP5)")
    ap.add_argument("material", nargs="?")
    ap.add_argument("--saida")
    ap.add_argument("--lado", type=int, default=128, choices=[64, 128, 256])
    ap.add_argument("--bits", type=int, default=8, choices=[4, 8])
    ap.add_argument("--semente", type=int, default=1)
    ap.add_argument("--cores", help="a rampa do escuro para o claro: \"#rrggbb,#rrggbb,...\" (as cores do jogo)")
    ap.add_argument("--escala", type=int, help="o tamanho do desenho (mais = mais miúdo)")
    ap.add_argument("--lista", action="store_true")
    a = ap.parse_args()
    if a.lista or not a.material:
        for n, m in MATERIAIS.items():
            print(f"{n}: {m['desc']}")
        return 0
    if not a.saida:
        ap.error("--saida é obrigatória")
    cores = [c.strip() for c in a.cores.split(",")] if a.cores else None
    if cores and not all(len(c) == 7 and c.startswith("#") for c in cores):
        ap.error("--cores: \"#rrggbb,#rrggbb,...\"")
    r = salvar(a.material, a.saida, a.lado, a.bits, a.semente, cores, a.escala)
    print(f"{'OK' if r['emenda']['ok'] else 'EMENDA APARECE'} {r['arquivo']}: {r['cores_usadas']} cores, emenda x {r['emenda']['razao_x']} "
          f"y {r['emenda']['razao_y']} (até 1,6)")
    return 0 if r["emenda"]["ok"] else 1


if __name__ == "__main__":
    sys.exit(main())
