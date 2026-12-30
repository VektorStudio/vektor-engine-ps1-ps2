"""P4 (30/10): a folga do jogo em cada orçamento medido no console (emulator.orcamento_folga)."""
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import emulator  # noqa: E402

TTY = [
    "        I/TTY: PS1ENGINE:ROBOTEST OK salas=14 pontos=222 pulados=74 spawns=5 interacoes=26 portas=25 falhas=0 pior=483 linhas (orcamento 526) detector=1",
    "        I/TTY: PS1ENGINE:STACKTEST OK o jogo usou 3488 bytes de pilha ate o quadro 240 (de 30384 livres); a sonda de 8 KB baixou o fundo para 9144",
    "        I/TTY: PS1ENGINE:CHARLOADTEST OK 5 salas com inimigos, espaco 78 de 78 KB (todos juntos: 75 KB), 2 leituras do CD",
]


class OrcamentoFolgaTest(unittest.TestCase):
    def test_as_tres_folgas(self):
        out = emulator.orcamento_folga(TTY)
        self.assertEqual(len(out), 3)
        self.assertIn("483 de 526 (folga 43, 8%)", out[0])
        self.assertIn("21240 bytes de folga", out[1])  # 30384 livres - 9144 do fundo depois da sonda
        self.assertIn("78 KB", out[2])

    def test_o_orcamento_declarado(self):
        # o jogo que declarou 480 linhas: a folga é contra o declarado (o ROBOTEST imprime o orçamento em uso)
        out = emulator.orcamento_folga([TTY[0].replace("(orcamento 526)", "(orcamento 480)").replace("ROBOTEST OK", "ROBOTEST FAIL")])
        self.assertEqual(out, ["ORÇAMENTO linhas do quadro (o pior ponto do robô): 483 de 480 (folga -3, -1%)"])

    def test_sem_as_linhas(self):
        self.assertEqual(emulator.orcamento_folga(["PS1ENGINE:BOOT_OK"]), [])


if __name__ == "__main__":
    unittest.main()
