"""ps1cli run (F12): a leitura dos autotestes do TTY (tools/verify/run_game.py)."""
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import run_game  # noqa: E402


class RunGameTests(unittest.TestCase):
    def test_markers_status_and_detail_fail_wins(self):
        lines = [
            "I/TTY: PS1ENGINE:CDTEST OK lba=64 size=65",
            "I/TTY: PS1ENGINE:MUSICTEST faixa 8 (X) tem 3675 setores",  # linha de detalhe: não é marcador
            "I/TTY: PS1ENGINE:MUSICTEST FAIL 7 faixas",
            "I/TTY: PS1ENGINE:LODTEST SKIP sem entidade com LOD",
            "I/TTY: PS1ENGINE:FLOWTEST OK primeira",
            "I/TTY: PS1ENGINE:FLOWTEST FAIL segunda",
            "I/TTY: PS1ENGINE:FLOWTEST OK terceira",
        ]
        m = run_game.parse_markers(lines)
        self.assertEqual(m["CDTEST"], {"status": "OK", "detail": "lba=64 size=65"})
        self.assertEqual(m["MUSICTEST"]["status"], "FAIL")
        self.assertEqual(m["LODTEST"]["status"], "SKIP")
        self.assertEqual(m["FLOWTEST"]["status"], "FAIL")  # falhou uma vez: falhou
        self.assertEqual(len(m), 4)


if __name__ == "__main__":
    unittest.main()
