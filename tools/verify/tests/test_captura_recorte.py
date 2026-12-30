"""O recorte da pessoa nas fotos do Modelo 3D exato (05/11/2026; tools/captura_pc/recorte_pessoa.py e o
_recorte_jeito1 da fotogrametria). Com uma figura de verdade (a Claire em A-pose, fundo branco): a máscara cobre a figura
inteira e pouco do fundo; numa foto vazia, nenhuma pessoa, a foto vai inteira e o aviso diz quantas.

Rodar: python -m unittest tools/verify/tests/test_captura_recorte.py"""
from __future__ import annotations

import os
import shutil
import subprocess
import sys
import tempfile
import unittest

import numpy as np
from PIL import Image

RAIZ = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
sys.path.insert(0, os.path.join(RAIZ, "tools"))

from captura_pc import fotogrametria as FG  # noqa: E402
from captura_pc import recorte_pessoa as RP  # noqa: E402

FIGURA = os.path.join(RAIZ, "biblioteca_conceitos", "hollow", "personagens", "claire_apose_frente.png")


@unittest.skipUnless(os.path.exists(FG.PYTHON_WEBCAM) and os.path.exists(RP.MODELO) and os.path.exists(FIGURA),
                     "falta o Python da webcam (tools/captura_webcam/.venv), o pose_landmarker_full.task ou a figura de teste")
class RecortePessoaTest(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.mkdtemp(prefix="recorte_")
        self.img = os.path.join(self.dir, "imagens")
        os.makedirs(self.img)
        shutil.copyfile(FIGURA, os.path.join(self.img, "f_000.png"))
        with Image.open(FIGURA) as im:
            self.tam = im.size
        Image.new("RGB", self.tam, (128, 128, 128)).save(os.path.join(self.img, "f_001.png"))  # a sala vazia

    def tearDown(self):
        shutil.rmtree(self.dir, ignore_errors=True)

    def test_mascara_cobre_a_pessoa_e_pula_a_foto_vazia(self):
        info = {"avisos": [], "n": 2}
        msk = os.path.join(self.dir, "mascaras")
        FG._recorte_jeito1(self.img, msk, info)
        self.assertEqual(info.get("mascaras"), msk)
        self.assertEqual(info["recorte"]["com_mascara"], 1, info)
        self.assertEqual(info["recorte"]["sem_mascara"], 1, info)
        self.assertTrue(any("não achou a pessoa em 1 de 2" in a for a in info["avisos"]), info["avisos"])
        # a figura: o que não é o branco do fundo
        rgb = np.asarray(Image.open(FIGURA).convert("RGB")).astype(int)
        figura = rgb.min(axis=2) < 235
        m = np.asarray(Image.open(os.path.join(msk, "f_000.png.png"))) > 0
        coberta = (figura & m).sum() / figura.sum()
        iou = (figura & m).sum() / (figura | m).sum()
        print(f"\n[recorte] figura {figura.mean():.3f} da foto, máscara {m.mean():.3f}, coberta {coberta:.3f}, IoU {iou:.3f}", flush=True)
        self.assertGreaterEqual(coberta, 0.98)  # nada do corpo de fora
        self.assertGreaterEqual(iou, 0.6)  # e pouco fundo (a borda alargada)
        # a foto vazia: a máscara branca inteira (o COLMAP usa tudo, como sem o recorte)
        vazia = np.asarray(Image.open(os.path.join(msk, "f_001.png.png")))
        self.assertTrue((vazia == 255).all())

    def test_sem_o_python_da_webcam_avisa_e_segue_sem_mascara(self):
        info = {"avisos": [], "n": 2}
        antigo = FG.PYTHON_WEBCAM
        FG.PYTHON_WEBCAM = os.path.join(self.dir, "nao_existe", "python.exe")
        try:
            FG._recorte_jeito1(self.img, os.path.join(self.dir, "mascaras"), info)
        finally:
            FG.PYTHON_WEBCAM = antigo
        self.assertNotIn("mascaras", info)
        self.assertEqual(info["recorte"]["com_mascara"], 0)
        self.assertTrue(any("sem o recorte da pessoa" in a for a in info["avisos"]), info["avisos"])


@unittest.skipUnless(os.path.exists(FG.PYTHON_WEBCAM) and os.path.exists(RP.MODELO) and os.path.exists(FIGURA),
                     "falta o Python da webcam (tools/captura_webcam/.venv), o pose_landmarker_full.task ou a figura de teste")
class RecortePelaParedeTest(unittest.TestCase):
    """(05/11/2026) A parede verde-escura e a branca: a borda da pessoa sai pela cor, mais justa que só o MediaPipe."""

    def _rodar(self, fundo_rgb, fundo):
        d = tempfile.mkdtemp(prefix="parede_")
        try:
            rgb = np.asarray(Image.open(FIGURA).convert("RGB")).copy()
            figura = rgb.min(axis=2) < 235
            rgb[~figura] = fundo_rgb
            os.makedirs(os.path.join(d, "in"))
            Image.fromarray(rgb).save(os.path.join(d, "in", "f.png"))
            r = subprocess.run([FG.PYTHON_WEBCAM, "-I", FG.RECORTE_PY, "--entrada", os.path.join(d, "in"), "--saida", os.path.join(d, "out"),
                                "--fundo", fundo], capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=300)
            self.assertEqual(r.returncode, 0, r.stderr[-1500:])
            m = np.asarray(Image.open(os.path.join(d, "out", "f.png.png"))) > 0
            coberta = (figura & m).sum() / figura.sum()
            iou = (figura & m).sum() / (figura | m).sum()
            print(f"\n[recorte] parede {fundo}: coberta {coberta:.3f}, IoU {iou:.3f}", flush=True)
            return coberta, iou
        finally:
            shutil.rmtree(d, ignore_errors=True)

    def test_parede_verde(self):
        coberta, iou = self._rodar((22, 88, 44), "verde")  # o verde-escuro de uma parede pintada
        self.assertGreaterEqual(coberta, 0.97)
        self.assertGreaterEqual(iou, 0.85)  # só o MediaPipe dá 0,74 nesta figura

    def test_parede_branca(self):
        coberta, iou = self._rodar((236, 236, 232), "branco")
        self.assertGreaterEqual(coberta, 0.97)
        self.assertGreaterEqual(iou, 0.85)


class MascaraDaChanceTest(unittest.TestCase):
    """A conta da máscara sem o MediaPipe: o limiar, o maior pedaço e a borda alargada."""

    def test_maior_pedaco_e_borda(self):
        try:
            import cv2  # noqa: F401
        except ImportError:
            # sem o OpenCV neste Python: o mesmo teste no Python da webcam (o do recorte de verdade)
            if not os.path.exists(FG.PYTHON_WEBCAM):
                self.skipTest("sem o OpenCV neste Python e sem o Python da webcam")
            r = subprocess.run([FG.PYTHON_WEBCAM, "-I", os.path.abspath(__file__), "MascaraDaChanceTest.test_maior_pedaco_e_borda"],
                               cwd=RAIZ, capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=300)
            self.assertEqual(r.returncode, 0, r.stderr[-1500:])
            self.assertIn("OK", r.stderr)
            self.assertNotIn("skipped", r.stderr)
            return
        c = np.zeros((200, 100), float)
        c[50:150, 30:70] = 0.9  # a pessoa
        c[5:10, 5:10] = 0.8  # um pedaço solto no fundo
        m = RP.mascara_da_chance(c)
        self.assertFalse(m[7, 7])  # o pedaço solto saiu
        self.assertTrue(m[50:150, 30:70].all())
        self.assertTrue(m[48, 50] and m[100, 28])  # a borda alargada em 3 px (1,5% de 200)
        self.assertFalse(m[44, 50])


if __name__ == "__main__":
    unittest.main()
