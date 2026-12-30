"""H7: o leitor da captura de quadro (tools/ps1debug/quadro.py) sem o emulador: os comandos GP0 montados à mão pelo
psx-spx ("GPU Render Polygon / Rectangle Commands") voltam como as primitivas certas, com a área e o custo, e a página
sai. O quadro de verdade sai do jogo rodando (python tools/ps1debug/quadro.py projects/<Jogo>)."""

import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / "tools"))

from ps1debug import quadro  # noqa: E402


def v(x, y):
    return (y & 0xFFFF) << 16 | (x & 0xFFFF)


class QuadroTests(unittest.TestCase):
    def test_comandos(self):
        pac = [
            0xE1000205,                                              # tpage
            0x20FF0000, v(0, 0), v(100, 0), v(0, 100),              # triângulo liso azul (0x20: cor 0x0000FF em BGR)
            0x38102030, v(10, 10), 0x00405060, v(50, 10), 0x00708090, v(10, 50), 0x00A0B0C0, v(50, 50),  # quad gouraud
            0x2C808080, v(0, 0), 0x12340000, v(16, 0), 0x01050000, v(0, 16), 0, v(16, 16), 0,  # quad com textura
            0x7A112233, v(-5, 300 - 512),                           # retângulo 16x16 com transparência
            0x60000000, v(5, 5), (20 << 16) | 30,                   # retângulo de tamanho livre 30x20
        ]
        prims, avisos = quadro.decodificar([pac])
        self.assertEqual(avisos, [])
        self.assertEqual([p["tipo"] for p in prims], ["tri", "quad", "quad", "ret", "ret"])
        self.assertEqual(prims[0]["cores"], [(0, 0, 0xFF)])
        self.assertEqual(quadro.area(prims[0]["v"]), 5000)
        self.assertEqual(len(prims[1]["cores"]), 4)
        self.assertTrue(prims[2]["textura"])
        self.assertEqual(prims[2]["prof"], 2)  # o tpage 0x0105 do 2º uv: bits 7-8 = 2 (15 bits)
        self.assertEqual(prims[3]["v"][0], (-5, -212))
        self.assertTrue(prims[3]["semi"])
        self.assertEqual(quadro.area(prims[4]["v"]), 600)

    def test_pagina(self):
        tty = ["PS1ENGINE:QUADRO inicio quadro=90",
               "PS1ENGINE:QPKT 04 20ff0000 00000000 00000064 00640000",
               "PS1ENGINE:QPKT 04 2000ff00 00000000 00000064 00640000",
               "PS1ENGINE:QUADRO fim pacotes=2 palavras=8"]
        with tempfile.TemporaryDirectory() as d:
            r = quadro.escrever(tty, Path(d), "90")
            self.assertEqual(r["primitivas"], 2)
            self.assertEqual(r["pior_sobreposicao"], 2)
            self.assertEqual(r["avisos"], [])
            self.assertIn("Captura do quadro 90", (Path(d) / "quadro.html").read_text(encoding="utf-8"))


if __name__ == "__main__":
    unittest.main()
