"""P3 (30/10): a ficha da versão (tools/relatorio_entrega.py): os números de uma versão, a comparação com a anterior e
a escolha da ficha anterior."""
import json
import os
import sys
import tempfile
import time
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
import relatorio_entrega as r  # noqa: E402


class FichaVersaoTest(unittest.TestCase):
    def test_os_numeros(self):
        f = r.ficha_numeros("V1.0.2 2026-10-30 abc1234", [("1 Estrada", 20, 483, 0)], [("1", "Estrada", "1832", "6553")], "412",
                            "51.5 KB de 378 KB da Sound RAM", [("game.bin", 1000, "x")],
                            ["ORÇAMENTO linhas do quadro (o pior ponto do robô): 483 de 526 (folga 43, 8%)"])
        self.assertEqual(f["commit"], "abc1234")
        n = f["numeros"]
        self.assertEqual(n["robô: sala 1 Estrada (linhas)"], 483)
        self.assertEqual(n["triângulos: sala 1 Estrada"], 1832)
        self.assertEqual(n["RAM do programa (KB)"], 412)
        self.assertEqual(n["Sound RAM (KB)"], 51.5)
        self.assertEqual(n["disco game.bin (bytes)"], 1000)
        self.assertEqual(n["pior quadro do jogo (linhas)"], 483)

    def test_a_comparacao(self):
        antes = {"numeros": {"a": 100, "b": 100, "c": 100, "d": 5}}
        agora = {"numeros": {"a": 103, "b": 101, "c": 90, "e": 7}}
        c = {k: m for k, _va, _vb, m in r.comparar(antes, agora)}
        self.assertEqual(c["a"], "piorou")   # +3% passa dos 2%
        self.assertEqual(c["b"], "")         # +1% não
        self.assertEqual(c["c"], "melhorou")
        self.assertEqual(c["d"], "saiu")
        self.assertEqual(c["e"], "novo")

    def test_a_ficha_anterior(self):
        with tempfile.TemporaryDirectory() as d:
            p = Path(d)
            self.assertIsNone(r.ficha_anterior(p / "nada", "V1"))
            (p / "V1.json").write_text(json.dumps({"versao": "V1"}), encoding="utf-8")
            time.sleep(0.05)
            (p / "V2.json").write_text(json.dumps({"versao": "V2"}), encoding="utf-8")
            os.utime(p / "V1.json", (time.time() - 100, time.time() - 100))
            # a mais nova que não é a desta versão
            self.assertEqual(r.ficha_anterior(p, "V2")["versao"], "V1")
            self.assertEqual(r.ficha_anterior(p, "V3")["versao"], "V2")
        self.assertEqual(r.nome_da_ficha("V1.0.2 2026-10-30 abc1234"), "V1.0.2_2026-10-30_abc1234")


if __name__ == "__main__":
    unittest.main()
