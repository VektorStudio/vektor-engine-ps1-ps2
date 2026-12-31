"""O rosto riscado do Modelo 3D exato (05/11/2026): riscos de caneta (o pincel cirúrgico) num lado do rosto dão ao COLMAP
e ao OpenMVS os pontos que a pele lisa não tem; depois eles saem da textura, e o lado limpo pode copiar a forma do riscado.

1. **Apagar os riscos das fotos da textura** (apagar_riscos): depois que a malha está feita (o OpenMVS já usou os riscos
   na nuvem densa), as fotos que vão pintar a malha (denso/images) perdem os riscos dentro da caixa do rosto. A caixa vem
   dos pontos do rosto do MediaPipe (o recorte_pessoa.py --rostos); os riscos e o preenchimento são os da grade de caneta
   do item 36g (grade.riscos e inpaint.preencher), já provados no outro caminho do Modelo 3D.
2. **Espelhar a forma da cabeça** (simetrizar_cabeca): na malha de pé (a frente em +Z, Y para cima), o plano do meio da
   cabeça é achado pela própria malha (o espelho que mais casa a cabeça com ela mesma) e os vértices do lado limpo vão
   para a superfície espelhada do lado riscado. A malha não muda de forma (os mesmos vértices, as mesmas faces e a mesma
   UV): sem rachadura no pescoço, que entra aos poucos (do pescoço até 5 cm acima, o peso vai de 0 a 1).

O lado é o da pessoa: o "esquerdo" é a esquerda dela (+X na malha de pé, que olha para +Z). O limite: um vértice do lado
limpo que a reconstrução jogou para o outro lado do plano do meio conta como do lado riscado e não é corrigido.
"""
from __future__ import annotations

import json
import os
import subprocess

import numpy as np

LADOS = ("esquerdo", "direito")


def caixas_do_rosto(img_dir: str, python: str, recorte_py: str) -> dict:
    """{foto: [x0, y0, x1, y1] ou None} pelo recorte_pessoa.py --rostos (no Python que tem o MediaPipe)."""
    r = subprocess.run([python, "-I", recorte_py, "--entrada", img_dir, "--rostos"], capture_output=True, text=True,
                       encoding="utf-8", errors="replace", timeout=1800)
    linhas = [l for l in r.stdout.splitlines() if l.startswith("{")]
    if r.returncode != 0 or not linhas:
        raise RuntimeError("a caixa do rosto falhou: " + (r.stderr.strip().splitlines() or ["sem saída"])[-1])
    return json.loads(linhas[-1])


def cor_da_caneta(rgb: np.ndarray) -> np.ndarray:
    """Os pixels da cor da caneta cirúrgica (violeta ou azul: o matiz de 200° a 320°, com cor de verdade). A pele, a
    sobrancelha (marrom, preta), o olho e a boca (vermelha) ficam fora: sem isto, o chapéu preto apagaria os traços do rosto."""
    f = rgb.astype(np.float64) / 255.0
    r, g, b = f[..., 0], f[..., 1], f[..., 2]
    mx, mn = f.max(-1), f.min(-1)
    c = mx - mn
    h = np.zeros_like(mx)
    ok = c > 1e-6
    rr = ok & (mx == r)
    gg = ok & (mx == g) & ~rr
    bb = ok & ~rr & ~gg
    h[rr] = ((g[rr] - b[rr]) / c[rr]) % 6
    h[gg] = (b[gg] - r[gg]) / c[gg] + 2
    h[bb] = (r[bb] - g[bb]) / c[bb] + 4
    h *= 60.0
    sat = np.where(mx > 1e-6, c / np.maximum(mx, 1e-6), 0)
    return (h >= 200) & (h <= 320) & (sat > 0.18) & (c > 0.06)


def apagar_riscos_na_caixa(img: np.ndarray, caixa: list[int], largura_px: int = 7) -> tuple[np.ndarray, int, str]:
    """Apaga os riscos de caneta (finos, escuros e da cor da caneta: violeta ou azul) dentro da caixa do rosto. Devolve
    (a foto, os pixels apagados, o método)."""
    from scipy import ndimage

    from . import grade as GR
    from . import inpaint as IP

    x0, y0, x1, y1 = caixa
    pedaco = np.ascontiguousarray(img[y0:y1, x0:x1])
    _, fino = GR.riscos(pedaco, largura_px=largura_px)
    # o risco: fino e escuro (o chapéu preto da grade de caneta) E da cor da caneta; alargado de 2 px para levar a borda
    # borrada da tinta (sem isso, o violeta da borda volta no preenchimento)
    m = ndimage.binary_dilation(fino & cor_da_caneta(pedaco), iterations=2)
    if not m.any():
        return img, 0, "nada"
    novo, met = IP.preencher(pedaco, m)
    out = img.copy()
    # só os pixels do risco mudam (o LaMa devolve a imagem inteira refeita; o resto do rosto fica como a foto)
    out[y0:y1, x0:x1] = np.where(m[..., None], np.asarray(novo, np.uint8), pedaco)
    return out, int(m.sum()), met


def apagar_riscos(img_dir: str, caixas: dict, largura_px: int = 7) -> dict:
    """Apaga os riscos do rosto em cada foto de [img_dir] que tem caixa (grava por cima). Devolve o resumo."""
    from PIL import Image

    fotos, pixels, metodos = 0, 0, set()
    for nome, cx in caixas.items():
        if not cx:
            continue
        caminho = os.path.join(img_dir, nome)
        if not os.path.exists(caminho):
            continue
        with Image.open(caminho) as im:
            modo = im.mode
            img = np.asarray(im.convert("RGB"))
        novo, n, met = apagar_riscos_na_caixa(img, cx, largura_px)
        if n:
            out = Image.fromarray(novo)
            if modo != "RGB":
                out = out.convert(modo)
            if caminho.lower().endswith((".jpg", ".jpeg")):
                out.save(caminho, quality=95)
            else:
                out.save(caminho)
            fotos += 1
            pixels += n
            metodos.add(met)
    return {"fotos_com_rosto": sum(1 for c in caixas.values() if c), "fotos_apagadas": fotos, "pixels_apagados": pixels,
            "metodo": sorted(metodos)}


def _espelho(p: np.ndarray, x0: float, ang: float) -> np.ndarray:
    """O espelho dos pontos pelo plano vertical que passa em x = x0 (no Z do meio) com a normal girada [ang] em volta de Y."""
    n = np.array([np.cos(ang), 0.0, -np.sin(ang)])
    d = (p - np.array([x0, 0.0, 0.0])) @ n
    return p - 2 * d[:, None] * n[None, :]


def plano_da_cabeca(cab: np.ndarray, passos: int = 2) -> tuple[float, float, float]:
    """O plano do meio da cabeça: (x0, o giro em radianos, o erro médio em metros) que deixa a cabeça espelhada mais perto
    dela mesma (a busca em grade, refinada [passos] vezes). O erro é a média dos 80% de pontos mais perto: um buraco ou
    um calombo do lado limpo não puxa o plano."""
    from scipy.spatial import cKDTree

    arv = cKDTree(cab)
    amostra = cab[:: max(1, len(cab) // 4000)]
    x0, ang = float(np.median(cab[:, 0])), 0.0
    faixa_x, faixa_a = 0.03, np.radians(15)

    def erro(x, a):
        d = np.sort(arv.query(_espelho(amostra, x, a))[0])
        return float(np.mean(d[: max(1, int(len(d) * 0.8))]))

    melhor = (erro(x0, ang), x0, ang)
    for _ in range(passos + 1):
        for x in np.linspace(melhor[1] - faixa_x, melhor[1] + faixa_x, 9):
            for a in np.linspace(melhor[2] - faixa_a, melhor[2] + faixa_a, 9):
                e = erro(x, a)
                if e < melhor[0]:
                    melhor = (e, float(x), float(a))
        faixa_x /= 4
        faixa_a /= 4
    return melhor[1], melhor[2], melhor[0]


def simetrizar_cabeca(v: np.ndarray, lado: str, pescoco: float = 0.86, transicao: float = 0.05) -> tuple[np.ndarray, dict]:
    """A malha de pé (os pés em Y = 0) com o lado limpo da cabeça levado ao espelho do lado riscado [lado]. A cabeça é o
    que fica acima de [pescoco] da altura; do pescoço até [transicao] metros acima, o peso sobe de 0 a 1."""
    from scipy.spatial import cKDTree

    if lado not in LADOS:
        raise ValueError(f"o lado vai como {' ou '.join(LADOS)} (veio {lado})")
    altura = float(v[:, 1].max())
    y0 = pescoco * altura
    na_cabeca = v[:, 1] > y0
    cab = v[na_cabeca]
    if len(cab) < 50:
        return v, {"aviso": "a cabeça tem poucos vértices: sem o espelho"}
    x0, ang, erro_antes = plano_da_cabeca(cab)
    n = np.array([np.cos(ang), 0.0, -np.sin(ang)])
    d = (v - np.array([x0, 0.0, 0.0])) @ n  # > 0: o lado +X (a esquerda da pessoa)
    riscado = na_cabeca & ((d > 0) if lado == "esquerdo" else (d < 0))
    limpo = na_cabeca & ~riscado
    alvo = _espelho(v[riscado], x0, ang)
    arv = cKDTree(alvo)
    # o ponto da superfície espelhada: a média dos 6 vértices mais perto, pesada pelo inverso da distância (um vértice só
    # faria o lado limpo escorregar na grade do lado riscado)
    k = min(6, len(alvo))
    dk, ik = arv.query(v[limpo], k=k)
    if k == 1:
        dk, ik = dk[:, None], ik[:, None]
    wk = 1.0 / np.maximum(dk, 1e-6)
    destino = (alvo[ik] * wk[..., None]).sum(1) / wk.sum(1)[:, None]
    dist = np.linalg.norm(destino - v[limpo], axis=1)
    peso = np.clip((v[limpo, 1] - y0) / transicao, 0, 1)
    # perto do plano do meio, também aos poucos (o nariz e o queixo não podem descolar no meio); a distância é a do
    # destino, não a do ponto torto (um afundado em direção ao meio não pode perder o peso por estar torto)
    d_dest = (destino - np.array([x0, 0.0, 0.0])) @ n
    peso *= np.clip(np.abs(d_dest) / 0.01, 0, 1)
    novo = v.copy()
    novo[limpo] = v[limpo] + peso[:, None] * (destino - v[limpo])
    cab2 = novo[na_cabeca]
    _, _, erro_depois = plano_da_cabeca(cab2, passos=1)
    return novo, {"lado_riscado": lado, "plano_x_m": round(x0, 4), "plano_giro_graus": round(float(np.degrees(ang)), 2),
                  "vertices_movidos": int(limpo.sum()), "deslocamento_medio_mm": round(float(np.mean(peso * dist)) * 1000, 2),
                  "assimetria_antes_mm": round(erro_antes * 1000, 2), "assimetria_depois_mm": round(erro_depois * 1000, 2)}
