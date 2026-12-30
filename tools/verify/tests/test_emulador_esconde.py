"""ES4 (28/11/2026): o catálogo "o emulador esconde" (tools/verify/emulador_esconde.py) reprova o código que repete uma
diferença PCSX2 x console já vista, aceita a violação conhecida com a dívida e passa no repositório."""

from __future__ import annotations

import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

import emulador_esconde as ee  # noqa: E402


class EmuladorEsconde(unittest.TestCase):
    def test_o_repositorio_passa(self) -> None:
        probs, avisos = ee.conferir()
        self.assertEqual(probs, [])
        self.assertTrue(any("[video]" in a for a in avisos))

    def test_480p_sem_o_display_reprova(self) -> None:
        with tempfile.TemporaryDirectory() as d:
            raiz = Path(d)
            jogo = raiz / "engines/ps2/jogo/src/video.c"
            jogo.parent.mkdir(parents=True)
            jogo.write_text("void V(void) { graph_set_mode(0, GRAPH_MODE_HDTV_480P, 0, 0); }\n", encoding="utf-8")
            self.assertEqual(ee.conf_480p(raiz), ["engines/ps2/jogo/src/video.c"])
            jogo.write_text(jogo.read_text(encoding="utf-8") + "*GS_REG_DISPLAY1 = GS_SET_DISPLAY(312, 35, 1, 0, 1280 - 1, 447);\n",
                            encoding="utf-8")
            self.assertEqual(ee.conf_480p(raiz), [])

    def test_sif0_fora_de_ordem_reprova(self) -> None:
        with tempfile.TemporaryDirectory() as d:
            raiz = Path(d)
            patch = raiz / "engines/ps2/prds/ps2link/ps2link_prds.patch"
            patch.parent.mkdir(parents=True)
            patch.write_text("+    initCmdRpc();\n+    Prds_ControlePreparar();\n", encoding="utf-8")
            self.assertEqual(len(ee.conf_sif0(raiz)), 1)
            patch.write_text("+    Prds_ControlePreparar();\n     initCmdRpc();\n", encoding="utf-8")
            self.assertEqual(ee.conf_sif0(raiz), [])


if __name__ == "__main__":
    unittest.main()
