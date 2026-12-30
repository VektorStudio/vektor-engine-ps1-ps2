"""HL0 (21/11): o alvo do percurso do PS2 pelo projeto (a exceção dos 30 fps do porte do HL2) e a regra 5 como padrão."""
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

from tools.verify import ps2  # noqa: E402

HL2 = {"fps_alvo": {"media": 28, "quadro_maximo_ms": 50, "motivo": "porte do HL2 a 30 fps fixos (usuário, 20/11)"}}


def percurso(*pontos):
    linhas = [f"PS2ENGINE:LUA PERCURSO sala1 0 0 {fps} {pior}" for fps, pior in pontos]
    return linhas + ["PS2ENGINE:LUA PERCURSO FIM"]


class TestFpsAlvo(unittest.TestCase):
    def test_sem_alvo_vale_a_regra_5(self):
        self.assertEqual(ps2.alvo_de_fps({}), ((58.0, 20.0), []))
        self.assertEqual(ps2.alvo_de_fps(None), ((58.0, 20.0), []))

    def test_alvo_do_hl2(self):
        self.assertEqual(ps2.alvo_de_fps(HL2), ((28.0, 50.0), []))

    def test_sem_motivo_nao_vale(self):
        alvo, probs = ps2.alvo_de_fps({"fps_alvo": {"media": 28, "quadro_maximo_ms": 50}})
        self.assertEqual(alvo, (58.0, 20.0))
        self.assertTrue(probs)

    def test_abaixo_do_piso_nao_vale(self):
        alvo, probs = ps2.alvo_de_fps({"fps_alvo": {"media": 20, "quadro_maximo_ms": 50, "motivo": "x"}})
        self.assertEqual(alvo, (58.0, 20.0))
        self.assertTrue(probs)
        alvo, probs = ps2.alvo_de_fps({"fps_alvo": {"media": 30, "quadro_maximo_ms": 70, "motivo": "x"}})
        self.assertEqual(alvo, (58.0, 20.0))
        self.assertTrue(probs)

    def test_percurso_lento_reprova_e_o_certo_aprova(self):
        alvo, _ = ps2.alvo_de_fps(HL2)
        # o certo para o porte: 30 fps (2 vblanks, 33,4 ms) e uma queda de média para 29,1
        self.assertEqual(ps2._conferir_percurso(percurso((30.0, 33.4), (29.1, 33.4)), alvo), [])
        # o lento: 24 fps num ponto e um quadro de 4 vblanks (66,8 ms) noutro; o de 3 vblanks (50,05 ms) também passa do teto
        self.assertEqual(len(ps2._conferir_percurso(percurso((30.0, 50.05)), alvo)), 1)
        probs = ps2._conferir_percurso(percurso((24.0, 41.0), (30.0, 66.8)), alvo)
        self.assertEqual(len(probs), 2)
        # o mesmo percurso de 30 fps reprova sem a exceção (a regra 5 dos outros jogos)
        self.assertEqual(len(ps2._conferir_percurso(percurso((30.0, 33.4)))), 1)

    def test_malloc_no_percurso_reprova(self):
        # F2: o percurso anota as chamadas ao alocador; 0 passa, qualquer outra reprova
        certo = percurso((60.0, 17.0))
        self.assertEqual(ps2._conferir_percurso(certo + ["PS2ENGINE:LUA PERCURSO_MALLOC 0 chamadas ao alocador no percurso"]), [])
        probs = ps2._conferir_percurso(certo + ["PS2ENGINE:LUA PERCURSO_MALLOC 3 chamadas ao alocador no percurso"])
        self.assertEqual(len(probs), 1)
        self.assertIn("alocador", probs[0])

    def test_multidao_no_percurso(self):
        # U4: a linha da multidão no alvo do percurso; o jogo que declara PERCURSO.multidao leva o teste/multidao.lua
        certo = percurso((60.0, 17.0))
        ok = "PS2ENGINE:LUA PERCURSO_MULTIDAO 1024 de 1024 vivos, 32 desenhados (passante): 59.9 fps, pior quadro 17.0 ms; ee 1 dma 2 vu1 3 gs 4 us"
        self.assertEqual(ps2._conferir_percurso(certo + [ok]), [])
        lento = ok.replace("59.9 fps", "41.0 fps")
        self.assertIn("multidão", ps2._conferir_percurso(certo + [lento])[0])
        root = Path(ps2.__file__).resolve().parents[2]
        self.assertIn("PERCURSO_MULTIDAO", ps2._percurso_lua(root, "PERCURSO = { multidao = { n = 8 } }"))
        self.assertNotIn("PERCURSO_MULTIDAO", ps2._percurso_lua(root, "PERCURSO = { }"))


if __name__ == "__main__":
    unittest.main()
