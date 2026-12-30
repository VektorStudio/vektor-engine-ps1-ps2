"""A webcam como fonte do Modelo 3D exato (05/11/2026; tools/captura_pc/webcam_modelo.py). Sem webcam ligada: uma sequência
de quadros no lugar do vídeo, com metade deles borrada; a sessão sai no formato do jeito 1 sem o ARCore, com o quadro mais
nítido de cada trecho, e a fotogrametria a lê (o preparar).

Rodar: python -m unittest tools/verify/tests/test_captura_webcam_modelo.py"""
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

WEBCAM_PY = os.path.join(RAIZ, "tools", "captura_pc", "webcam_modelo.py")


class EscolherTest(unittest.TestCase):
    def test_um_por_trecho_o_mais_nitido(self):
        from captura_pc import webcam_modelo as WM

        q = [(i / 30, 100.0 if i % 5 == 3 else 10.0) for i in range(300)]  # 10 s; o nítido é o 3º de cada 5
        esc = WM.escolher(q, 20)
        self.assertEqual(len(esc), 20)
        self.assertTrue(all(i % 5 == 3 for i in esc), esc)
        self.assertEqual(esc, sorted(esc))


@unittest.skipUnless(os.path.exists(FG.PYTHON_WEBCAM), "falta o Python da webcam (tools/captura_webcam/.venv)")
class SessaoDaWebcamTest(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.mkdtemp(prefix="webcam_modelo_")

    def tearDown(self):
        shutil.rmtree(self.dir, ignore_errors=True)

    def test_sequencia_vira_sessao_que_a_fotogrametria_le(self):
        # o vídeo (gravado pelo OpenCV do Python da webcam): 120 quadros a 30 por segundo; nos trechos de 4 quadros, só o
        # 1º é nítido (o do meio do giro sai borrado), e a webcam guarda 1 quadro a cada 2
        video = os.path.join(self.dir, "giro.avi")
        gerar = """
import cv2, numpy as np, sys
rng = np.random.default_rng(1)
base = (rng.random((240, 320, 3)) * 255).astype(np.uint8)
w = cv2.VideoWriter(sys.argv[1], cv2.VideoWriter_fourcc(*"MJPG"), 30, (320, 240))
for i in range(120):
    q = np.roll(base, i * 3, axis=1)
    if i % 4:
        q = cv2.GaussianBlur(q, (0, 0), 4)
    w.write(q)
w.release()
"""
        g = subprocess.run([FG.PYTHON_WEBCAM, "-I", "-c", gerar, video], capture_output=True, text=True, timeout=120)
        self.assertEqual(g.returncode, 0, g.stderr[-1000:])
        sessao = os.path.join(self.dir, "sessao")
        r = subprocess.run([FG.PYTHON_WEBCAM, "-I", WEBCAM_PY, "--saida", sessao, "--video", video,
                            "--segundos", "100", "--fotos", "12", "--altura", "1.62", "--abertura", "70"],
                           capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=300)
        self.assertEqual(r.returncode, 0, r.stderr[-2000:])
        res = json.loads([l for l in r.stdout.splitlines() if l.startswith("{")][-1])
        print(f"\n[webcam] {json.dumps(res)}", flush=True)
        self.assertEqual(res["fotos"], 12)
        with open(os.path.join(sessao, "fotogrametria", "poses.json"), encoding="utf-8") as fp:
            P = json.load(fp)
        self.assertEqual(P["jeito"], "webcam")
        self.assertFalse(P["arcore"])
        self.assertAlmostEqual(P["intrinsecos"]["fx"], 160 / np.tan(np.radians(35)), places=1)
        with open(os.path.join(sessao, "manifesto.json"), encoding="utf-8") as fp:
            self.assertAlmostEqual(json.load(fp)["altura_pessoa"], 1.62)
        # o mais nítido de cada trecho: o quadro nítido (o 1º de cada 4, no tempo i/30) e não o borrado do lado
        self.assertTrue(all(round(f["t"] * 30) % 4 == 0 for f in P["fotos"]), [f["t"] for f in P["fotos"]])
        nit = [f["nitidez"] for f in P["fotos"]]
        self.assertGreater(min(nit), 0)
        # a fotogrametria lê a sessão (sem o recorte: a sequência não tem pessoa)
        info = FG.preparar(sessao, os.path.join(self.dir, "trabalho"), recorte=False)
        self.assertEqual(info["jeito"], "webcam")
        self.assertEqual(info["n"], 12)
        self.assertFalse(info["lente_exata"])  # o COLMAP refina a focal
        self.assertEqual(info["refs"], {})

    def test_fonte_que_nao_abre(self):
        r = subprocess.run([FG.PYTHON_WEBCAM, "-I", WEBCAM_PY, "--saida", os.path.join(self.dir, "s"),
                            "--video", os.path.join(self.dir, "nao_existe.mp4")],
                           capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=120)
        self.assertNotEqual(r.returncode, 0)
        self.assertIn("não abri a fonte", r.stderr)


if __name__ == "__main__":
    unittest.main()
