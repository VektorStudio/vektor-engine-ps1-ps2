"""HT2 (28/11/2026): a tabela por mapa a partir das linhas da engine (PERCURSO, SALA, PACOTESALA, TROCA e VU1PICO)."""
from __future__ import annotations

import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import tabela_mapa as t  # noqa: E402

LINHAS = [
    "PS2ENGINE:SALA vagao (o script vagao; 3 modelo(s) e 40 objeto(s), 900 KB de RAM e 1200 KB de VRAM da sala, 2 porta(s); heap livre 2300 KB)",
    "PS2ENGINE:PACOTESALA OK sala vagao: 40 objeto(s) lido(s) do disco (0 falha(s)), RAM 900 de 4096 KB (pico 950), 12 textura(s)",
    "PS2ENGINE:LUA PERCURSO vagao 0.0 0.0 30.0 33.0 ee 9000 dma 2000 vu1 8000 gs 7000",
    "PS2ENGINE:LUA PERCURSO vagao 5.0 0.0 28.0 41.5 ee 12000 dma 2100 vu1 9000 gs 7100",
    "PS2ENGINE:LUA TROCA vagao -> patio 820.5 ms",
    "PS2ENGINE:SALA patio (o script patio; 1 modelo(s) e 10 objeto(s), 400 KB de RAM e 600 KB de VRAM da sala, 1 porta(s); heap livre 2800 KB)",
    "PS2ENGINE:LUA TROCA patio -> vagao 700.0 ms",
    "PS2ENGINE:SALA vagao (o script vagao; 3 modelo(s) e 40 objeto(s), 900 KB de RAM e 1200 KB de VRAM da sala, 2 porta(s); heap livre 2290 KB)",
    "PS2ENGINE:LUA TROCA patio -> vagao 900.0 ms",
    "VU1PICO 14 lotes, 3100 qwords",
]


class TabelaMapaTest(unittest.TestCase):
    def test_cada_sala_com_as_medidas(self):
        salas, vu1 = t.ler(LINHAS)
        v = salas["vagao"]
        self.assertEqual(v.fps, [30.0, 28.0])
        self.assertEqual((v.pior, v.ee, v.ram_kb, v.vram_kb, v.heap_livre), (41.5, 12000, 900, 1200, [2300, 2290]))
        self.assertEqual(v.pacote, "OK RAM 900 de 4096 KB (pico 950)")
        self.assertEqual(v.trocas, [700.0, 900.0])
        self.assertEqual(salas["patio"].trocas, [820.5])
        self.assertEqual(vu1, "VU1PICO 14 lotes, 3100 qwords")

    def test_a_tabela_diz_o_que_nao_foi_medido(self):
        texto = t.tabela(LINHAS)
        self.assertIn("| vagao | 29.0 | 41.5 ms | 12000 us | 900 KB | 1200 KB | 2290 KB | 800 / 900 ms (2x) | OK RAM 900 de 4096 KB (pico 950) |", texto)
        self.assertIn("| patio | não medido | não medido | não medido | 400 KB | 600 KB | 2800 KB | 820 / 820 ms (1x) | — |", texto)

    def test_o_orcamento_por_quadro(self):
        """AH2: o gasto contra o hardware, das linhas de uma rodada de gate; o que a rodada não mediu diz que não mediu."""
        linhas = LINHAS + ["PS2ENGINE:DOUTORTEMPO OK quadro em microssegundos: EE 3498, DMA 3968, VU1 3968, GS 3968; 0 erro(s) do validador",
                           "PS2ENGINE:PACOTEPICO 45900 de 330816 qwords (717 KB de 5169 KB, 13%) no quadro 1, sala -",
                           "PS2ENGINE:TEXTEST OK 2 textura(s) na VRAM, 0 de 4 bits e 2 de 8 (153600 bytes com as paletas); 1 pelo anel",
                           "PS2ENGINE:TEXTOLOAD OK fonte de 126 letras na VRAM (256x128, 33792 bytes)",
                           "PS2ENGINE:MEMPICO o heap do newlib chegou a 14561 KB (sbrk)",
                           "PS2ENGINE:LUA PERCURSO floresta 0.0 0.0 60.0 16.7"]
        texto = t.orcamento(linhas)
        for esperado in ("| EE por quadro (o maior quadro medido) | 12000 us | 16667 us | 72% |",
                         "| O pior quadro do percurso | 41.5 ms | 20 ms (G10) | 208% |",
                         "| O pacote de DMA (pico) | 717 KB | 5169 KB | 14% |",
                         "| Os envios à VRAM (texturas e fonte) | 183 KB | 4096 KB | 4% |",
                         "| As texturas pelo anel por quadro | 1 | — | — |",
                         "| A RAM do SPU2 (sons) | não medido | 2048 KB | — |",
                         "| O heap do EE (pico do sbrk) | 14561 KB | 32768 KB | 44% |",
                         "| A RAM livre na pior sala | 2290 KB | 2048 KB ou mais (HT1) | — |"):
            self.assertIn(esperado, texto)
        self.assertEqual(t.ler(linhas)[0]["floresta"].fps, [60.0])  # o PERCURSO sem os tempos (o formato de antes)


if __name__ == "__main__":
    unittest.main()
