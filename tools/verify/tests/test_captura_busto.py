"""O rosto e busto pela webcam (05/11/2026; tools/captura_pc/webcam_modelo.py --alvo busto e a escala pelos olhos na
fotogrametria). A webcam comum de perto: a sessão diz o alvo, a volta e a foto de frente; a escala sai da distância
entre as pupilas, triangulada das fotos (aqui, câmeras de mentira em meia volta e em volta inteira, com ruído nos olhos e
vistas de costas com os olhos chutados); o recorte acha a pessoa e os olhos numa foto só de cabeça e ombros.

Rodar: python -m unittest tools/verify/tests/test_captura_busto.py"""
from __future__ import annotations

import json
import math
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

WEBCAM_PY = os.path.join(RAIZ, "tools", "captura_pc", "webcam_modelo.py")
FIGURA = os.path.join(RAIZ, "biblioteca_conceitos", "hollow", "personagens", "claire_apose_frente.png")


def _cameras_em_volta(n: int, graus: float, raio: float, inicio: float = 0.0):
    """[n] câmeras num arco de [graus] em volta da origem, olhando para ela (o mundo: Y para cima, a pessoa olha +Z)."""
    cams = {}
    for i in range(n):
        a = math.radians(inicio + graus * i / max(1, n - (0 if graus >= 360 else 1)))
        c = np.array([raio * math.sin(a), 0.05, raio * math.cos(a)])
        z = -c / np.linalg.norm(c)  # o eixo da câmera aponta para a pessoa
        x = np.cross(np.array([0.0, -1.0, 0.0]), z)
        x /= np.linalg.norm(x)
        y = np.cross(z, x)
        R = np.vstack([x, y, z])  # mundo → câmera
        cams[f"f_{i:03d}.jpg"] = (R, -R @ c, a)
    return cams


class EscalaPelosOlhosTest(unittest.TestCase):
    LENTE = (1660.0, 1660.0, 960.0, 540.0)

    def _olhos(self, cams, escala, ruido_px, rng):
        """Os olhos vistos em cada câmera (o mundo do COLMAP tem uma escala qualquer): nas de costas, o MediaPipe chuta."""
        fx, fy, cx, cy = self.LENTE
        olho_e = np.array([0.0315, 0.0, 0.09]) * escala  # o esquerdo da pessoa em +X; 6,3 cm entre os dois
        olho_d = np.array([-0.0315, 0.0, 0.09]) * escala
        col, olhos = {}, {}
        for nome, (R, t, a) in cams.items():
            t = t * escala
            col[nome] = (R, t)
            pts = []
            de_frente = math.cos(a) > 0.2
            for X in (olho_e, olho_d):
                q = R @ X + t
                x, y = fx * q[0] / q[2] + cx, fy * q[1] / q[2] + cy
                if not de_frente:
                    x, y = rng.uniform(0, 1920), rng.uniform(0, 1080)  # de costas: um chute, às vezes "visível"
                pts.append([x + rng.normal(0, ruido_px), y + rng.normal(0, ruido_px), 0.95 if de_frente or rng.random() < 0.4 else 0.2])
            olhos[nome] = pts
        return col, olhos

    def test_meia_volta_acha_a_distancia_entre_as_pupilas(self):
        rng = np.random.default_rng(3)
        col, olhos = self._olhos(_cameras_em_volta(60, 180, 0.7, -90), 3.7, 2.0, rng)
        r = FG.distancia_dos_olhos(col, olhos, self.LENTE)
        self.assertIsNotNone(r)
        print(f"\n[busto] meia volta: {r['d'] / 3.7 * 100:.2f} cm, vistas {r['vistas']}, erro {r['erro_px']} px", flush=True)
        self.assertAlmostEqual(r["d"] / 3.7, 0.063, delta=0.063 * 0.05)  # 5% com 2 px de ruído

    def test_volta_inteira_tira_os_chutes_de_costas(self):
        rng = np.random.default_rng(4)
        col, olhos = self._olhos(_cameras_em_volta(96, 360, 0.7), 0.42, 2.0, rng)
        r = FG.distancia_dos_olhos(col, olhos, self.LENTE)
        self.assertIsNotNone(r)
        print(f"\n[busto] volta inteira: {r['d'] / 0.42 * 100:.2f} cm, vistas {r['vistas']}, erro {r['erro_px']} px", flush=True)
        self.assertAlmostEqual(r["d"] / 0.42, 0.063, delta=0.063 * 0.05)
        self.assertLess(max(r["erro_px"]), 6)

    def test_poucas_vistas_nao_inventa(self):
        rng = np.random.default_rng(5)
        col, olhos = self._olhos(_cameras_em_volta(2, 30, 0.7, -15), 1.0, 1.0, rng)
        self.assertIsNone(FG.distancia_dos_olhos(col, olhos, self.LENTE))

    def test_le_a_lente_refinada_do_colmap(self):
        d = tempfile.mkdtemp(prefix="cams_")
        try:
            p = os.path.join(d, "cameras.txt")
            with open(p, "w", encoding="utf-8") as fp:
                fp.write("# Camera list\n1 PINHOLE 1920 1080 1701.5 1702.25 960 540\n")
            self.assertEqual(FG._ler_cameras_txt(p), (1701.5, 1702.25, 960.0, 540.0))
            self.assertIsNone(FG._ler_cameras_txt(os.path.join(d, "nao.txt")))
        finally:
            shutil.rmtree(d, ignore_errors=True)


@unittest.skipUnless(os.path.exists(FG.PYTHON_WEBCAM), "falta o Python da webcam (tools/captura_webcam/.venv)")
class SessaoDoBustoTest(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.mkdtemp(prefix="busto_")

    def tearDown(self):
        shutil.rmtree(self.dir, ignore_errors=True)

    def _video(self):
        video = os.path.join(self.dir, "giro.avi")
        gerar = ("import cv2, numpy as np, sys\n"
                 "w = cv2.VideoWriter(sys.argv[1], cv2.VideoWriter_fourcc(*'MJPG'), 30, (320, 240))\n"
                 "rng = np.random.default_rng(2)\n"
                 "[w.write((rng.random((240, 320, 3)) * 255).astype(np.uint8)) for _ in range(150)]\n"
                 "w.release()\n")
        r = subprocess.run([FG.PYTHON_WEBCAM, "-I", "-c", gerar, video], capture_output=True, text=True, timeout=120)
        self.assertEqual(r.returncode, 0, r.stderr[-800:])
        return video

    def test_a_meia_volta_marca_o_busto_e_a_foto_de_frente_do_meio(self):
        sessao = os.path.join(self.dir, "s")
        r = subprocess.run([FG.PYTHON_WEBCAM, "-I", WEBCAM_PY, "--saida", sessao, "--video", self._video(), "--alvo", "busto",
                            "--volta", "meia", "--pupilas", "6.1", "--fotos", "20"], capture_output=True, text=True,
                           encoding="utf-8", errors="replace", timeout=300)
        self.assertEqual(r.returncode, 0, r.stderr[-1500:])
        with open(os.path.join(sessao, "manifesto.json"), encoding="utf-8") as fp:
            man = json.load(fp)
        self.assertEqual((man["alvo"], man["volta"], man["pupilas_cm"]), ("busto", "meia", 6.1))
        with open(os.path.join(sessao, "fotogrametria", "poses.json"), encoding="utf-8") as fp:
            P = json.load(fp)
        self.assertEqual(P["frente_foto"], "f_010.jpg")  # a do meio das 20
        info = FG.preparar(sessao, os.path.join(self.dir, "t"), recorte=False)
        self.assertEqual(info["alvo"], "busto")
        self.assertAlmostEqual(info["pupilas_m"], 0.061)
        self.assertEqual(info["frente_foto"], "f_010.jpg")

    def test_o_corpo_continua_como_era(self):
        sessao = os.path.join(self.dir, "c")
        r = subprocess.run([FG.PYTHON_WEBCAM, "-I", WEBCAM_PY, "--saida", sessao, "--video", self._video(), "--fotos", "10"],
                           capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=300)
        self.assertEqual(r.returncode, 0, r.stderr[-1500:])
        with open(os.path.join(sessao, "fotogrametria", "poses.json"), encoding="utf-8") as fp:
            self.assertEqual(json.load(fp)["frente_foto"], "f_000.jpg")
        self.assertEqual(FG.preparar(sessao, os.path.join(self.dir, "t2"), recorte=False)["alvo"], "corpo")

    def test_pupilas_fora_da_faixa_e_recusado(self):
        r = subprocess.run([FG.PYTHON_WEBCAM, "-I", WEBCAM_PY, "--saida", os.path.join(self.dir, "x"), "--video", "v.mp4",
                            "--alvo", "busto", "--pupilas", "12"], capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=120)
        self.assertNotEqual(r.returncode, 0)
        self.assertIn("--pupilas", r.stderr)


@unittest.skipUnless(os.path.exists(FG.PYTHON_WEBCAM) and os.path.exists(FIGURA), "falta o Python da webcam ou a figura de teste")
class RecorteDoBustoTest(unittest.TestCase):
    """Uma foto só de cabeça e ombros (o recorte de cima da Claire, aumentado como a webcam a 70 cm): o MediaPipe ainda
    acha a pessoa, a máscara cobre o busto e os dois olhos saem visíveis, o esquerdo dela à direita na foto."""

    def test_busto_de_perto_tem_mascara_e_olhos(self):
        from PIL import Image

        d = tempfile.mkdtemp(prefix="recbusto_")
        try:
            with Image.open(FIGURA) as im:
                rgb = np.asarray(im.convert("RGB"))
            fig = rgb.min(axis=2) < 235
            ys, xs = np.nonzero(fig)
            topo, alt = ys.min(), ys.max() - ys.min()
            cx = int(xs.mean())
            lado = int(alt * 0.42)  # a cabeça e os ombros: o terço de cima do corpo
            y0 = max(0, topo - lado // 10)
            corte = rgb[y0: y0 + lado, max(0, cx - lado * 8 // 9): cx + lado * 8 // 9]
            busto = Image.fromarray(np.ascontiguousarray(corte)).resize((1600, int(1600 * corte.shape[0] / corte.shape[1])))
            os.makedirs(os.path.join(d, "in"))
            busto.save(os.path.join(d, "in", "b.png"))
            olhos_json = os.path.join(d, "olhos.json")
            r = subprocess.run([FG.PYTHON_WEBCAM, "-I", FG.RECORTE_PY, "--entrada", os.path.join(d, "in"), "--saida", os.path.join(d, "out"),
                                "--olhos-json", olhos_json], capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=300)
            self.assertEqual(r.returncode, 0, r.stderr[-1500:])
            cob = json.loads([l for l in r.stdout.splitlines() if l.startswith("{")][-1])["b.png"]
            with open(olhos_json, encoding="utf-8") as fp:
                olhos = json.load(fp)["b.png"]
            print(f"\n[busto] recorte de perto: cobertura {cob}, olhos {olhos}", flush=True)
            self.assertIsNotNone(cob)
            self.assertIsNotNone(olhos)
            (xe, ye, ve), (xd, yd, vd) = olhos
            self.assertGreater(min(ve, vd), 0.8)
            self.assertGreater(xe, xd)  # o olho esquerdo da pessoa fica à direita na foto de frente
            self.assertGreater(xe - xd, busto.width * 0.03)
        finally:
            shutil.rmtree(d, ignore_errors=True)


if __name__ == "__main__":
    unittest.main()
