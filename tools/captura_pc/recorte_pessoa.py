"""O recorte da pessoa nas fotos do Modelo 3D exato (05/11/2026): a máscara de cada foto, para o COLMAP só casar os pontos
do corpo e não os do fundo (a parede, os móveis, o chão). Antes só o jeito 2 (o tripé) levava máscara; agora o jeito 1
(alguém anda em volta) e a webcam também.

- Roda no Python do tools/captura_webcam/.venv (o que tem o MediaPipe); a fotogrametria chama este arquivo como programa.
- O modelo: tools/ps2_captura_android/app/src/main/assets/pose_landmarker_full.task (o mesmo do app e da webcam, Apache
  2.0), com a máscara de segmentação ligada: o corpo inteiro, de pé e de longe (o selfie_segmenter é feito para o rosto de
  perto).
- A máscara: a chance da pessoa acima de 0,5, só o maior pedaço, alargada em ~1,5% da altura da foto (o cabelo e a borda
  da roupa não podem ficar de fora: o fundo um pouco a mais não atrapalha, o corpo a menos sim).
- Foto sem pessoa achada, ou com a máscara pequena demais (< 2%) ou grande demais (> 92%): sem máscara (branca inteira, o
  COLMAP usa a foto toda, como antes), e o resumo diz qual.

Uso: python recorte_pessoa.py --entrada <pasta das fotos> --saida <pasta das máscaras> [--modelo <.task>]
Grava <foto>.png (255 = pessoa) para cada .jpg/.png e imprime o resumo em JSON: {foto: cobertura (0..1) ou null}.

Com --rostos (sem --saida): a caixa do rosto de cada foto, pelos pontos 0 a 10 do corpo (o nariz, os olhos, as orelhas e
a boca), para apagar os riscos de caneta só no rosto (o rosto riscado do Modelo 3D exato): {foto: [x0, y0, x1, y1] ou null}.
"""
from __future__ import annotations

import argparse
import json
import os
import sys

import numpy as np

AQUI = os.path.dirname(os.path.abspath(__file__))
MODELO = os.path.normpath(os.path.join(AQUI, "..", "ps2_captura_android", "app", "src", "main", "assets", "pose_landmarker_full.task"))
MIN_COBERTURA = 0.02
MAX_COBERTURA = 0.92


def maior_pedaco(m: np.ndarray) -> np.ndarray:
    """Só o maior pedaço ligado (vizinhança de 8) da máscara."""
    import cv2

    n, rot, est, _ = cv2.connectedComponentsWithStats(m.astype(np.uint8), connectivity=8)
    if n <= 1:
        return m.astype(bool)
    k = 1 + int(np.argmax(est[1:, cv2.CC_STAT_AREA]))
    return rot == k


def alargar(m: np.ndarray, raio: int) -> np.ndarray:
    import cv2

    if raio <= 0:
        return m.astype(bool)
    el = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (2 * raio + 1, 2 * raio + 1))
    return cv2.dilate(m.astype(np.uint8), el) > 0


def mascara_da_chance(chance: np.ndarray, limiar: float = 0.5, alargar_fracao: float = 0.015) -> np.ndarray:
    """A máscara final a partir da chance (h, w) da pessoa: o limiar, o maior pedaço e a borda alargada."""
    m = maior_pedaco(chance > limiar)
    return alargar(m, int(round(chance.shape[0] * alargar_fracao)))


FUNDOS = ("", "branco", "verde")


def cor_da_parede(rgb: np.ndarray, fundo: str) -> np.ndarray:
    """(05/11/2026) Os pixels da parede da sala, pela cor: a parede verde-escura (o matiz do verde, com cor de verdade, mesmo
    escura) ou a branca (quase sem cor e clara; a sombra suave dela ainda conta). Devolve a máscara da parede."""
    import cv2

    hsv = cv2.cvtColor(np.ascontiguousarray(rgb), cv2.COLOR_RGB2HSV)  # H de 0 a 179, S e V de 0 a 255
    h, s, v = hsv[..., 0].astype(np.int16), hsv[..., 1], hsv[..., 2]
    if fundo == "verde":
        m = (h >= 35) & (h <= 90) & (s >= 60) & (v >= 25)
    elif fundo == "branco":
        m = (s <= 40) & (v >= 150)
    else:
        return np.zeros(rgb.shape[:2], bool)
    # tira os pontinhos soltos e fecha os buracos pequenos da parede
    el = cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (5, 5))
    m8 = cv2.morphologyEx(m.astype(np.uint8), cv2.MORPH_OPEN, el)
    return cv2.morphologyEx(m8, cv2.MORPH_CLOSE, el) > 0


def juntar_com_a_parede(pessoa: np.ndarray | None, parede: np.ndarray) -> np.ndarray:
    """A pessoa pelo MediaPipe (alargada) menos a parede: a borda sai na cor, fina como o cabelo; sem o MediaPipe, o que
    não é parede (o maior pedaço). Os buracos dentro da pessoa (o branco da camisa na parede branca) são fechados."""
    import cv2

    base = ~parede if pessoa is None else (alargar(pessoa, int(round(parede.shape[0] * 0.03))) & ~parede)
    m = maior_pedaco(base)
    # os buracos: o fundo que não encosta na borda da foto (o preenchimento a partir de um canto sem pessoa)
    h, w = m.shape
    fora = np.zeros((h + 2, w + 2), np.uint8)
    fora[1:-1, 1:-1] = m.astype(np.uint8)
    cv2.floodFill(fora, None, (0, 0), 2)
    m = fora[1:-1, 1:-1] != 2
    return alargar(m, 2)


def olhos_da_pose(pontos, largura: int, altura: int) -> list:
    """(05/11/2026) Os dois olhos da pose (os pontos 2, o esquerdo da pessoa, e 5, o direito) em pixels, com a
    visibilidade: [[x, y, vis], [x, y, vis]]. A escala do rosto e busto sai deles (a distância entre as pupilas)."""
    return [[round(float(pontos[k].x) * largura, 2), round(float(pontos[k].y) * altura, 2),
             round(float(getattr(pontos[k], "visibility", 1.0) or 0.0), 3)] for k in (2, 5)]


def recortar(entrada: str, saida: str, modelo: str = MODELO, fundo: str = "", olhos: dict | None = None) -> dict:
    import mediapipe as mp
    from mediapipe.tasks.python import BaseOptions
    from mediapipe.tasks.python.vision import PoseLandmarker, PoseLandmarkerOptions, RunningMode
    from PIL import Image

    if not os.path.exists(modelo):
        raise FileNotFoundError(f"falta o modelo {modelo}")
    os.makedirs(saida, exist_ok=True)
    opcoes = PoseLandmarkerOptions(base_options=BaseOptions(model_asset_path=modelo), running_mode=RunningMode.IMAGE,
                                   num_poses=1, output_segmentation_masks=True)
    resumo: dict = {}
    with PoseLandmarker.create_from_options(opcoes) as det:
        for nome in sorted(os.listdir(entrada)):
            if not nome.lower().endswith((".jpg", ".jpeg", ".png")):
                continue
            with Image.open(os.path.join(entrada, nome)) as im:
                rgb = np.asarray(im.convert("RGB"))
            h, w = rgb.shape[:2]
            r = det.detect(mp.Image(image_format=mp.ImageFormat.SRGB, data=np.ascontiguousarray(rgb)))
            if olhos is not None:
                olhos[nome] = olhos_da_pose(r.pose_landmarks[0], w, h) if r.pose_landmarks else None
            m = None
            if r.segmentation_masks:
                chance = r.segmentation_masks[0].numpy_view().reshape(h, w)
                m = mascara_da_chance(chance)
            if fundo in ("branco", "verde"):
                # (05/11/2026) com a parede da sala conhecida, a borda sai pela cor dela
                m = juntar_com_a_parede(m, cor_da_parede(rgb, fundo))
            if m is not None:
                cob = float(m.mean())
                if not (MIN_COBERTURA <= cob <= MAX_COBERTURA):
                    m = None
            if m is None:
                Image.fromarray(np.full((h, w), 255, np.uint8)).save(os.path.join(saida, nome + ".png"))
                resumo[nome] = None
            else:
                Image.fromarray((m * 255).astype(np.uint8)).save(os.path.join(saida, nome + ".png"))
                resumo[nome] = round(float(m.mean()), 4)
    return resumo


def caixa_do_rosto(pts: np.ndarray, largura: int, altura: int) -> list[int] | None:
    """A caixa do rosto (em pixels) pelos pontos 0..10 do corpo (x, y normalizados): a largura das orelhas vezes 1,6, a
    altura 1,5 vez a largura, um pouco acima do nariz (a testa); presa dentro da foto."""
    p = np.asarray(pts, float)[:11] * np.array([largura, altura])
    lx = p[:, 0].max() - p[:, 0].min()
    if lx < 4:
        return None
    w = lx * 1.6
    h = w * 1.5
    cx, cy = p[0]  # o nariz
    x0, x1 = cx - w / 2, cx + w / 2
    y0, y1 = cy - h * 0.6, cy + h * 0.4
    x0, y0 = max(0, int(x0)), max(0, int(y0))
    x1, y1 = min(largura, int(np.ceil(x1))), min(altura, int(np.ceil(y1)))
    return [x0, y0, x1, y1] if x1 - x0 > 4 and y1 - y0 > 4 else None


def rostos(entrada: str, modelo: str = MODELO) -> dict:
    import mediapipe as mp
    from mediapipe.tasks.python import BaseOptions
    from mediapipe.tasks.python.vision import PoseLandmarker, PoseLandmarkerOptions, RunningMode
    from PIL import Image

    if not os.path.exists(modelo):
        raise FileNotFoundError(f"falta o modelo {modelo}")
    opcoes = PoseLandmarkerOptions(base_options=BaseOptions(model_asset_path=modelo), running_mode=RunningMode.IMAGE, num_poses=1)
    res: dict = {}
    with PoseLandmarker.create_from_options(opcoes) as det:
        for nome in sorted(os.listdir(entrada)):
            if not nome.lower().endswith((".jpg", ".jpeg", ".png")):
                continue
            with Image.open(os.path.join(entrada, nome)) as im:
                rgb = np.asarray(im.convert("RGB"))
            h, w = rgb.shape[:2]
            r = det.detect(mp.Image(image_format=mp.ImageFormat.SRGB, data=np.ascontiguousarray(rgb)))
            res[nome] = caixa_do_rosto([(q.x, q.y) for q in r.pose_landmarks[0]], w, h) if r.pose_landmarks else None
    return res


def main() -> int:
    for f in (sys.stdout, sys.stderr):  # o console do Windows não é UTF-8, e a fotogrametria lê a saída como UTF-8
        f.reconfigure(encoding="utf-8")
    ap = argparse.ArgumentParser(description="O recorte da pessoa nas fotos do Modelo 3D exato")
    ap.add_argument("--entrada", required=True)
    ap.add_argument("--saida")
    ap.add_argument("--modelo", default=MODELO)
    ap.add_argument("--rostos", action="store_true", help="só a caixa do rosto de cada foto")
    ap.add_argument("--fundo", choices=FUNDOS, default="", help="a parede da sala: branco ou verde (a borda pela cor)")
    ap.add_argument("--olhos-json", help="grava os olhos de cada foto (a escala do rosto e busto) neste arquivo")
    a = ap.parse_args()
    if a.rostos:
        print(json.dumps(rostos(a.entrada, a.modelo), ensure_ascii=False))
    elif a.saida:
        olhos = {} if a.olhos_json else None
        print(json.dumps(recortar(a.entrada, a.saida, a.modelo, a.fundo, olhos), ensure_ascii=False))
        if olhos is not None:
            with open(a.olhos_json, "w", encoding="utf-8") as fp:
                json.dump(olhos, fp)
    else:
        ap.error("falta --saida (ou --rostos)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
