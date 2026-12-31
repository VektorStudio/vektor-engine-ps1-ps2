"""Apagar uma região de uma imagem (o fone, o microfone, os riscos da caneta) e preencher com o que está em volta.

Três jeitos, do melhor para o mais simples, conforme o que está instalado:
1. o LaMa (Apache-2.0; item 36f) em ONNX, se o modelo estiver em tools/ia/modelos/lama/lama_fp32.onnx (o usuário
   aprova o download) e o onnxruntime estiver no Python;
2. o inpaint do OpenCV (o método de Telea), se o OpenCV estiver no Python (o de tools/ia/rocm tem);
3. a difusão (código próprio): cada pixel apagado vira a média dos vizinhos, muitas vezes, de fora para dentro. Bom
   para riscos finos e manchas pequenas.
"""
from __future__ import annotations

import os

import numpy as np
from scipy import ndimage

AQUI = os.path.dirname(os.path.abspath(__file__))
LAMA = os.path.normpath(os.path.join(AQUI, "..", "ia", "modelos", "lama", "lama_fp32.onnx"))


def difusao(img: np.ndarray, mascara: np.ndarray, rodadas: int = 400, valida: np.ndarray | None = None) -> np.ndarray:
    """Preenche os pixels da máscara pela média dos vizinhos (só os vizinhos válidos contam)."""
    out = img.astype(np.float64).copy()
    buraco = mascara.astype(bool).copy()
    if valida is None:
        valida = np.ones(mascara.shape, bool)
    conhecido = valida & ~buraco
    k = np.array([[0, 1, 0], [1, 0, 1], [0, 1, 0]], float)
    # primeiro, de fora para dentro (a borda do buraco vai crescendo)
    pendente = buraco & valida
    for _ in range(max(out.shape[:2])):
        if not np.any(pendente):
            break
        cont = ndimage.convolve(conhecido.astype(float), k, mode="constant")
        borda = pendente & (cont > 0)
        if not np.any(borda):
            break
        for c in range(out.shape[2]):
            soma = ndimage.convolve(np.where(conhecido, out[..., c], 0.0), k, mode="constant")
            out[..., c][borda] = soma[borda] / cont[borda]
        conhecido = conhecido | borda
        pendente = pendente & ~borda
    # depois, alisa o que foi preenchido (as outras partes ficam como estavam)
    alvo = buraco & valida
    for _ in range(rodadas // 10):
        for c in range(out.shape[2]):
            soma = ndimage.convolve(np.where(valida, out[..., c], 0.0), k, mode="constant")
            cont = ndimage.convolve(valida.astype(float), k, mode="constant")
            m = alvo & (cont > 0)
            out[..., c][m] = soma[m] / cont[m]
    return out


def preencher(img: np.ndarray, mascara: np.ndarray) -> tuple[np.ndarray, str]:
    """A imagem (h, w, 3) uint8 com a máscara preenchida, e o método usado ("lama", "opencv" ou "difusao")."""
    if not np.any(mascara):
        return img, "nada"
    if os.path.isfile(LAMA):
        try:
            return _lama(img, mascara), "lama"
        except ImportError:
            pass
    try:
        import cv2
        m8 = (mascara.astype(np.uint8) * 255)
        return cv2.inpaint(np.ascontiguousarray(img), m8, 5, cv2.INPAINT_TELEA), "opencv"
    except ImportError:
        return np.clip(difusao(img, mascara), 0, 255).astype(np.uint8), "difusao"


def _lama(img: np.ndarray, mascara: np.ndarray) -> np.ndarray:
    """O LaMa em ONNX (entrada fixa de 512x512): a imagem vai e volta nesse tamanho; fora da máscara fica a original."""
    import onnxruntime as ort
    from PIL import Image
    s = ort.InferenceSession(LAMA, providers=["CPUExecutionProvider"])
    h, w = mascara.shape
    im = np.asarray(Image.fromarray(img).resize((512, 512), Image.BICUBIC), np.float32) / 255.0
    mk = np.asarray(Image.fromarray(mascara.astype(np.uint8) * 255).resize((512, 512), Image.NEAREST), np.float32) / 255.0
    mk = (mk > 0.5).astype(np.float32)
    nomes = [i.name for i in s.get_inputs()]
    r = s.run(None, {nomes[0]: im.transpose(2, 0, 1)[None], nomes[1]: mk[None, None]})[0][0]
    r = r.transpose(1, 2, 0)
    if r.max() <= 1.5:
        r = r * 255.0
    r = np.asarray(Image.fromarray(np.clip(r, 0, 255).astype(np.uint8)).resize((w, h), Image.BICUBIC))
    out = img.copy()
    out[mascara] = r[mascara]
    return out
