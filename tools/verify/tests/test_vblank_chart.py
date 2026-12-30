"""Gráfico do custo por quadro (tools/verify/vblank_chart.py): leitura das linhas VBL, o resumo e o HTML."""
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import vblank_chart  # noqa: E402


class VblankChartTests(unittest.TestCase):
    LINES = [
        "I/TTY: PS1ENGINE:VBL 1 2 300 50 160 40 70 5",
        "I/TTY: PS1ENGINE:FRAME 60",                       # outra linha: ignorada
        "I/TTY: PS1ENGINE:VBL 2 1 200 40 100 30 60 5",
        "I/TTY: PS1ENGINE:VBL 3 3 600 60 400 50 100 5",
    ]

    def test_parse_and_rest_of_cpu(self):
        rows = vblank_chart.parse(self.LINES)
        self.assertEqual([r["quadro"] for r in rows], [1, 2, 3])
        self.assertEqual(rows[0]["resto"], 300 - 160 - 40 - 70 - 5)
        self.assertEqual(rows[2]["resto"], 45)

    def test_summary_counts_frames_over_the_vsync_limits(self):
        s = vblank_chart.summary(vblank_chart.parse(self.LINES))
        self.assertEqual(s["quadros"], 3)
        self.assertEqual(s["maximo"], 600)
        self.assertEqual(s["acima_1_vsync"], 2)  # 300 e 600 passam de 263
        self.assertEqual(s["acima_2_vsyncs"], 1)  # 600 passa de 526
        self.assertEqual(s["media"], round((300 + 200 + 600) / 3))

    def test_html_has_bars_budget_lines_and_summary(self):
        h = vblank_chart.render(vblank_chart.parse(self.LINES), "Partida")
        self.assertIn("<svg", h)
        self.assertIn("1 VSync (60 q/s): 263 linhas", h)
        self.assertIn("quadro 3: sala 400 linhas", h)
        self.assertIn("<td>acima_2_vsyncs</td><td>1</td>", h)

    def test_huge_frame_is_cut_and_marked(self):
        rows = vblank_chart.parse(self.LINES + ["PS1ENGINE:VBL 4 9 34516 10 100 10 10 5"])
        h = vblank_chart.render(rows)
        self.assertIn("34516 linhas de CPU (fora da escala)", h)
        self.assertEqual(vblank_chart.summary(rows)["fora_da_escala"], 1)


if __name__ == "__main__":
    unittest.main()
