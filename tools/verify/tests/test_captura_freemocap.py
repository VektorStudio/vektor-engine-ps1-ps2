"""Testes da ponte com o FreeMoCap (tools/captura_pc/freemocap.py; DT-141). O formato é o da versão 2.0 alfa 25 que está
no PC do usuário (conferido numa gravação de verdade em 17/10): rtmpose_body_3d_xyz.npy (quadros × 27 × 3, milímetros,
o Z para cima) e os nomes no .csv. O servidor é falso (um http.server local), para o teste não depender da janela dele.
Rodar: python -m unittest tools/verify/tests/test_captura_freemocap.py"""

import json
import math
import os
import sys
import tempfile
import threading
import unittest
from http.server import BaseHTTPRequestHandler, HTTPServer
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / "tools"))

from captura_pc import esqueleto as E  # noqa: E402
from captura_pc import freemocap as FM  # noqa: E402
from captura_pc import sintetico as SY  # noqa: E402

NOMES = ["nose", "left_eye", "right_eye", "left_ear", "right_ear", "left_shoulder", "right_shoulder", "left_elbow", "right_elbow",
         "left_wrist", "right_wrist", "left_hip", "right_hip", "left_knee", "right_knee", "left_ankle", "right_ankle", "left_big_toe",
         "left_small_toe", "left_heel", "right_big_toe", "right_small_toe", "right_heel", "head_center", "neck_center", "trunk_center",
         "hips_center"]
DE_32 = {"nose": 27, "left_eye": 28, "right_eye": 30, "left_ear": 29, "right_ear": 31, "left_shoulder": 5, "right_shoulder": 12,
         "left_elbow": 6, "right_elbow": 13, "left_wrist": 7, "right_wrist": 14, "left_hip": 18, "right_hip": 22, "left_knee": 19,
         "right_knee": 23, "left_ankle": 20, "right_ankle": 24, "left_big_toe": 21, "left_small_toe": 21, "left_heel": 20,
         "right_big_toe": 25, "right_small_toe": 25, "right_heel": 24, "head_center": 26, "neck_center": 3, "trunk_center": 1,
         "hips_center": 0}


def gravacao_falsa(pasta: str, quadros: np.ndarray, plana: bool = False) -> None:
    """Uma gravação no formato do FreeMoCap a partir de quadros nos nossos 32 pontos (Y para cima, metros): em milímetros,
    o Z para cima (o inverso do giro da ponte)."""
    od = os.path.join(pasta, "output_data")
    os.makedirs(od, exist_ok=True)
    b = np.stack([quadros[:, DE_32[n]] for n in NOMES], axis=1)  # (q, 27, 3) no nosso espaço
    fm = np.stack([b[..., 0], -b[..., 2], b[..., 1]], axis=-1) * 1000.0  # o nosso (X, Y, Z) → o dele (x, -z, y)
    if plana:
        fm[..., 1] = 0.0
    np.save(os.path.join(od, "rtmpose_body_3d_xyz.npy"), fm)
    with open(os.path.join(od, "rtmpose_body_3d_xyz.csv"), "w", encoding="utf-8", newline="") as f:
        f.write("frame,keypoint,x,y,z\n")
        for q in range(len(fm)):
            for i, n in enumerate(NOMES):
                f.write(f"{q},{n},{fm[q, i, 0]},{fm[q, i, 1]},{fm[q, i, 2]}\n")


class LeituraTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.R = SY.esqueleto_sintetico()

    def tearDown(self):
        self.tmp.cleanup()

    def test_os_pontos_voltam_para_a_arvore_de_32_virados_para_a_frente(self):
        # a pessoa andando e virada 120° na gravação: a ponte devolve virada para +Z, a origem no quadril
        q = np.stack([SY.girar_y(SY.andar(self.R, t), math.radians(120)) for t in np.arange(0, 2, 1 / 30)])
        gravacao_falsa(self.tmp.name, q)
        nomes, corpo = FM.ler_corpo(self.tmp.name)
        self.assertEqual(nomes, NOMES)
        p = FM.para_32(nomes, corpo)
        self.assertEqual(p.shape, (60, 32, 3))
        np.testing.assert_allclose(p[:, 0], 0, atol=1e-9)
        self.assertAlmostEqual(E.guinada(p[0]), 0.0, places=6)
        # a origem é o meio dos quadris (a PELVIS da árvore de 32; o sintético põe o ponto 0 um pouco acima)
        esperado = SY.girar_y(q[0] - (q[0][18] + q[0][22]) / 2, -math.radians(120))
        for k in (5, 6, 7, 18, 19, 20, 21, 26):
            np.testing.assert_allclose(p[0, k], esperado[k], atol=1e-6)
        self.assertEqual(FM.conferir(corpo), [])

    def test_uma_camera_so_e_os_pontos_perdidos_sao_avisados(self):
        q = np.stack([self.R] * 10)
        gravacao_falsa(self.tmp.name, q, plana=True)
        nomes, corpo = FM.ler_corpo(self.tmp.name)
        corpo[3:5, 9] = np.nan  # o pulso esquerdo sumiu em 2 quadros
        avisos = FM.conferir(corpo)
        self.assertTrue(any("sem posição" in a for a in avisos))
        self.assertTrue(any("uma câmera só" in a for a in avisos))
        p = FM.para_32(nomes, corpo)
        self.assertFalse(np.isnan(p).any())  # preenchidos pelos vizinhos

    def test_trazer_grava_o_skel32_e_o_clipe_extra(self):
        q = np.stack([SY.andar(self.R, t) for t in np.arange(0, 1, 1 / 30)])
        gravacao_falsa(self.tmp.name, q)
        sessao = os.path.join(self.tmp.name, "sessao")
        os.makedirs(sessao)
        r = FM.trazer(self.tmp.name, sessao, "andar")
        self.assertEqual(r["quadros"], 30)
        fps, t, pts = E.ler_skel32(open(os.path.join(sessao, r["arquivo"]), "rb").read())
        self.assertEqual((fps, len(t)), (30, 30))
        extra = json.load(open(os.path.join(sessao, "clipes_extra.json"), encoding="utf-8"))
        self.assertEqual([c["nome"] for c in extra], ["andar"])
        FM.trazer(self.tmp.name, sessao, "andar")  # trazer de novo troca, não repete
        self.assertEqual(len(json.load(open(os.path.join(sessao, "clipes_extra.json"), encoding="utf-8"))), 1)

    def test_formato_diferente_e_recusado(self):
        od = os.path.join(self.tmp.name, "output_data")
        os.makedirs(od)
        np.save(os.path.join(od, "rtmpose_body_3d_xyz.npy"), np.zeros((3, 33, 3)))
        open(os.path.join(od, "rtmpose_body_3d_xyz.csv"), "w", encoding="utf-8").write("frame,keypoint,x,y,z\n0,nose,0,0,0\n")
        with self.assertRaisesRegex(FM.FreeMoCapErro, "formato do esqueleto mudou"):
            FM.ler_corpo(self.tmp.name)


class ServidorFalso(BaseHTTPRequestHandler):
    pedidos: list = []
    pasta = ""

    def log_message(self, *a):
        pass

    def _responder(self, obj):
        b = json.dumps(obj).encode()
        self.send_response(200)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(b)))
        self.end_headers()
        self.wfile.write(b)

    def do_GET(self):
        ServidorFalso.pedidos.append(("GET", self.path, None))
        if self.path == "/health":
            self._responder({"alive": True, "pid": 1})
        elif self.path.startswith("/freemocap/mocap/recording/synchronize/"):
            self._responder({"status": "completed"})
        else:
            self._responder({})

    def do_POST(self):
        corpo = json.loads(self.rfile.read(int(self.headers["Content-Length"])) or b"null")
        ServidorFalso.pedidos.append(("POST", self.path, corpo))
        if self.path.endswith("/synchronize"):
            self._responder({"job_id": "j1"})
        elif self.path.endswith("/import"):
            os.makedirs(os.path.join(ServidorFalso.pasta, "synchronized_videos"), exist_ok=True)
            self._responder({"success": True, "recording_path": ServidorFalso.pasta, "video_count": len(corpo["videoPaths"])})
        elif self.path.endswith("/process"):
            gravacao_falsa(ServidorFalso.pasta, np.stack([SY.esqueleto_sintetico()] * 5))
            self._responder({"success": True, "pipeline_id": "p1"})
        else:
            self._responder({})


class ClienteTests(unittest.TestCase):
    def test_enviar_sincroniza_importa_e_processa_sem_o_blender(self):
        with tempfile.TemporaryDirectory() as tmp:
            ServidorFalso.pedidos = []
            ServidorFalso.pasta = os.path.join(tmp, "gravacao")
            srv = HTTPServer(("127.0.0.1", 0), ServidorFalso)
            th = threading.Thread(target=srv.serve_forever, daemon=True)
            th.start()
            try:
                sessao = os.path.join(tmp, "sessao")
                os.makedirs(os.path.join(sessao, "videos"))
                open(os.path.join(sessao, "videos", "rotacao_frente.mp4"), "wb").write(b"x")
                webcam = os.path.join(tmp, "webcam.mp4")
                open(webcam, "wb").write(b"y")
                c = FM.Cliente(f"http://127.0.0.1:{srv.server_address[1]}")
                self.assertTrue(c.vivo())
                r = FM.enviar(sessao, [webcam], "brilho", "teste", cliente=c, fps=30)
                self.assertEqual(r["videos"], 2)
                caminhos = [p[1] for p in ServidorFalso.pedidos]
                self.assertIn("/freemocap/mocap/recording/synchronize", caminhos)
                imp = next(p[2] for p in ServidorFalso.pedidos if p[1].endswith("/import"))
                self.assertEqual(imp["syncJobId"], "j1")
                sinc = next(p[2] for p in ServidorFalso.pedidos if p[1].endswith("/synchronize"))
                self.assertEqual(sinc["method"], "brightness change detection")
                proc = next(p[2] for p in ServidorFalso.pedidos if p[1].endswith("/process"))
                self.assertFalse(proc["mocapTaskConfig"]["exportToBlender"])  # não abre o Blender no PC do usuário
                self.assertFalse(proc["mocapTaskConfig"]["autoOpenBlendFile"])
                self.assertTrue(os.path.isfile(os.path.join(r["gravacao"], "output_data", "rtmpose_body_3d_xyz.npy")))
            finally:
                srv.shutdown()

    def test_sem_o_servidor_avisa(self):
        c = FM.Cliente("http://127.0.0.1:9", tempo=2)
        with self.assertRaises(FM.FreeMoCapErro):
            c.vivo()


if __name__ == "__main__":
    unittest.main()
