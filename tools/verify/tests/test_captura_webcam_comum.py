"""O comum das duas webcams do PC (05/11/2026; tools/captura_webcam/webcam_comum.py): o temporizador (o número na tela,
a fala de cada número e o "Já!"), a maior resolução que a webcam confirma, a seleção do quadro mais nítido de cada
trecho sem guardar o vídeo inteiro, e as opções novas das duas linhas de comando (o --temporizador, o --fundo no
manifesto). Sem webcam: um relógio de mentira e uma webcam de mentira.

Rodar: python -m unittest tools/verify/tests/test_captura_webcam_comum.py"""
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
sys.path.insert(0, os.path.join(RAIZ, "tools", "captura_webcam"))

import webcam_comum as WC  # noqa: E402
from captura_pc import fotogrametria as FG  # noqa: E402
from captura_pc import webcam_modelo as WM  # noqa: E402

WEBCAM_PY = os.path.join(RAIZ, "tools", "captura_pc", "webcam_modelo.py")
BVH_PY = os.path.join(RAIZ, "tools", "captura_webcam", "webcam_bvh.py")


def _no_venv(teste):
    """Roda [teste] (Classe.metodo deste arquivo) no Python da webcam, o que tem o OpenCV; True se passou."""
    r = subprocess.run([FG.PYTHON_WEBCAM, "-I", os.path.abspath(__file__), teste], cwd=RAIZ, capture_output=True, text=True,
                       encoding="utf-8", errors="replace", timeout=300)
    return r.returncode == 0 and "OK" in r.stderr and "skipped" not in r.stderr, r.stderr[-1500:]


class TemporizadorTest(unittest.TestCase):
    def test_conta_fala_e_libera(self):
        v = WC.Voz(ligada=False)
        t = WC.Temporizador(3, v, bipar=False)
        mostrados = [t.passo(x) for x in (100.0, 100.4, 101.0, 101.5, 102.0, 102.9, 103.0, 103.2)]
        self.assertEqual(mostrados, [3, 3, 2, 2, 1, 1, 0, 0])
        self.assertEqual(v.falas, ["três", "dois", "um", "Já!"])  # 3 s: só os números, sem a frase longa

    def test_longo_avisa_antes_e_conta_os_ultimos_cinco(self):
        v = WC.Voz(ligada=False)
        t = WC.Temporizador(12, v, bipar=False, aviso="Fique de corpo inteiro.")
        for k in range(0, 13):
            t.passo(50.0 + k)
        self.assertEqual(v.falas[0], "Fique de corpo inteiro. Gravando em doze segundos.")
        self.assertEqual(v.falas[1:], ["cinco", "quatro", "três", "dois", "um", "Já!"])

    def test_sem_temporizador_libera_na_hora(self):
        self.assertEqual(WC.Temporizador(0, None, bipar=False).passo(7.0), 0)

    def test_a_caixa_diz_o_quarto_da_volta(self):
        self.assertTrue(WC.quarto_da_volta(0.0).startswith("1/4"))
        self.assertTrue(WC.quarto_da_volta(0.3).startswith("2/4"))
        self.assertTrue(WC.quarto_da_volta(0.6).startswith("3/4"))
        self.assertTrue(WC.quarto_da_volta(0.99).startswith("4/4"))
        self.assertTrue(WC.quarto_da_volta(1.2).startswith("4/4"))  # o último quadro, um pouco depois do fim

    def test_as_opcoes_sao_as_do_celular(self):
        self.assertEqual(WC.OPCOES_TEMPORIZADOR, (3, 5, 10, 12))


class MelhorPorTrechoTest(unittest.TestCase):
    def test_guarda_o_mais_nitido_de_cada_trecho_quando_ele_fecha(self):
        gravados = {}
        sel = WM.MelhorPorTrecho(4, 4.0, lambda k, q: gravados.__setitem__(k, int(q[0, 0])))
        for i in range(40):  # 4 s a 10 quadros por segundo; o nítido é o 7º de cada segundo
            t = i / 10
            nit = 50.0 if i % 10 == 7 else 5.0
            sel.ver(t, nit, np.full((2, 2), i, np.uint8))
            if i == 15:
                self.assertEqual(sorted(gravados), [0])  # o 1º trecho já foi para o disco; o 2º ainda está aberto
        sel.fechar()
        self.assertEqual(gravados, {0: 7, 1: 17, 2: 27, 3: 37})
        self.assertEqual([round(t, 1) for t, _ in sel.feitos], [0.7, 1.7, 2.7, 3.7])


class WebcamDeMentira:
    """Aceita só 1920x1080 e 1280x720; qualquer outro pedido fica no anterior (como a webcam USB faz)."""

    def __init__(self):
        self.w, self.h = 640, 480
        self.pedido = [640, 480]

    def set(self, prop, valor):
        import cv2

        if prop == cv2.CAP_PROP_FRAME_WIDTH:
            self.pedido[0] = int(valor)
        elif prop == cv2.CAP_PROP_FRAME_HEIGHT:
            self.pedido[1] = int(valor)
            if tuple(self.pedido) in ((1920, 1080), (1280, 720)):
                self.w, self.h = self.pedido
        return True

    def read(self):
        return True, np.zeros((self.h, self.w, 3), np.uint8)


class MaiorResolucaoTest(unittest.TestCase):
    def test_fica_com_a_maior_que_o_quadro_confirma(self):
        try:
            import cv2  # noqa: F401
        except ImportError:
            if not os.path.exists(FG.PYTHON_WEBCAM):
                self.skipTest("sem o OpenCV neste Python e sem o Python da webcam")
            ok, err = _no_venv("MaiorResolucaoTest.test_fica_com_a_maior_que_o_quadro_confirma")
            self.assertTrue(ok, err)
            return
        self.assertEqual(WC.maior_resolucao(WebcamDeMentira()), (1920, 1080))  # o 4K e o 1440p não vieram
        self.assertEqual(WC.maior_resolucao(WebcamDeMentira(), maximo=(1280, 720)), (1280, 720))


@unittest.skipUnless(os.path.exists(FG.PYTHON_WEBCAM), "falta o Python da webcam (tools/captura_webcam/.venv)")
class LinhaDeComandoTest(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.mkdtemp(prefix="webcam_comum_")

    def tearDown(self):
        shutil.rmtree(self.dir, ignore_errors=True)

    def _rodar(self, *args):
        return subprocess.run([FG.PYTHON_WEBCAM, "-I", *args], capture_output=True, text=True, encoding="utf-8",
                              errors="replace", timeout=300)

    def test_o_fundo_vai_para_o_manifesto_e_o_recorte(self):
        video = os.path.join(self.dir, "giro.avi")
        gerar = ("import cv2, numpy as np, sys\n"
                 "w = cv2.VideoWriter(sys.argv[1], cv2.VideoWriter_fourcc(*'MJPG'), 30, (320, 240))\n"
                 "rng = np.random.default_rng(2)\n"
                 "[w.write((rng.random((240, 320, 3)) * 255).astype(np.uint8)) for _ in range(90)]\n"
                 "w.release()\n")
        self.assertEqual(self._rodar("-c", gerar, video).returncode, 0)
        sessao = os.path.join(self.dir, "s")
        r = self._rodar(WEBCAM_PY, "--saida", sessao, "--video", video, "--fotos", "9", "--fundo", "verde", "--temporizador", "5")
        self.assertEqual(r.returncode, 0, r.stderr[-1500:])
        with open(os.path.join(sessao, "manifesto.json"), encoding="utf-8") as fp:
            man = json.load(fp)
        self.assertEqual(man["fundo"], "verde")
        self.assertEqual(man["temporizador"], 0)  # um vídeo gravado não tem contagem
        info = FG.preparar(sessao, os.path.join(self.dir, "t"), recorte=False)
        self.assertEqual(info["fundo"], "verde")  # a fotogrametria passa a parede para o recorte
        self.assertEqual(info["n"], 9)

    def test_temporizador_fora_das_opcoes_e_recusado(self):
        r = self._rodar(WEBCAM_PY, "--saida", os.path.join(self.dir, "x"), "--video", "v.mp4", "--temporizador", "7")
        self.assertNotEqual(r.returncode, 0)
        self.assertIn("--temporizador", r.stderr)
        r = self._rodar(BVH_PY, "--entrada", "v.mp4", "--saida", os.path.join(self.dir, "x.bvh"), "--temporizador", "7")
        self.assertNotEqual(r.returncode, 0)
        self.assertIn("--temporizador", r.stderr)


if __name__ == "__main__":
    unittest.main()
