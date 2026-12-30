"""Testes do Modelo 3D exato (item 57; tools/captura_pc/fotogrametria.py). O principal roda a fotogrametria de verdade (o
COLMAP e o OpenMVS de tools/fotogrametria, pela CPU) numa sessão sintética do jeito 1: um corpo conhecido fotografado de 3
alturas em volta, com a pose de cada foto no formato do ARCore e a profundidade; depois mede a malha contra a verdade.
Rodar: python -m unittest tools/verify/tests/test_captura_fotogrametria.py"""

import json
import math
import os
import shutil
import sys
import tempfile
import time
import unittest
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / "tools"))

from captura_pc import fotogrametria as FG  # noqa: E402
from captura_pc import sintetico_fotos as SF  # noqa: E402

# os mesmos bytes do teste do app (FotogrametriaTest.kt): 2x1, 1000 mm e "sem medida"
D16_OURO = bytes.fromhex("44313600" "02000000" "01000000" "e803" "0000")

FER = FG.ferramentas()


class NucleoTest(unittest.TestCase):
    def test_d16_igual_ao_app(self):
        with tempfile.TemporaryDirectory() as d:
            p = os.path.join(d, "a.d16")
            FG.gravar_d16(p, np.array([[1000, 0]], np.uint16))
            self.assertEqual(Path(p).read_bytes(), D16_OURO)
            self.assertEqual(FG.ler_d16(p).tolist(), [[1000.0, 0.0]])
            Path(p).write_bytes(D16_OURO[:-1])
            with self.assertRaises(ValueError):
                FG.ler_d16(p)

    def test_quaternio_ida_e_volta(self):
        for c in (np.array([1.7, 0.6, 0.2]), np.array([-0.3, 1.75, -1.6]), np.array([0.0, 1.2, -1.7])):
            R = SF.pose_olhando(c)
            self.assertAlmostEqual(float(np.linalg.det(R)), 1.0, places=6)
            np.testing.assert_allclose(FG.matriz_de_quaternio(*FG.quaternio_de_matriz(R)), R, atol=1e-9)

    def test_semelhanca_acha_escala_giro_e_posicao(self):
        rng = np.random.default_rng(1)
        a = rng.normal(size=(30, 3))
        ang = 0.7
        R = np.array([[math.cos(ang), 0, math.sin(ang)], [0, 1, 0], [-math.sin(ang), 0, math.cos(ang)]])
        b = 2.5 * (R @ a.T).T + np.array([1.0, -2.0, 0.5])
        s, R2, t = FG.semelhanca(a, b)
        self.assertAlmostEqual(s, 2.5, places=9)
        np.testing.assert_allclose(R2, R, atol=1e-9)
        np.testing.assert_allclose(t, [1.0, -2.0, 0.5], atol=1e-9)

    def test_pedacos_pequenos_saem_e_os_grandes_ficam(self):
        # dois pedaços grandes (o corpo e um braço solto) e um triângulo solto (a sujeira)
        f = np.array([[0, 1, 2]] * 60 + [[3, 4, 5]] * 50 + [[6, 7, 8]])
        m = FG._pedacos_grandes(f, 9)
        self.assertEqual(int(m.sum()), 110)
        self.assertFalse(m[-1])

    def test_obj_ida_e_volta(self):
        with tempfile.TemporaryDirectory() as d:
            m = FG.Malha(np.array([[0, 0, 0], [1, 0, 0], [0, 1, 0.0]]), np.array([[0, 1, 2]]), np.array([[0, 0], [1, 0], [0, 1.0]]), np.array([[0, 1, 2]]))
            FG.gravar_obj(m, os.path.join(d, "x.obj"), "x.png")
            Path(d, "x.png").write_bytes(b"")
            r = FG.ler_obj(os.path.join(d, "x.obj"))
            np.testing.assert_allclose(r.v, m.v)
            self.assertEqual(r.f.tolist(), [[0, 1, 2]])
            self.assertEqual(r.ft.tolist(), [[0, 1, 2]])
            self.assertTrue(r.textura.endswith("x.png"))

    def test_cima_pelo_anel_das_cameras(self):
        # 3 anéis no mundo do COLMAP (sem escala, o cima apontando para um lado qualquer): o eixo volta como o cima
        G = FG._giro_entre(np.array([0.0, 1.0, 0.0]), np.array([0.3, -0.2, 0.93]))
        imgs = {}
        for i, (_, _, c, Rc, _) in enumerate(SF.cameras_em_volta(por_volta=12)):
            Rw = G @ Rc                     # a câmera no mundo girado (as colunas: direita, cima, trás)
            cw = G @ c * 0.4
            # o COLMAP guarda o mundo→câmera com o Y da câmera para baixo e o Z para a frente
            Rcm = (Rw @ np.diag([1.0, -1.0, -1.0])).T
            imgs[f"f_{i:03d}.jpg"] = (Rcm, -Rcm @ cw)
        cima = FG._cima_das_cameras(imgs)
        np.testing.assert_allclose(cima, G @ np.array([0.0, 1.0, 0.0]), atol=0.02)


@unittest.skipUnless(FER["colmap"] and FER["openmvs"], "falta a fotogrametria: sh tools/fotogrametria_setup/instalar.sh")
class FotogrametriaDeVerdadeTest(unittest.TestCase):
    """A sessão sintética pelo COLMAP e pelo OpenMVS de verdade (uns 3 minutos nesta máquina, tudo pela CPU)."""

    @classmethod
    def setUpClass(cls):
        cls.dir = tempfile.mkdtemp(prefix="exato_")
        t0 = time.time()
        cls.verdade = SF.gerar(os.path.join(cls.dir, "sessao"), por_volta=24)
        cls.t_sintetico = time.time() - t0
        cls.rel = FG.gerar_exato(os.path.join(cls.dir, "sessao"), os.path.join(cls.dir, "saida"))
        print(f"\n[fotogrametria] sintético {cls.t_sintetico:.0f} s; tempos {json.dumps(cls.rel['tempos_s'])}", flush=True)

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.dir, ignore_errors=True)

    def _medir(self, nome):
        m = FG.ler_obj(os.path.join(self.dir, "saida", nome))
        r = SF.medir_contra_verdade(m.v, m.f, self.verdade["pecas"])
        print(f"[fotogrametria] {nome}: {len(m.f)} triângulos, {json.dumps(r)}", flush=True)
        return m, r

    def test_todas_as_fotos_entram_e_as_poses_do_arcore_casam(self):
        self.assertEqual(self.rel["fotos"], 72)
        self.assertGreaterEqual(self.rel["fotos_com_pose"], 70)
        ar = self.rel["exato"]["arcore"]
        self.assertLess(ar["erro_medio_cm"], 1.0)
        pr = self.rel["exato"]["profundidade"]
        self.assertLess(abs(pr["razao_mediana"] - 1), 0.02)
        self.assertLess(pr["diferenca_mediana_cm"], 1.0)

    def test_malha_exata_contra_a_verdade(self):
        m, r = self._medir("modelo_exato.obj")
        self.assertLess(r["precisao_media_cm"], 1.0)
        self.assertLess(r["precisao_p90_cm"], 1.5)
        self.assertGreater(r["completude"], 0.95)
        self.assertLess(abs(r["altura_m"] - r["altura_verdade_m"]), 0.025)
        self.assertLess(abs(r["largura_m"] - r["largura_verdade_m"]), 0.025)  # os braços ficaram (eram pedaços separados)
        self.assertTrue(os.path.exists(os.path.join(self.dir, "saida", self.rel["exato"]["textura"])))
        self.assertIsNotNone(m.ft)

    def test_malha_leve_para_as_reducoes(self):
        m, r = self._medir("modelo_leve.obj")
        self.assertLessEqual(len(m.f), 61000)
        self.assertLess(r["precisao_media_cm"], 1.2)
        self.assertGreater(r["completude"], 0.9)

    def test_o_centro_errado_do_app_vira_o_da_malha(self):
        # DT-392: o app marcou o centro 1 m ao lado da pessoa; no "auto" vale o da malha (com o aviso), no "app" o do app
        imgs = FG._ler_imagens_txt(os.path.join(self.dir, "saida", "trabalho", "esparso_txt_0", "images.txt"))
        bruta = os.path.join(self.dir, "saida", "trabalho", "exato.obj")
        for modo, quer in (("auto", "malha"), ("malha", "malha"), ("app", "app")):
            tr = tempfile.mkdtemp(dir=self.dir)
            info = FG.preparar(os.path.join(self.dir, "sessao"), tr)
            info["centro"] = np.array([1.0, 0.9, 0.0])
            m, rel = FG.colocar_de_pe(FG.ler_obj(bruta), info, imgs, modo)
            self.assertEqual(rel["centro"], quer)
            r = SF.medir_contra_verdade(m.v, m.f, self.verdade["pecas"])
            if quer == "malha":
                self.assertGreater(r["completude"], 0.95, modo)
                self.assertTrue(modo != "auto" or any("valeu o da malha" in a for a in info["avisos"]))
            else:
                self.assertLess(r["completude"], 0.9)  # o cilindro em volta do centro errado corta o corpo
        with self.assertRaises(FG.FotogrametriaErro):
            FG.gerar_exato(os.path.join(self.dir, "sessao"), os.path.join(self.dir, "x"), centro="meio")

    def test_sem_arcore_o_cima_pelas_cameras_e_a_escala_pela_altura(self):
        # a mesma reconstrução sem as poses e sem a profundidade (o celular fora da lista do ARCore): a escala é a altura
        # que a pessoa digitou (aqui a verdadeira) e o cima é o eixo do anel das câmeras
        tr = tempfile.mkdtemp(dir=self.dir)
        info = FG.preparar(os.path.join(self.dir, "sessao"), tr)
        info.update(refs={}, prof={}, altura_pessoa=self.verdade["altura_m"])
        imgs = FG._ler_imagens_txt(os.path.join(self.dir, "saida", "trabalho", "esparso_txt_0", "images.txt"))
        m, rel = FG.colocar_de_pe(FG.ler_obj(os.path.join(self.dir, "saida", "trabalho", "exato.obj")), info, imgs)
        r = SF.medir_contra_verdade(m.v, m.f, self.verdade["pecas"])
        print(f"[fotogrametria] sem ARCore: {json.dumps(r)}", flush=True)
        self.assertIn("escala_pela_altura", rel)
        self.assertEqual(rel.get("frente"), "a média dos ângulos das fotos")
        # a frente e o cima não dependem das fotos da frente: sem as 9 delas (3 em cada volta) fora do COLMAP, o mesmo
        # resultado (a frente pela média dos ângulos de todas, o cima pelo plano de cada volta)
        fora = {f"f_{i:03d}.jpg" for i in (0, 1, 23, 24, 25, 47, 48, 49, 71)}
        sem = {n: x for n, x in imgs.items() if n not in fora}
        m2, _ = FG.colocar_de_pe(FG.ler_obj(os.path.join(self.dir, "saida", "trabalho", "exato.obj")), info, sem)
        r2 = SF.medir_contra_verdade(m2.v, m2.f, self.verdade["pecas"])
        self.assertLess(abs(r2["precisao_media_cm"] - r["precisao_media_cm"]), 0.2)
        self.assertLess(r["precisao_media_cm"], 1.5)
        self.assertGreater(r["completude"], 0.9)
        self.assertLess(abs(r["largura_m"] - r["largura_verdade_m"]), 0.04)


if __name__ == "__main__":
    unittest.main()
