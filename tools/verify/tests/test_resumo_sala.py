"""31/10: o resumo do gate rápido por sala (emulator.resumo_sala), a partir das linhas do robô com a lanterna."""
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import emulator  # noqa: E402

TTY = [
    "        I/TTY: PS1ENGINE:SALATEST sala=1 lanterna=1 orcamento=526 linhas",
    "        I/TTY: PS1ENGINE:ROBO sala=1 x=-3072 z=2048 linhas=401 sem_lanterna=360 falhas=0",
    "        I/TTY: PS1ENGINE:ROBO sala=1 x=1024 z=-9216 linhas=530 sem_lanterna=470 falhas=1 quadro_lento",
    "        I/TTY: PS1ENGINE:ROBO sala=1 x=512 z=512 linhas=0 falhas=1 porta_sem_lugar",
    "        I/TTY: PS1ENGINE:ROBO sala=2 x=0 z=0 linhas=999 sem_lanterna=900 falhas=1 quadro_lento",
    "        I/TTY: PS1ENGINE:SALATEST FIM",
]


class ResumoSalaTest(unittest.TestCase):
    def test_o_pior_ponto_com_e_sem_a_lanterna(self):
        out, pontos, falhas, orc = emulator.resumo_sala(TTY, 1)
        self.assertEqual((pontos, falhas, orc), (2, 2, 526))  # a sala 2 não entra; a porta é falha, não ponto
        self.assertIn("530 linhas com a lanterna (470 sem)", out[0])
        self.assertIn("folga -4", out[0])
        self.assertTrue(any("quadro_lento" in l for l in out))
        self.assertTrue(any("porta_sem_lugar" in l for l in out))

    def test_sem_lanterna_no_roteiro(self):
        tty = ["PS1ENGINE:SALATEST sala=3 lanterna=0 orcamento=263 linhas",
               "PS1ENGINE:ROBO sala=3 x=0 z=0 linhas=200 falhas=0"]
        out, pontos, falhas, orc = emulator.resumo_sala(tty, 3)
        self.assertEqual((pontos, falhas, orc), (1, 0, 263))
        self.assertNotIn("lanterna", out[0])


class OrcamentoMedidoTest(unittest.TestCase):
    """QH5 (12/11/2026): o pior ponto da sala gravado no orcamento_medido.json do projeto, uma entrada por sala."""

    def test_o_pior_ponto_e_a_gravacao(self):
        import json
        import tempfile
        pior = emulator.pior_ponto_sala(TTY, 1)
        self.assertEqual(pior, {"comLanterna": 530, "semLanterna": 470, "x": 1.0, "z": -9.0})
        self.assertIsNone(emulator.pior_ponto_sala(TTY, 7))
        with tempfile.TemporaryDirectory() as d:
            emulator.gravar_orcamento_medido(Path(d), 15, pior, 29)
            emulator.gravar_orcamento_medido(Path(d), 9, {**pior, "comLanterna": 400}, 37)
            emulator.gravar_orcamento_medido(Path(d), 15, {**pior, "comLanterna": 565}, 29)  # a nova rodada troca a da sala
            dados = json.loads((Path(d) / emulator.ORCAMENTO_MEDIDO).read_text(encoding="utf-8"))
            self.assertEqual(list(dados["salas"]), ["9", "15"])
            self.assertEqual(dados["salas"]["15"]["comLanterna"], 565)
            self.assertEqual(dados["salas"]["15"]["pontos"], 29)


if __name__ == "__main__":
    unittest.main()
