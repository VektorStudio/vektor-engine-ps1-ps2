"""As IAs opcionais do pipeline (só com os pesos baixados com o aval do usuário, em tools/ia/modelos, e sem internet):

- Grounding DINO tiny (Apache-2.0, IDEA-Research/grounding-dino-tiny): acha o fone, o microfone e o grampo pelas palavras;
- SAM 2.1 small (Apache-2.0, facebook/sam2.1-hiera-small): recorta o que ele achou.

Rodam no PyTorch da AMD (tools/ia/rocm, ROCm na RX 9060 XT) ou na CPU. Sem os pesos, carregar() devolve None e o
pipeline usa as regiões do Manual Técnico (mascara.acessorios_por_pontos).
"""
from __future__ import annotations

import os

import numpy as np

AQUI = os.path.dirname(os.path.abspath(__file__))
MODELOS = os.path.normpath(os.path.join(AQUI, "..", "ia", "modelos"))
DINO = os.path.join(MODELOS, "grounding-dino-tiny")
SAM2 = os.path.join(MODELOS, "sam2.1-hiera-small")
PALAVRAS = "earbud. headphone. earphone. lavalier microphone. microphone. hair clip."


class Acessorios:
    def __init__(self):
        os.environ.setdefault("HF_HUB_OFFLINE", "1")
        os.environ.setdefault("TRANSFORMERS_OFFLINE", "1")
        import torch
        from transformers import AutoModelForZeroShotObjectDetection, AutoProcessor, Sam2Model, Sam2Processor
        self.torch = torch
        self.disp = "cuda" if torch.cuda.is_available() else "cpu"  # o ROCm aparece como "cuda" no PyTorch
        self.dp = AutoProcessor.from_pretrained(DINO)
        self.dm = AutoModelForZeroShotObjectDetection.from_pretrained(DINO).to(self.disp).eval()
        self.sp = Sam2Processor.from_pretrained(SAM2)
        self.sm = Sam2Model.from_pretrained(SAM2).to(self.disp).eval()
        self.descricao = f"Grounding DINO + SAM 2 ({'placa de vídeo' if self.disp == 'cuda' else 'CPU'})"

    def acessorios(self, img: np.ndarray, pts_px: np.ndarray, limiar: float = 0.30) -> np.ndarray | None:
        """A máscara (h, w) do que o DINO achou perto das orelhas e do peito, recortado pelo SAM 2. Só o pedaço da imagem
        da cabeça e do peito vai para as IAs (mais rápido e sem confundir com o resto da sala), e a máscara fica presa a
        duas vezes as regiões do Manual Técnico (o SAM às vezes pega a cabeça inteira)."""
        from PIL import Image
        from . import mascara as MK
        torch = self.torch
        h, w = img.shape[:2]
        altura = float(pts_px[:, 1].max() - pts_px[:, 1].min())
        alvos = [pts_px[k, :2] for k in (29, 31, 2) if pts_px[k, 3] > 0.5]
        if not alvos:
            return np.zeros((h, w), bool)
        a = np.array(alvos)
        m = 0.15 * altura
        x0, y0 = int(max(a[:, 0].min() - m, 0)), int(max(a[:, 1].min() - m, 0))
        x1, y1 = int(min(a[:, 0].max() + m, w)), int(min(a[:, 1].max() + m, h))
        if x1 - x0 < 8 or y1 - y0 < 8:
            return np.zeros((h, w), bool)
        recorte = Image.fromarray(np.ascontiguousarray(img[y0:y1, x0:x1]))
        with torch.no_grad():
            ent = self.dp(images=recorte, text=PALAVRAS, return_tensors="pt").to(self.disp)
            out = self.dm(**ent)
            res = self.dp.post_process_grounded_object_detection(out, ent.input_ids, threshold=limiar, text_threshold=0.25,
                                                                 target_sizes=[(y1 - y0, x1 - x0)])[0]
        caixas = res["boxes"].detach().cpu().numpy() if len(res["boxes"]) else np.zeros((0, 4))
        # uma caixa grande (a cabeça toda) não é um fone
        caixas = [c for c in caixas if (c[2] - c[0]) * (c[3] - c[1]) < (0.12 * altura) ** 2]
        if not caixas:
            return np.zeros((h, w), bool)
        with torch.no_grad():
            ent = self.sp(images=recorte, input_boxes=[[[float(x) for x in c] for c in caixas]], return_tensors="pt").to(self.disp)
            out = self.sm(**ent, multimask_output=False)
            mk = self.sp.post_process_masks(out.pred_masks.cpu(), ent["original_sizes"].cpu())[0]
        parte = np.asarray(mk).reshape(-1, y1 - y0, x1 - x0).any(axis=0)
        mfull = np.zeros((h, w), bool)
        mfull[y0:y1, x0:x1] = parte
        perto = MK.acessorios_por_pontos(np.c_[pts_px[:, 0] / w, pts_px[:, 1] / h, pts_px[:, 2:]], w, h, 2.0 * altura)
        from scipy import ndimage
        return ndimage.binary_dilation(mfull & perto, iterations=3)


def disponivel() -> list[str]:
    """O que falta para as IAs dos acessórios (vazio = tudo pronto)."""
    falta = []
    for d, nome in ((DINO, "Grounding DINO tiny"), (SAM2, "SAM 2.1 small")):
        if not os.path.isfile(os.path.join(d, "config.json")):
            falta.append(f"{nome} em {d}")
    return falta


def carregar(exigir_placa: bool = True) -> Acessorios | None:
    """As IAs dos acessórios, ou None (sem os pesos, sem o PyTorch, ou sem a placa de vídeo: na CPU o DINO + SAM 2 levou
    de 70 a 270 s por vista em 17/10, o que dá mais de 1 hora numa volta; aí ficam as regiões do manual)."""
    if disponivel():
        return None
    try:
        import torch
        if exigir_placa and not torch.cuda.is_available():
            return None
        return Acessorios()
    except ImportError:
        return None
