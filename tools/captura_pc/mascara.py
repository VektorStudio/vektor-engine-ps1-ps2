"""As máscaras: a da pessoa e a dos acessórios (o fone, o microfone de lapela).

- O arquivo .msk do app (modo 1, o recorte do MediaPipe em cada quadro de análise): "MSK1", a largura, a altura e os
  quadros (uint32, little-endian); por quadro, o tempo (float32), o número de trechos (uint32) e o comprimento de cada
  trecho (uint32), linha por linha, começando pelo fundo (0) e alternando com a pessoa (1). O Mascara.kt grava igual.
- Sem o .msk (o modo 2): a diferença para a foto da sala vazia (o botão 5, fundo.jpg), limpa pela abertura e pelo
  fechamento e só com o maior pedaço.
- Os acessórios: com o Grounding DINO + SAM 2 instalados (ia_modelos.py), pelo que eles acham; sem eles, as regiões que
  o Manual Técnico (cap. 7) marca: as orelhas (os pontos 29 e 31) e o peito (o 2, o grampo da lapela).
"""
from __future__ import annotations

import struct

import numpy as np
from scipy import ndimage


def gravar_msk(largura: int, altura: int, quadros: list[tuple[float, np.ndarray]]) -> bytes:
    partes = [b"MSK1", struct.pack("<III", largura, altura, len(quadros))]
    for t, m in quadros:
        plano = np.asarray(m, bool).reshape(-1)
        if plano.size != largura * altura:
            raise ValueError("a máscara não tem o tamanho do cabeçalho")
        mudou = np.flatnonzero(np.diff(plano.astype(np.int8))) + 1
        bordas = np.concatenate([[0], mudou, [plano.size]])
        trechos = np.diff(bordas)
        if plano[0]:
            trechos = np.concatenate([[0], trechos])
        partes.append(struct.pack("<fI", t, len(trechos)))
        partes.append(np.asarray(trechos, "<u4").tobytes())
    return b"".join(partes)


def ler_msk(dados: bytes) -> tuple[int, int, list[tuple[float, np.ndarray]]]:
    if dados[:4] != b"MSK1":
        raise ValueError("não é um .msk (falta o \"MSK1\")")
    largura, altura, n = struct.unpack_from("<III", dados, 4)
    o = 16
    out = []
    for _ in range(n):
        t, k = struct.unpack_from("<fI", dados, o)
        o += 8
        trechos = np.frombuffer(dados, "<u4", count=k, offset=o)
        o += 4 * k
        if int(trechos.sum()) != largura * altura:
            raise ValueError("um quadro do .msk não fecha a imagem")
        valores = (np.arange(k) % 2).astype(bool)
        out.append((float(t), np.repeat(valores, trechos).reshape(altura, largura)))
    return largura, altura, out


def maior_pedaco(m: np.ndarray) -> np.ndarray:
    rot, n = ndimage.label(m)
    if n <= 1:
        return m
    tam = ndimage.sum(m, rot, range(1, n + 1))
    return rot == (1 + int(np.argmax(tam)))


def pessoa_por_fundo(img: np.ndarray, fundo: np.ndarray, limiar: float = 28.0) -> np.ndarray:
    """A pessoa pela diferença de cor para a sala vazia (as duas na mesma resolução)."""
    d = np.linalg.norm(img.astype(np.float32) - fundo.astype(np.float32), axis=2)
    m = d > limiar
    m = ndimage.binary_opening(m, iterations=1)
    m = ndimage.binary_closing(m, iterations=2)
    m = ndimage.binary_fill_holes(m)
    return maior_pedaco(m)


def redimensionar(m: np.ndarray, largura: int, altura: int) -> np.ndarray:
    """A máscara em outra resolução (o vizinho mais perto)."""
    ys = (np.arange(altura) + 0.5) * m.shape[0] / altura
    xs = (np.arange(largura) + 0.5) * m.shape[1] / largura
    return m[np.clip(ys.astype(int), 0, m.shape[0] - 1)][:, np.clip(xs.astype(int), 0, m.shape[1] - 1)]


def acessorios_por_pontos(pts: np.ndarray, largura: int, altura: int, altura_corpo_px: float) -> np.ndarray:
    """As regiões do fone e da lapela pelos pontos (pts (32, 4) na imagem, 0..1): círculos nas orelhas e no peito."""
    m = np.zeros((altura, largura), bool)
    yy, xx = np.mgrid[0:altura, 0:largura]
    raio_orelha = 0.035 * altura_corpo_px
    raio_peito = 0.04 * altura_corpo_px
    alvos = [(29, raio_orelha), (31, raio_orelha)]
    for k, r in alvos:
        if pts[k, 3] < 0.5:
            continue
        cx, cy = pts[k, 0] * largura, pts[k, 1] * altura
        m |= (xx - cx) ** 2 + (yy - cy) ** 2 < r * r
    if pts[2, 3] >= 0.5 and pts[3, 3] >= 0.5:
        c = (pts[2, :2] * 0.4 + pts[3, :2] * 0.6) * (largura, altura)
        m |= (xx - c[0]) ** 2 + (yy - c[1]) ** 2 < raio_peito ** 2
    return m
