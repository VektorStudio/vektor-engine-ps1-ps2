"""As texturas do PS2 por regra (tools/texturas_ps2.py, GP5, 16/11/2026): cada material emenda nas quatro bordas (a
regra 11), a paleta cabe no PSMT4 (16 cores) e no PSMT8 (256), a mesma semente dá a mesma textura byte a byte e outra
muda, o ruído é periódico de verdade, a conferência da emenda acusa uma textura que não emenda, e a receita fica gravada.

Rodar: python -m unittest tools/verify/tests/test_texturas_ps2.py"""
from __future__ import annotations

import json
import os
import sys
import tempfile
import unittest

import numpy as np
from PIL import Image

RAIZ = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
sys.path.insert(0, os.path.join(RAIZ, "tools"))
import texturas_ps2 as T  # noqa: E402


class TexturasPs2Test(unittest.TestCase):
    def test_todos_os_materiais_emendam_e_cabem_na_paleta(self):
        for m in T.MATERIAIS:
            for bits in (4, 8):
                for lado in (64, 128):
                    img = T.quantizar(T.gerar(m, lado, 5), bits)
                    self.assertEqual(img.size, (lado, lado))
                    self.assertLessEqual(len(img.getcolors(maxcolors=1 << 16)), 1 << bits, (m, bits))
                    e = T.emenda(img)
                    self.assertTrue(e["ok"], (m, bits, lado, e))

    def test_mesma_semente_mesma_textura(self):
        a = T.gerar("cascalho", 128, 9)
        self.assertTrue(np.array_equal(a, T.gerar("cascalho", 128, 9)))
        self.assertGreater(np.abs(a - T.gerar("cascalho", 128, 10)).mean(), 5.0)

    def test_o_ruido_da_a_volta(self):
        """A textura posta ao lado dela mesma continua: a última coluna e a primeira são vizinhas como as de dentro."""
        for cel in (2, 4, 7):
            r = T.ruido(96, 3, cel, 3)
            dentro = np.abs(np.diff(r, axis=1)).mean()
            self.assertLess(np.abs(r[:, -1] - r[:, 0]).mean(), dentro * 1.6)
            self.assertLess(np.abs(r[-1, :] - r[0, :]).mean(), np.abs(np.diff(r, axis=0)).mean() * 1.6)

    def test_a_conferencia_acusa_a_emenda_ruim(self):
        y, x = np.mgrid[0:64, 0:64]
        rampa = np.dstack([x * 4.0] * 3)  # do preto ao claro: a borda direita não continua na esquerda
        self.assertFalse(T.emenda(Image.fromarray(rampa.astype(np.uint8)))["ok"])

    def test_salvar_grava_a_textura_a_folha_e_a_receita(self):
        with tempfile.TemporaryDirectory() as d:
            r = T.salvar("madeira", d, 128, 4, 7, ["#101010", "#505050", "#a0a0a0"])
            with Image.open(r["arquivo"]) as img:
                self.assertEqual(img.mode, "P")
            with Image.open(r["arquivo"].replace(".png", "_lado_a_lado.png")) as folha:
                self.assertEqual(folha.size, (256, 256))
            with open(r["arquivo"].replace(".png", "_receita.json"), encoding="utf-8") as f:
                rec = json.load(f)
            self.assertEqual((rec["material"], rec["semente"], rec["lado"], rec["bits"]), ("madeira", 7, 128, 4))
            self.assertEqual(rec["cores"], ["#101010", "#505050", "#a0a0a0"])
            self.assertTrue(rec["emenda"]["ok"])
            self.assertIn("falta aprovar", rec["estado"])

    def test_recusa_o_que_o_ps2_nao_leva(self):
        with self.assertRaises(ValueError):
            T.gerar("terra", 100, 1)
        with self.assertRaises(ValueError):
            T.gerar("marmore", 128, 1)
        with self.assertRaises(ValueError):
            T.quantizar(T.gerar("terra", 64, 1), 16)


if __name__ == "__main__":
    unittest.main()
