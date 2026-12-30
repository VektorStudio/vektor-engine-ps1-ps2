"""O rosto riscado do Modelo 3D exato (05/11/2026; tools/captura_pc/rosto.py e o recorte_pessoa.py --rostos):

- os riscos de caneta somem dentro da caixa do rosto, e nada muda fora dela;
- o espelho da cabeça: o lado limpo, deformado de propósito, vai para o espelho do lado riscado, o riscado e o corpo
  abaixo do pescoço não mexem, e a assimetria medida cai;
- a caixa do rosto numa figura de verdade (a Claire em A-pose) fica em volta da cabeça.

Rodar: python -m unittest tools/verify/tests/test_captura_rosto.py"""
from __future__ import annotations

import json
import os
import shutil
import subprocess
import sys
import tempfile
import unittest

import numpy as np

RAIZ = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
sys.path.insert(0, os.path.join(RAIZ, "tools"))

from captura_pc import fotogrametria as FG  # noqa: E402
from captura_pc import recorte_pessoa as RP  # noqa: E402
from captura_pc import rosto as RO  # noqa: E402

FIGURA = os.path.join(RAIZ, "biblioteca_conceitos", "hollow", "personagens", "claire_apose_frente.png")


def _pele(h: int, w: int, semente: int = 3) -> np.ndarray:
    """Uma pele lisa com manchas suaves (sem linhas finas)."""
    rng = np.random.default_rng(semente)
    base = rng.normal(0, 1, (h // 8 + 1, w // 8 + 1))
    grosso = np.kron(base, np.ones((8, 8)))[:h, :w]
    from scipy import ndimage
    grosso = ndimage.gaussian_filter(grosso, 4)
    tom = np.array([205.0, 160.0, 135.0])
    return np.clip(tom[None, None, :] + 12 * grosso[..., None], 0, 255).astype(np.uint8)


class ApagarRiscosTest(unittest.TestCase):
    def test_riscos_somem_so_na_caixa(self):
        from scipy import ndimage

        limpa = _pele(240, 200)
        riscada = limpa.copy()
        linhas = np.zeros(limpa.shape[:2], bool)
        for y in range(70, 185, 22):  # a grade de caneta: linhas de 2 px, escuras (acima da boca)
            linhas[y:y + 2, 50:170] = True
        for x in range(60, 170, 22):
            linhas[70:182, x:x + 2] = True
        linhas[10:12, 10:190] = True  # um risco FORA da caixa (o cabelo, a roupa): fica
        riscada[linhas] = (95, 55, 150)  # a caneta cirúrgica: violeta
        # a sobrancelha (marrom escuro) e a linha da boca (vermelha), finas e escuras DENTRO da caixa: não são risco
        sobrancelha = np.zeros(limpa.shape[:2], bool)
        sobrancelha[64:67, 60:110] = True
        boca = np.zeros(limpa.shape[:2], bool)
        boca[195:197, 90:140] = True
        riscada[sobrancelha] = (60, 42, 30)
        riscada[boca] = (120, 40, 45)
        caixa = [40, 60, 180, 210]
        novo, n, met = RO.apagar_riscos_na_caixa(riscada, caixa)
        self.assertGreater(n, 0)
        dentro = linhas.copy()
        dentro[:caixa[1], :] = False
        dentro &= ~ndimage.binary_dilation(sobrancelha | boca, iterations=3)
        erro = np.abs(novo[dentro].astype(int) - limpa[dentro].astype(int)).mean()
        antes = np.abs(riscada[dentro].astype(int) - limpa[dentro].astype(int)).mean()
        print(f"\n[rosto] riscos: {n} px apagados ({met}); diferença para a pele limpa {antes:.1f} -> {erro:.1f}", flush=True)
        self.assertLess(erro, antes * 0.25)
        # fora da caixa, nada mudou (o risco do cabelo continua)
        fora = np.ones(limpa.shape[:2], bool)
        fora[caixa[1]:caixa[3], caixa[0]:caixa[2]] = False
        self.assertTrue((novo[fora] == riscada[fora]).all())
        # os traços do rosto continuam: a sobrancelha e a boca não foram apagadas
        self.assertTrue((novo[sobrancelha] == riscada[sobrancelha]).all())
        self.assertTrue((novo[boca] == riscada[boca]).all())

    def test_rosto_sem_caneta_nao_perde_nada(self):
        # a pele com manchas, a sobrancelha e a boca, sem nenhum risco violeta: nada é apagado (a 1ª versão apagava 3% das
        # linhas escuras de qualquer rosto)
        p = _pele(200, 160, semente=9)
        p[60:63, 30:80] = (55, 40, 30)
        p[150:152, 50:110] = (130, 45, 50)
        novo, n, _ = RO.apagar_riscos_na_caixa(p, [0, 0, 160, 200])
        self.assertEqual(n, 0)
        self.assertTrue((novo == p).all())

    def test_pasta_com_e_sem_rosto(self):
        from PIL import Image

        d = tempfile.mkdtemp(prefix="rosto_")
        try:
            limpa = _pele(120, 100)
            r = limpa.copy()
            r[40:42, 20:80] = (95, 55, 150)
            Image.fromarray(r).save(os.path.join(d, "a.png"))
            Image.fromarray(limpa).save(os.path.join(d, "b.png"))
            res = RO.apagar_riscos(d, {"a.png": [10, 20, 90, 100], "b.png": None})
            self.assertEqual(res["fotos_com_rosto"], 1)
            self.assertEqual(res["fotos_apagadas"], 1)
            depois = np.asarray(Image.open(os.path.join(d, "a.png")))
            self.assertLess(np.abs(depois[40:42, 20:80].astype(int) - limpa[40:42, 20:80].astype(int)).mean(), 25)
        finally:
            shutil.rmtree(d, ignore_errors=True)


def _corpo_com_cabeca(n: int = 60) -> np.ndarray:
    """Pontos de um corpo de 1,75 m: o tronco (um cilindro) e a cabeça (um elipsoide simétrico em X = 0,02)."""
    t = np.linspace(0, 2 * np.pi, n, endpoint=False)
    pts = []
    for y in np.linspace(0.0, 1.45, 40):
        pts.append(np.stack([0.02 + 0.17 * np.cos(t), np.full(n, y), 0.11 * np.sin(t)], 1))
    for la in np.linspace(-np.pi / 2, np.pi / 2, 40):
        y = 1.62 + 0.13 * np.sin(la)
        r = np.cos(la)
        pts.append(np.stack([0.02 + 0.08 * r * np.cos(t), np.full(n, y), 0.10 * r * np.sin(t)], 1))
    return np.concatenate(pts)


class EspelhoCabecaTest(unittest.TestCase):
    def test_lado_limpo_vai_para_o_espelho_do_riscado(self):
        v = _corpo_com_cabeca()
        # o lado limpo (a direita da pessoa, -X) sai torto como a pele lisa sai na fotogrametria: o ruído de 4 mm e um
        # pedaço da bochecha afundado 1,5 cm
        rng = np.random.default_rng(7)
        torto = v.copy()
        lado_limpo = (v[:, 0] < 0.02) & (v[:, 1] > 1.52)
        torto[lado_limpo] += rng.normal(0, 0.004, (lado_limpo.sum(), 3))
        bochecha = lado_limpo & (np.abs(v[:, 1] - 1.60) < 0.03) & (v[:, 2] > 0.03)
        torto[bochecha, 0] += 0.015
        novo, rel = RO.simetrizar_cabeca(torto, "esquerdo")
        print(f"\n[rosto] espelho: {json.dumps(rel)}", flush=True)
        self.assertLess(abs(rel["plano_x_m"] - 0.02), 0.004)
        self.assertLess(abs(rel["plano_giro_graus"]), 5)
        # a assimetria do relatório (vértice contra vértice) cai; a prova de forma é a distância até a superfície, abaixo
        self.assertLess(rel["assimetria_depois_mm"], rel["assimetria_antes_mm"])
        # o lado riscado e o corpo abaixo do pescoço não mexem
        y0 = 0.86 * torto[:, 1].max()
        parado = (torto[:, 1] <= y0) | ((torto[:, 0] > 0.035) & (torto[:, 1] > y0))
        self.assertTrue(np.allclose(novo[parado], torto[parado]))
        # bem acima do pescoço, o lado limpo voltou para perto da cabeça verdadeira (a de antes do estrago)
        alto = lado_limpo & (v[:, 1] > y0 + 0.06) & (v[:, 0] < 0.0)
        # a distância até a superfície verdadeira da cabeça (a de antes do estrago, bem amostrada)
        from scipy.spatial import cKDTree
        verdade = cKDTree(_corpo_com_cabeca(240))
        erro_antes = float(verdade.query(torto[alto])[0].mean())
        erro_depois = float(verdade.query(novo[alto])[0].mean())
        boch_antes = float(verdade.query(torto[bochecha & alto])[0].max())
        boch_depois = float(verdade.query(novo[bochecha & alto])[0].max())
        print(f"[rosto] lado limpo até a cabeça verdadeira: média {erro_antes * 1000:.1f} -> {erro_depois * 1000:.1f} mm; "
              f"bochecha afundada (pior) {boch_antes * 1000:.1f} -> {boch_depois * 1000:.1f} mm", flush=True)
        boch_media = float(verdade.query(novo[bochecha & alto])[0].mean())
        self.assertLess(erro_depois, erro_antes * 0.6)
        self.assertLess(boch_media, 0.004)
        # o limite conhecido: um ponto que o estrago empurrou para o outro lado do meio conta como do lado riscado e não
        # mexe; por isso o pior da bochecha cai, mas não some
        self.assertLess(boch_depois, boch_antes * 0.5)

    def test_lado_errado_recusa(self):
        with self.assertRaises(ValueError):
            RO.simetrizar_cabeca(_corpo_com_cabeca(), "meio")


@unittest.skipUnless(os.path.exists(FG.PYTHON_WEBCAM) and os.path.exists(RP.MODELO) and os.path.exists(FIGURA),
                     "falta o Python da webcam (tools/captura_webcam/.venv), o pose_landmarker_full.task ou a figura de teste")
class CaixaDoRostoTest(unittest.TestCase):
    def test_caixa_em_volta_da_cabeca(self):
        from PIL import Image

        d = tempfile.mkdtemp(prefix="caixa_")
        try:
            shutil.copyfile(FIGURA, os.path.join(d, "f.png"))
            Image.new("RGB", (300, 400), (128, 128, 128)).save(os.path.join(d, "vazia.png"))
            cx = RO.caixas_do_rosto(d, FG.PYTHON_WEBCAM, FG.RECORTE_PY)
            self.assertIsNone(cx["vazia.png"])
            x0, y0, x1, y1 = cx["f.png"]
            with Image.open(FIGURA) as im:
                w, h = im.size
            print(f"\n[rosto] caixa {cx['f.png']} numa foto de {w}x{h}", flush=True)
            # a cabeça da Claire: no alto da foto, no meio
            self.assertLess(y1, h * 0.35)
            self.assertLess(abs((x0 + x1) / 2 - w / 2), w * 0.08)
            self.assertGreater(x1 - x0, w * 0.04)
            self.assertLess(x1 - x0, w * 0.4)
        finally:
            shutil.rmtree(d, ignore_errors=True)


if __name__ == "__main__":
    unittest.main()
