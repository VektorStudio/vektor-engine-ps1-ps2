"""P2 (30/10): a partida completa: a sala na linha VBL e o custo por sala (vblank_chart.por_sala)."""
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import vblank_chart  # noqa: E402


class PartidaTest(unittest.TestCase):
    def test_a_sala_na_linha_e_o_custo_por_sala(self):
        linhas = [f"PS1ENGINE:VBL {q} 1 {300 + q} 200 100 50 40 5 1" for q in range(100)]
        linhas += [f"PS1ENGINE:VBL {100 + q} 2 400 500 100 50 40 5 4" for q in range(20)]
        linhas += ["PS1ENGINE:VBL 120 30 900 900 100 50 40 5 4"]  # a troca de sala (30 VSyncs): fora da conta
        linhas += ["PS1ENGINE:VBL 121 1 250 100 100 50 40 5"]       # a linha antiga (sem a sala): a sala 0
        rows = vblank_chart.parse(linhas)
        self.assertEqual(len(rows), 122)
        self.assertEqual(rows[0]["sala_id"], 1)
        self.assertEqual(rows[-1]["sala_id"], 0)
        s = vblank_chart.por_sala(rows)
        self.assertEqual(s[1]["quadros"], 100)
        self.assertEqual(s[1]["pior"], 399)
        self.assertEqual(s[1]["p95"], vblank_chart.percentile([300 + q for q in range(100)], 95))
        self.assertEqual(s[4], {"quadros": 20, "p95": 500, "pior": 500})  # o maior de CPU e GPU (a GPU 500)
        self.assertEqual(s[0]["quadros"], 1)


if __name__ == "__main__":
    unittest.main()
