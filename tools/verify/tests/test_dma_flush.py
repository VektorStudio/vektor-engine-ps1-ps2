"""P22: o fim das faixas de cache do EE (tools/verify/dma_flush.py)."""
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import dma_flush  # noqa: E402


class FimDaFaixaTests(unittest.TestCase):
    def test_um_depois_do_fim_e_acusado(self):
        c = "void f(void) {\n    InvalidDCache(e->imagem, e->imagem + bytes + MPEG_GUARDA);\n}\n"
        self.assertEqual(dma_flush.fins_errados(c), [(2, "InvalidDCache(e->imagem, e->imagem + bytes + MPEG_GUARDA)")])

    def test_ultimo_byte_passa(self):
        c = ("InvalidDCache(dst, (u8 *)dst + bytes - 1);\n"
             "SyncDCache(p, p + n -1);\n"
             "InvalidDCache(a,\n              a + tam(x, y) - 1);\n")
        self.assertEqual(dma_flush.fins_errados(c), [])

    def test_sync_tambem_segue_a_convencao(self):
        c = "SyncDCache(e->imagem, e->imagem + bytes);\n"
        self.assertEqual([n for n, _ in dma_flush.fins_errados(c)], [1])

    def test_comentario_e_excecao_nao_contam(self):
        c = ("// InvalidDCache(a, a + n);\n"
             " * InvalidDCache(a, a + n) na documentação\n"
             "InvalidDCache(a, a + n); /* CACHE-FIM: o buffer tem uma linha de folga depois do fim */\n")
        self.assertEqual(dma_flush.fins_errados(c), [])

    def test_virgula_dentro_dos_parenteses(self):
        c = "InvalidDCache(base(x, 1), base(x, 1) + tam(y, 2));\n"
        self.assertEqual(len(dma_flush.fins_errados(c)), 1)


if __name__ == "__main__":
    unittest.main()
