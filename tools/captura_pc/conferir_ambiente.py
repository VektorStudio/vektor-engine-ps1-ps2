"""O conferidor do ambiente da webcam para o Modelo 3D exato (16/11/2026, pedido do usuário): antes de gravar, diz se o
lugar está bom para a fotogrametria, item por item, em verde, amarelo ou vermelho, com o que fazer em cada um.

A fotogrametria (o COLMAP e o OpenMVS) não inventa forma: ela casa pontos entre as fotos. O que estraga o modelo é a
foto ruim: tremida ou fora de foco (não casa), estourada ou preta (sem pontos na pele clara ou no cabelo escuro), sem
contraste, com granulado (pontos falsos), com o fundo cheio de coisas (o recorte deixa passar pedaços), com contraluz
(a pessoa vira silhueta), com sombra dura no rosto (a textura sai manchada e um lado some) ou com a lâmpada piscando (o
brilho muda de foto para foto). O fundo sai do modelo em duas etapas (o recorte da pessoa no recorte_pessoa.py e o
cilindro de 0,9 m da fotogrametria); este conferidor diz se o fundo vai atrapalhar esse recorte.

O que mede (cada item na pessoa, pela máscara do MediaPipe, ou no fundo, o resto da imagem):
  - pessoa: a parte da imagem que é a pessoa (sem pessoa, nada mais vale);
  - nitidez: a variância do laplaciano dentro da pessoa, na imagem com 960 de largura (a mesma conta do webcam_modelo);
  - brilho: a média da luminância da pessoa (0 a 255); estourado e preto: a parte dela acima de 250 ou abaixo de 5;
  - contraste: o desvio padrão da luminância da pessoa;
  - ruído: o sigma do granulado na imagem inteira (o método de Immerkær, 1996: o filtro que zera bordas e superfícies
    lisas e deixa só o ruído);
  - fundo: a parte do fundo com borda forte (o fundo liso dá perto de zero; móveis, quadros e prateleiras sobem);
  - contraluz: o fundo mais claro que a pessoa (a média do fundo menos a da pessoa), só quando a pessoa ficou escura (a
    parede branca atrás, com a pessoa bem iluminada, é o fundo recomendado, não um defeito);
  - sombra no rosto: a diferença do lado esquerdo para o direito do rosto, sobre a média (a luz de um lado só);
  - cintilação: a variação do brilho médio de um quadro para o outro em ~2 s (a lâmpada que pisca na rede de 60 Hz);
  - enquadramento: o corpo (a altura da pessoa na imagem, sem cortar a cabeça nem os pés) ou o busto (o tamanho do rosto).

Os limites ficam em ambiente_limites.json. Os de partida NÃO foram medidos nesta webcam ("calibrado": false, e a prévia
diz isso): o comando "calibrar" mede fotos boas e ruins do lugar do usuário e grava os limites que separam umas das
outras.

A conta (as funções medir_* e avaliar) usa só o numpy e o Pillow; a webcam ao vivo usa o OpenCV e o MediaPipe do
tools/captura_webcam/.venv (o mesmo modelo de pose do recorte e do app). Uso:
  python conferir_ambiente.py webcam [--camera 0] [--alvo corpo|busto] [--segundos 0 = até Enter] [--sem-previa]
  python conferir_ambiente.py foto <imagem> [--alvo corpo|busto]
  python conferir_ambiente.py calibrar --bom <pasta de fotos boas> --ruim <pasta de fotos ruins> [--alvo corpo|busto]
Sai o JSON do resultado na última linha (o estado geral: "bom", "atencao" ou "ruim", e cada item).
"""
from __future__ import annotations

import argparse
import json
import math
import os
import sys
import time

import numpy as np

AQUI = os.path.dirname(os.path.abspath(__file__))
LIMITES = os.path.join(AQUI, "ambiente_limites.json")
LARGURA_MEDIDA = 960  # a nitidez e o fundo medidos sempre nesta largura (a webcam de 4K e a de 720 comparáveis)

NOMES = {
    "pessoa": "Pessoa na imagem", "nitidez": "Nitidez", "brilho": "Brilho", "estourado": "Partes estouradas",
    "preto": "Partes pretas", "contraste": "Contraste", "ruido": "Granulado (ruído)", "fundo": "Fundo",
    "contraluz": "Contraluz", "sombra_rosto": "Sombra no rosto", "cintilacao": "Lâmpada piscando",
    "enquadramento_corpo": "Enquadramento", "enquadramento_busto": "Tamanho do rosto",
}
DICAS = {
    "pessoa": "fique inteiro na frente da webcam",
    "nitidez": "limpe a lente, acenda mais luz (a webcam escura borra) e fique parado",
    "brilho_baixo": "acenda mais luz de frente para a pessoa",
    "brilho_alto": "luz de mais: afaste a lâmpada ou feche a cortina",
    "estourado": "a luz forte demais apaga a pele: luz mais difusa (rebatida na parede ou com pano)",
    "preto": "partes no escuro: luz dos dois lados",
    "contraste": "a imagem está lavada: luz de frente e de lado, sem neblina na lente",
    "ruido": "granulado: mais luz no lugar (a webcam aumenta o ganho no escuro)",
    "fundo": "o fundo tem muita coisa: use a parede lisa, um lençol liso ou tire os objetos de trás",
    "contraluz": "há luz forte atrás da pessoa (janela, lâmpada): vire de costas para ela ou feche a cortina",
    "sombra_rosto": "um lado do rosto está escuro: ponha luz do outro lado ou rebata com algo branco",
    "cintilacao": "a lâmpada pisca: troque por outra, use a luz do dia ou ponha a webcam em 60 Hz (anti-flicker)",
    "enquadramento_corpo": "afaste ou aproxime até a pessoa ocupar quase a altura toda, sem cortar a cabeça e os pés",
    "enquadramento_busto": "chegue mais perto: a cabeça e os ombros devem encher a imagem",
}


# ------------------------------------------------------------------------------------------------------- as contas
def luminancia(rgb: np.ndarray) -> np.ndarray:
    """A luminância (BT.601, a do JPEG) de uma imagem RGB (h, w, 3), em float32 de 0 a 255."""
    rgb = np.asarray(rgb, np.float32)
    return rgb[..., 0] * 0.299 + rgb[..., 1] * 0.587 + rgb[..., 2] * 0.114


def reduzir(y: np.ndarray, mascara: np.ndarray | None, largura: int = LARGURA_MEDIDA):
    """A luminância e a máscara na largura de medida (a máscara pelo vizinho mais próximo)."""
    from PIL import Image

    h, w = y.shape
    if w <= largura:
        return y, mascara
    nh = max(1, round(h * largura / w))
    y2 = np.asarray(Image.fromarray(y.astype(np.float32), mode="F").resize((largura, nh), Image.BILINEAR), np.float32)
    m2 = None
    if mascara is not None:
        m2 = np.asarray(Image.fromarray(mascara.astype(np.uint8) * 255).resize((largura, nh), Image.NEAREST)) > 127
    return y2, m2


def encolher(m: np.ndarray, raio: int) -> np.ndarray:
    """A máscara encolhida [raio] pixels (a borda da pessoa com o fundo não conta como nitidez nem como contraste)."""
    m = m.astype(bool).copy()
    for _ in range(max(0, raio)):
        n = m.copy()
        n[1:, :] &= m[:-1, :]
        n[:-1, :] &= m[1:, :]
        n[:, 1:] &= m[:, :-1]
        n[:, :-1] &= m[:, 1:]
        m = n
    return m


def alargar(m: np.ndarray, raio: int) -> np.ndarray:
    return ~encolher(~m.astype(bool), raio)


def laplaciano(y: np.ndarray) -> np.ndarray:
    """O laplaciano de 4 vizinhos (o miolo; a borda da imagem fica de fora): o mesmo núcleo do cv2.Laplacian de 1."""
    return y[:-2, 1:-1] + y[2:, 1:-1] + y[1:-1, :-2] + y[1:-1, 2:] - 4.0 * y[1:-1, 1:-1]


def medir_nitidez(y: np.ndarray, pessoa: np.ndarray | None) -> float:
    lap = laplaciano(y)
    if pessoa is None:
        return float(lap.var())
    dentro = encolher(pessoa, 3)[1:-1, 1:-1]
    return float(lap[dentro].var()) if dentro.sum() > 100 else float(lap.var())


def medir_ruido(y: np.ndarray, sem_bordas: float = 80.0) -> float:
    """O sigma do ruído (Immerkær, "Fast Noise Variance Estimation", 1996): o filtro [[1,-2,1],[-2,4,-2],[1,-2,1]] zera as
    superfícies lisas e as bordas retas; a média do valor absoluto dele dá o sigma do ruído branco. As bordas e a textura
    (a roupa, o cabelo) também passam pelo filtro e pareciam granulado: os pixels com o gradiente (Sobel) acima do
    percentil [sem_bordas] ficam de fora, como no refinamento de Tai e Yang (2008). Medido no ruído puro: o sigma volta
    com menos de 1% de erro; na cena de teste com o xadrez, o granulado 1, 3 e 9 volta 1,0, 3,0 e 9,0 (sem o corte, 3,0,
    4,9 e 10,6)."""
    h, w = y.shape
    if h < 3 or w < 3:
        return 0.0
    f = (y[:-2, :-2] - 2 * y[:-2, 1:-1] + y[:-2, 2:]
         - 2 * y[1:-1, :-2] + 4 * y[1:-1, 1:-1] - 2 * y[1:-1, 2:]
         + y[2:, :-2] - 2 * y[2:, 1:-1] + y[2:, 2:])
    gx = (y[:-2, 2:] + 2 * y[1:-1, 2:] + y[2:, 2:]) - (y[:-2, :-2] + 2 * y[1:-1, :-2] + y[2:, :-2])
    gy = (y[2:, :-2] + 2 * y[2:, 1:-1] + y[2:, 2:]) - (y[:-2, :-2] + 2 * y[:-2, 1:-1] + y[:-2, 2:])
    g = np.abs(gx) + np.abs(gy)
    liso = g <= np.percentile(g, sem_bordas)
    return float(math.sqrt(math.pi / 2) * np.abs(f[liso]).mean() / 6.0) if liso.any() else 0.0


def medir_fundo(y: np.ndarray, pessoa: np.ndarray | None, limiar: float = 40.0) -> float:
    """A parte do fundo com borda forte (o gradiente acima de [limiar] em 0..255), longe da pessoa."""
    gx = np.abs(y[1:-1, 2:] - y[1:-1, :-2])
    gy = np.abs(y[2:, 1:-1] - y[:-2, 1:-1])
    forte = (gx + gy) > limiar
    if pessoa is None:
        return float(forte.mean())
    fora = ~alargar(pessoa, max(4, y.shape[0] // 40))[1:-1, 1:-1]
    return float(forte[fora].mean()) if fora.sum() > 100 else 0.0


def medir_rosto(y: np.ndarray, caixa) -> float | None:
    """A diferença entre o lado esquerdo e o direito do rosto (o meio da caixa), sobre a média: 0 = luz por igual."""
    if not caixa:
        return None
    x0, y0, x1, y1 = (int(v) for v in caixa)
    r = y[max(0, y0):y1, max(0, x0):x1]
    if r.size < 64 or r.shape[1] < 4:
        return None
    meio = r.shape[1] // 2
    e, d = float(r[:, :meio].mean()), float(r[:, meio:].mean())
    media = (e + d) / 2
    return abs(e - d) / media if media > 1 else None


def medir_cintilacao(medias: list[float]) -> float | None:
    """A variação do brilho médio entre quadros seguidos (sem a mudança lenta: a diferença de cada quadro para a média dos
    vizinhos), sobre o brilho: a lâmpada que pisca faz o brilho subir e descer a cada quadro."""
    m = np.asarray(medias, float)
    if len(m) < 8 or m.mean() < 1:
        return None
    lento = np.convolve(m, np.ones(5) / 5, mode="same")[2:-2]
    return float(np.std(m[2:-2] - lento) / m.mean())


def medir(rgb: np.ndarray, pessoa: np.ndarray | None, caixa_rosto=None, alvo: str = "corpo") -> dict:
    """Todas as medidas de uma imagem RGB (h, w, 3) com a máscara da pessoa (h, w) (None = não achada)."""
    y = luminancia(rgb)
    h, w = y.shape
    med: dict = {"largura": w, "altura": h}
    med["pessoa"] = float(pessoa.mean()) if pessoa is not None else 0.0
    yr, pr = reduzir(y, pessoa)
    med["ruido"] = round(medir_ruido(yr), 3)
    if pessoa is None or pessoa.sum() < 100:
        med["nitidez"] = round(medir_nitidez(yr, None), 1)
        return med
    dentro = encolher(pessoa, 2)
    vp = y[dentro] if dentro.sum() > 100 else y[pessoa]
    med["nitidez"] = round(medir_nitidez(yr, pr), 1)
    med["brilho"] = round(float(vp.mean()), 1)
    med["estourado"] = round(float((vp >= 250).mean()), 4)
    med["preto"] = round(float((vp <= 5).mean()), 4)
    med["contraste"] = round(float(vp.std()), 1)
    med["fundo"] = round(medir_fundo(yr, pr), 4)
    fora = ~alargar(pessoa, max(4, h // 40))
    if fora.sum() > 100:
        med["contraluz"] = round(float(y[fora].mean() - vp.mean()), 1)
    s = medir_rosto(y, caixa_rosto)
    if s is not None:
        med["sombra_rosto"] = round(s, 3)
    ys, xs = np.nonzero(pessoa)
    med["caixa_pessoa"] = [int(xs.min()), int(ys.min()), int(xs.max()) + 1, int(ys.max()) + 1]
    if alvo == "corpo":
        med["enquadramento_corpo"] = round((ys.max() + 1 - ys.min()) / h, 3)
        med["corta_cabeca"] = bool(ys.min() <= 1)
        med["corta_pes"] = bool(ys.max() >= h - 2)
    elif caixa_rosto:
        med["enquadramento_busto"] = round((caixa_rosto[3] - caixa_rosto[1]) / h, 3)
    return med


# ------------------------------------------------------------------------------------------------- a avaliação
def ler_limites(caminho: str = LIMITES) -> dict:
    with open(caminho, encoding="utf-8") as f:
        return json.load(f)


def _estado(item: str, v: float, lim: dict) -> str:
    if "verde_min" in lim:
        return "verde" if v >= lim["verde_min"] else ("vermelho" if v < lim["vermelho_abaixo"] else "amarelo")
    if "verde_max" in lim:
        return "verde" if v <= lim["verde_max"] else ("vermelho" if v > lim["vermelho_acima"] else "amarelo")
    lo, hi = lim["verde"]
    vlo, vhi = lim["vermelho_fora"]
    if lo <= v <= hi:
        return "verde"
    return "vermelho" if (v < vlo or v > vhi) else "amarelo"


def _dica(item: str, v: float, lim: dict) -> str:
    if item == "brilho":
        return DICAS["brilho_baixo"] if v < lim["verde"][0] else DICAS["brilho_alto"]
    return DICAS.get(item, "")


def avaliar(med: dict, limites: dict | None = None, alvo: str = "corpo") -> dict:
    """O resultado: cada item medido com o estado (verde, amarelo, vermelho) e a dica; o geral é "ruim" com um vermelho,
    "atencao" com um amarelo e "bom" com tudo verde. Sem pessoa, só esse item conta."""
    limites = limites or ler_limites()
    L = limites["itens"]
    itens = []

    def item(chave: str, v, estado: str | None = None, dica: str | None = None):
        if v is None:
            return
        e = estado or _estado(chave, v, L[chave])
        itens.append({"item": chave, "nome": NOMES[chave], "medido": v, "estado": e,
                      "dica": "" if e == "verde" else (dica if dica is not None else _dica(chave, v, L[chave]))})

    item("pessoa", round(med.get("pessoa", 0.0), 3))
    if itens[0]["estado"] == "vermelho" or "brilho" not in med:
        itens[0]["estado"] = "vermelho"
        itens[0]["dica"] = DICAS["pessoa"]
        return {"geral": "ruim", "calibrado": bool(limites.get("calibrado")), "alvo": alvo, "itens": itens, "medidas": med}
    for chave in ("nitidez", "brilho", "estourado", "preto", "contraste", "ruido", "fundo", "sombra_rosto", "cintilacao"):
        item(chave, med.get(chave))
    if med.get("contraluz") is not None:
        # o fundo claro (a parede branca, o fundo recomendado) não é defeito: o contraluz só estraga quando a câmera
        # escurece a pessoa por causa dele. Com a pessoa no brilho bom, fica verde (achado na Claire do fundo branco:
        # 150 de diferença, a pessoa em 105, tudo certo).
        brilho_ok = _estado("brilho", med["brilho"], L["brilho"]) == "verde"
        item("contraluz", med["contraluz"], "verde" if brilho_ok else None)
    if alvo == "corpo" and "enquadramento_corpo" in med:
        corta = med.get("corta_cabeca") or med.get("corta_pes")
        item("enquadramento_corpo", med["enquadramento_corpo"], "vermelho" if corta else None,
             ("a cabeça está cortada: afaste a webcam ou abaixe-a" if med.get("corta_cabeca") else
              "os pés estão cortados: afaste a webcam ou incline-a para baixo") if corta else None)
    if alvo == "busto":
        if "enquadramento_busto" in med:
            item("enquadramento_busto", med["enquadramento_busto"])
        else:
            item("enquadramento_busto", 0.0, "vermelho", "o rosto não foi achado: olhe para a webcam, de frente")
    estados = [i["estado"] for i in itens]
    geral = "ruim" if "vermelho" in estados else ("atencao" if "amarelo" in estados else "bom")
    return {"geral": geral, "calibrado": bool(limites.get("calibrado")), "alvo": alvo, "itens": itens, "medidas": med}


def juntar(medidas: list[dict]) -> dict:
    """Várias medidas (os quadros de ~2 s) numa só: a mediana de cada número (um quadro tremido não reprova o lugar)."""
    if not medidas:
        return {}
    out = dict(medidas[-1])
    for k in set().union(*medidas):
        vs = [m[k] for m in medidas if isinstance(m.get(k), (int, float)) and not isinstance(m.get(k), bool)]
        if vs and len(vs) >= len(medidas) // 2:
            out[k] = round(float(np.median(vs)), 4)
    for k in ("corta_cabeca", "corta_pes"):
        vs = [m[k] for m in medidas if k in m]
        if vs:
            out[k] = sum(vs) > len(vs) / 2
    return out


# ------------------------------------------------------------------------------------------------- a calibração
def calibrar(bons: list[dict], ruins: list[dict], limites: dict) -> tuple[dict, list[str]]:
    """Os limites que separam as fotos boas das ruins do lugar do usuário. Para cada item de um lado só (quanto mais,
    melhor, ou quanto menos, melhor): o verde no pior valor das boas (o 10º percentil) e o vermelho no meio entre a pior
    boa e a menos ruim das fotos que mostram o defeito daquele item; sem foto ruim com aquele defeito, o item fica como
    estava e o relatório diz isso. As faixas (o brilho, o enquadramento) ficam como estão."""
    novo = json.loads(json.dumps(limites))
    rel = []
    for chave, lim in novo["itens"].items():
        vb = [m[chave] for m in bons if isinstance(m.get(chave), (int, float))]
        vr = [m[chave] for m in ruins if isinstance(m.get(chave), (int, float))]
        if not vb or not vr or not ("verde_min" in lim or "verde_max" in lim):
            continue
        # cada foto ruim mostra um defeito (a luz apagada, o fundo cheio, o movimento): para cada item só contam as ruins
        # que passam da pior boa naquele item; as outras são ruins por outro motivo
        if "verde_min" in lim:  # quanto mais, melhor
            pior_bom = float(np.percentile(vb, 10))
            defeito = [v for v in vr if v < min(vb)]
            if defeito:
                melhor_ruim = max(defeito)
                lim["verde_min"] = round(pior_bom, 4)
                lim["vermelho_abaixo"] = round((min(vb) + melhor_ruim) / 2, 4)
                rel.append(f"{chave}: verde a partir de {lim['verde_min']}, vermelho abaixo de {lim['vermelho_abaixo']} "
                           f"({len(defeito)} fotos ruins com este defeito)")
            else:
                rel.append(f"{chave}: nenhuma foto ruim mostra este defeito (as ruins não passam da pior boa, "
                           f"{min(vb):.3f}); ficou como estava")
        else:  # quanto menos, melhor
            pior_bom = float(np.percentile(vb, 90))
            defeito = [v for v in vr if v > max(vb)]
            if defeito:
                melhor_ruim = min(defeito)
                lim["verde_max"] = round(pior_bom, 4)
                lim["vermelho_acima"] = round((max(vb) + melhor_ruim) / 2, 4)
                rel.append(f"{chave}: verde até {lim['verde_max']}, vermelho acima de {lim['vermelho_acima']} "
                           f"({len(defeito)} fotos ruins com este defeito)")
            else:
                rel.append(f"{chave}: nenhuma foto ruim mostra este defeito (as ruins não passam da pior boa, "
                           f"{max(vb):.3f}); ficou como estava")
    novo["calibrado"] = True
    novo["origem"] = (f"Calibrado em {time.strftime('%d/%m/%Y')} com {len(bons)} fotos boas e {len(ruins)} ruins do lugar "
                      "do usuário (conferir_ambiente.py calibrar). " + "; ".join(rel))
    return novo, rel


# --------------------------------------------------------------------------------- o MediaPipe e a webcam (a .venv)
class Detector:
    """A pessoa (a máscara) e o rosto (a caixa pelos pontos 0..10) pelo modelo de pose do recorte."""

    def __init__(self, video: bool = False):
        import mediapipe as mp
        from mediapipe.tasks.python import BaseOptions
        from mediapipe.tasks.python.vision import PoseLandmarker, PoseLandmarkerOptions, RunningMode

        sys.path.insert(0, AQUI)
        import recorte_pessoa as RP

        self.mp, self.RP, self.video = mp, RP, video
        opcoes = PoseLandmarkerOptions(base_options=BaseOptions(model_asset_path=RP.MODELO),
                                       running_mode=RunningMode.VIDEO if video else RunningMode.IMAGE,
                                       num_poses=1, output_segmentation_masks=True)
        self.det = PoseLandmarker.create_from_options(opcoes)

    def ver(self, rgb: np.ndarray, ms: int = 0):
        h, w = rgb.shape[:2]
        img = self.mp.Image(image_format=self.mp.ImageFormat.SRGB, data=np.ascontiguousarray(rgb))
        r = self.det.detect_for_video(img, ms) if self.video else self.det.detect(img)
        pessoa, caixa, pontos = None, None, []
        if r.segmentation_masks:
            pessoa = self.RP.mascara_da_chance(r.segmentation_masks[0].numpy_view().reshape(h, w), alargar_fracao=0.0)
            if not (self.RP.MIN_COBERTURA <= pessoa.mean() <= self.RP.MAX_COBERTURA):
                pessoa = None
        if r.pose_landmarks:
            caixa = self.RP.caixa_do_rosto([(q.x, q.y) for q in r.pose_landmarks[0]], w, h)
            pontos = [(q.x, q.y) for q in r.pose_landmarks[0]]
        return pessoa, caixa, pontos

    def fechar(self):
        self.det.close()


def medir_imagem(caminho: str, alvo: str, det: Detector | None = None) -> dict:
    from PIL import Image

    with Image.open(caminho) as im:
        rgb = np.asarray(im.convert("RGB"))
    meu = det is None
    det = det or Detector()
    try:
        pessoa, caixa, _ = det.ver(rgb)
    finally:
        if meu:
            det.fechar()
    return medir(rgb, pessoa, caixa, alvo)


COR = {"verde": (80, 200, 90), "amarelo": (40, 200, 240), "vermelho": (60, 60, 230)}  # BGR do OpenCV


def conferir_ao_vivo(cap, alvo: str = "corpo", previa=None, segundos: float = 0.0, avisar=print, relogio=time.monotonic,
                     limites: dict | None = None) -> dict:
    """A conferência com a webcam aberta: mede ~3 vezes por segundo (o brilho de todo quadro, para a cintilação) e mostra
    na [previa] (a do webcam_comum) cada item com a cor e a dica. Enter segue (mesmo com vermelho: o resultado fica no
    manifesto), Esc cancela (InterruptedError). [segundos] > 0: para sozinho depois desse tempo (sem prévia)."""
    import cv2

    limites = limites or ler_limites()
    det = Detector(video=True)
    janela: list[dict] = []
    brilhos: list[float] = []
    res = {"geral": "ruim", "itens": []}
    t0 = relogio()
    ultimo = -1.0
    try:
        while True:
            ok, q = cap.read()
            if not ok:
                raise OSError("a webcam parou de mandar imagem")
            t = relogio() - t0
            pequeno = cv2.resize(q, (160, max(1, q.shape[0] * 160 // q.shape[1])))
            brilhos.append(float(cv2.cvtColor(pequeno, cv2.COLOR_BGR2GRAY).mean()))
            brilhos = brilhos[-60:]
            if t - ultimo >= 0.33:
                ultimo = t
                rgb = cv2.cvtColor(q, cv2.COLOR_BGR2RGB)
                esc = min(1.0, 1280 / rgb.shape[1])  # a pose e a máscara em 1280: o MediaPipe não precisa do 4K
                if esc < 1:
                    rgb = cv2.resize(rgb, (int(rgb.shape[1] * esc), int(rgb.shape[0] * esc)), interpolation=cv2.INTER_AREA)
                pessoa, caixa, _ = det.ver(rgb, int(t * 1000))
                janela.append(medir(rgb, pessoa, caixa, alvo))
                janela = janela[-7:]
                med = juntar(janela)
                c = medir_cintilacao(brilhos)
                if c is not None:
                    med["cintilacao"] = round(c, 4)
                res = avaliar(med, limites, alvo)
            if previa is not None and previa.ligada:
                passo = {"bom": "AMBIENTE BOM: Enter segue", "atencao": "DÁ PARA GRAVAR: Enter segue",
                         "ruim": "AJUSTE O AMBIENTE (Enter segue assim mesmo)"}[res["geral"]]
                if not previa.mostrar(q, "", linhas_da_previa(res), passo=passo):
                    raise InterruptedError("cancelado na conferência do ambiente")
                if previa.ultima_tecla in (13, 10) and janela:
                    res["seguiu"] = "Enter"
                    break
                if segundos > 0 and t >= segundos:
                    res["seguiu"] = "tempo"
                    break
            elif t >= (segundos or 4.0) and janela:
                res["seguiu"] = "tempo"
                break
    finally:
        det.fechar()
    avisar(resumo_texto(res))
    return res


PASTA_CALIBRACAO = os.path.join(os.environ.get("LOCALAPPDATA", os.path.expanduser("~")), "PS1Engine", "calibracao_webcam")


def coletar(cap, pasta: str, alvo: str, previa, voz=None, espera: float = 5.0, relogio=time.monotonic) -> tuple[int, int]:
    """As fotos da calibração pela janela da webcam: B guarda uma foto boa e R uma ruim, depois de [espera] s de contagem
    (para a pessoa voltar para a frente da câmera, de corpo inteiro); Enter termina, Esc cancela. As fotos ficam em
    [pasta]/bom e [pasta]/ruim, fora do projeto (são fotos da pessoa e do lugar). A prévia mostra as medidas de agora."""
    import cv2

    for sub in ("bom", "ruim"):
        os.makedirs(os.path.join(pasta, sub), exist_ok=True)
    conta = {s: len([n for n in os.listdir(os.path.join(pasta, s)) if n.endswith(".jpg")]) for s in ("bom", "ruim")}
    det = Detector(video=True)
    pendente = None  # (tipo, hora de tirar)
    tecla_vista = None  # (a tecla, quando chegou): mostrada por 2 s na prévia
    res = {"geral": "ruim", "itens": []}
    janela: list[dict] = []
    t0 = relogio()
    ultimo = -1.0
    try:
        while True:
            ok, q = cap.read()
            if not ok:
                raise OSError("a webcam parou de mandar imagem")
            t = relogio() - t0
            if t - ultimo >= 0.5:
                ultimo = t
                rgb = cv2.cvtColor(q, cv2.COLOR_BGR2RGB)
                esc = min(1.0, 1280 / rgb.shape[1])
                if esc < 1:
                    rgb = cv2.resize(rgb, (int(rgb.shape[1] * esc), int(rgb.shape[0] * esc)), interpolation=cv2.INTER_AREA)
                pessoa, caixa, _ = det.ver(rgb, int(t * 1000))
                janela = (janela + [medir(rgb, pessoa, caixa, alvo)])[-5:]
                res = avaliar(juntar(janela), alvo=alvo)
            grande = ""
            if pendente is not None:
                falta = pendente[1] - t
                if falta <= 0:
                    tipo = pendente[0]
                    conta[tipo] += 1
                    cv2.imwrite(os.path.join(pasta, tipo, f"{tipo}_{time.strftime('%Y%m%d_%H%M%S')}_{conta[tipo]:02d}.jpg"), q,
                                [cv2.IMWRITE_JPEG_QUALITY, 97])
                    try:
                        sys.path.insert(0, os.path.join(AQUI, "..", "captura_webcam"))
                        import webcam_comum as WC
                        WC.bipe(1320, 200)
                    except Exception:  # noqa: BLE001 (sem o bipe, a foto já foi guardada)
                        pass
                    if voz is not None:
                        voz.falar(f"Foto {'boa' if tipo == 'bom' else 'ruim'} {conta[tipo]} guardada.", cortar=True)
                    pendente = None
                else:
                    grande = str(int(math.ceil(falta)))
            # (16/11) só duas linhas curtas: com a lista dos itens, o texto cobria a imagem inteira
            linhas = [f"B boa: {conta['bom']}   R ruim: {conta['ruim']}   Enter fim"]
            if tecla_vista and t - tecla_vista[1] < 2.0:
                linhas.append(f"tecla: {tecla_vista[0]}")
            passo = ("FOTO " + ("BOA" if pendente[0] == "bom" else "RUIM")) if pendente else ""
            if not previa.mostrar(q, grande, linhas, passo=passo):
                raise InterruptedError("cancelado na coleta da calibração")
            k = previa.ultima_tecla
            if k != 255:  # a tecla que chegou (no registro e na tela), para ver se o B e o R estão chegando
                ultima = ("Enter" if k in (13, 10) else chr(k) if 32 < k < 127 else str(k))
                print(f"tecla {ultima}" + (" (ignorada: a contagem da foto anterior ainda corre)" if pendente else ""),
                      file=sys.stderr, flush=True)
                tecla_vista = (ultima, t)
            if pendente is None and k in (ord("b"), ord("B"), ord("r"), ord("R")):
                tipo = "bom" if k in (ord("b"), ord("B")) else "ruim"
                pendente = (tipo, t + espera)
                if voz is not None:
                    voz.falar(f"Foto {'boa' if tipo == 'bom' else 'ruim'} em {int(espera)} segundos.", cortar=True)
            elif k in (13, 10) and pendente is None:
                break
    finally:
        det.fechar()
    return conta["bom"], conta["ruim"]


def linhas_da_previa(res: dict) -> list[str]:
    marca = {"verde": "OK", "amarelo": "!!", "vermelho": "XX"}
    linhas = []
    for i in res.get("itens", []):
        if i["estado"] == "verde":
            continue
        linhas.append(f"[{marca[i['estado']]}] {i['nome']}: {i['dica']}")
    ok = [i["nome"] for i in res.get("itens", []) if i["estado"] == "verde"]
    if ok:
        linhas.append("OK: " + ", ".join(ok))
    if not res.get("calibrado", False):
        linhas.append("(limites de partida, ainda não calibrados nesta webcam)")
    return linhas[:9]


def resumo_texto(res: dict) -> str:
    partes = [f"{i['nome']} {i['estado']}" for i in res.get("itens", [])]
    return f"ambiente {res.get('geral')}: " + "; ".join(partes)


def main() -> int:
    for f in (sys.stdout, sys.stderr):
        try:
            f.reconfigure(encoding="utf-8")
        except (AttributeError, ValueError):
            pass
    ap = argparse.ArgumentParser(description="O conferidor do ambiente da webcam para o Modelo 3D exato")
    sub = ap.add_subparsers(dest="modo", required=True)
    w = sub.add_parser("webcam")
    w.add_argument("--camera", type=int, default=0)
    w.add_argument("--alvo", default="corpo", choices=["corpo", "busto"])
    w.add_argument("--segundos", type=float, default=0.0, help="0 = até o Enter na prévia")
    w.add_argument("--sem-previa", action="store_true")
    fo = sub.add_parser("foto")
    fo.add_argument("imagem")
    fo.add_argument("--alvo", default="corpo", choices=["corpo", "busto"])
    ca = sub.add_parser("calibrar")
    ca.add_argument("--bom", required=True)
    ca.add_argument("--ruim", required=True)
    ca.add_argument("--alvo", default="corpo", choices=["corpo", "busto"])
    ca.add_argument("--gravar", action="store_true", help="grava os limites novos no ambiente_limites.json")
    co = sub.add_parser("coletar", help="tira as fotos boas e ruins pela webcam (B e R) e, no Enter, calibra")
    co.add_argument("--camera", type=int, default=0)
    co.add_argument("--alvo", default="corpo", choices=["corpo", "busto"])
    co.add_argument("--pasta", default=PASTA_CALIBRACAO, help="onde as fotos ficam (fora do projeto)")
    co.add_argument("--espera", type=float, default=5.0, help="os segundos de contagem antes de cada foto")
    co.add_argument("--sem-voz", action="store_true")
    co.add_argument("--gravar", action="store_true", help="grava os limites novos no ambiente_limites.json")
    a = ap.parse_args()
    if a.modo == "coletar":
        sys.path.insert(0, os.path.join(AQUI, "..", "captura_webcam"))
        import webcam_comum as WC

        voz = WC.Voz(not a.sem_voz)
        cap, (lw, lh) = WC.abrir(a.camera, avisar=lambda m: print(m, file=sys.stderr))
        if cap is None:
            voz.fechar(0)
            print(f"ERRO: não abri a webcam {a.camera}", file=sys.stderr)
            return 2
        print(f"webcam em {lw}x{lh}; as fotos em {a.pasta}", file=sys.stderr)
        tela = WC.Previa("Calibrar o conferidor (B boa, R ruim, Enter calibra, Esc sai)")
        try:
            nb, nr = coletar(cap, a.pasta, a.alvo, tela, voz, a.espera)
        except InterruptedError as e:
            print(f"ERRO: {e}", file=sys.stderr)
            return 2
        finally:
            cap.release()
            tela.fechar()
            voz.fechar()
        print(f"{nb} fotos boas e {nr} ruins em {a.pasta}", file=sys.stderr)
        if nb < 3 or nr < 3:
            print("ERRO: a calibração pede pelo menos 3 fotos boas e 3 ruins", file=sys.stderr)
            return 1
        a.modo, a.bom, a.ruim = "calibrar", os.path.join(a.pasta, "bom"), os.path.join(a.pasta, "ruim")
    if a.modo == "foto":
        res = avaliar(medir_imagem(a.imagem, a.alvo), alvo=a.alvo)
        print(resumo_texto(res), file=sys.stderr)
        print(json.dumps(res, ensure_ascii=False))
        return 0 if res["geral"] != "ruim" else 1
    if a.modo == "calibrar":
        det = Detector()
        try:
            fotos = lambda p: [os.path.join(p, n) for n in sorted(os.listdir(p)) if n.lower().endswith((".jpg", ".jpeg", ".png"))]
            bons = [medir_imagem(f, a.alvo, det) for f in fotos(a.bom)]
            ruins = [medir_imagem(f, a.alvo, det) for f in fotos(a.ruim)]
        finally:
            det.fechar()
        novo, rel = calibrar(bons, ruins, ler_limites())
        for r in rel:
            print(r, file=sys.stderr)
        if a.gravar:
            with open(LIMITES, "w", encoding="utf-8", newline="\n") as f:
                json.dump(novo, f, ensure_ascii=False, indent=2)
                f.write("\n")
        print(json.dumps({"bons": len(bons), "ruins": len(ruins), "relatorio": rel, "gravado": a.gravar}, ensure_ascii=False))
        return 0
    sys.path.insert(0, os.path.join(AQUI, "..", "captura_webcam"))
    import webcam_comum as WC

    cap, (lw, lh) = WC.abrir(a.camera, avisar=lambda m: print(m, file=sys.stderr))
    if cap is None:
        print(f"ERRO: não abri a webcam {a.camera}", file=sys.stderr)
        return 2
    print(f"webcam em {lw}x{lh}", file=sys.stderr)
    tela = WC.Previa("Conferir o ambiente (Enter segue, Esc cancela)", not a.sem_previa)
    try:
        res = conferir_ao_vivo(cap, a.alvo, tela, a.segundos or (0.0 if not a.sem_previa else 4.0),
                               avisar=lambda m: print(m, file=sys.stderr))
    except InterruptedError as e:
        print(f"ERRO: {e}", file=sys.stderr)
        return 2
    finally:
        cap.release()
        tela.fechar()
    print(json.dumps(res, ensure_ascii=False))
    return 0 if res["geral"] != "ruim" else 1


if __name__ == "__main__":
    sys.exit(main())
