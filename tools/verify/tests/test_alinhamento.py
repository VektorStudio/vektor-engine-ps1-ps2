"""P06: o leitor de structs do tools/verify/alinhamento.py (o gate alinhamento)."""
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import alinhamento  # noqa: E402


class TestAlinhamento(unittest.TestCase):
    def test_acha_typedef_tag_e_atributo(self):
        h = """
        typedef struct { uint8_t u, v; uint16_t clut; } TexCoord;
        typedef struct Coisa { int16_t a; struct { int8_t b; } dentro; } Coisa;
        typedef struct { uint16_t x; } PS1_ALIGNED4 Alinhada;
        struct Solta { int32_t x; };
        typedef struct Antes Antes;
        """
        self.assertEqual(alinhamento.structs(h), ["TexCoord", "Coisa", "Alinhada", "struct Solta"])

    def test_ignora_comentario_e_define(self):
        h = """
        /* typedef struct { int a; } Comentada; */
        // typedef struct { int b; } Linha;
        #define MACRO(name) typedef struct { int c; } name; \\
            name valor
        typedef struct { int d; } Real;
        """
        self.assertEqual(alinhamento.structs(h), ["Real"])

    def test_declaracoes_soltas(self):
        """P27: o que o header só declara (função e tabela extern) aparece; o inline, o typedef e o extern "C" não."""
        h = """
        extern "C" {
        typedef int32_t fix16_t;
        extern const fix12_t g_Tabela[4096];
        fix16_t Fix16_Sqrt(fix16_t val);
        void Mat3Fix_Mul(Mat3Fix* out, const Mat3Fix* a, const Mat3Fix* b);
        static inline fix12_t Fix12_Sin(uint32_t a) { return (fix12_t)isin((int)a); }
        int isin(int a);
        }
        """
        self.assertEqual(alinhamento.declarados(h), ["Fix16_Sqrt", "Mat3Fix_Mul", "isin", "g_Tabela"])

    def test_as_conhecidas_tem_motivo(self):
        for chave, motivo in alinhamento.CONHECIDAS.items():
            self.assertIn(chave[0], alinhamento.PASTAS)
            self.assertTrue(motivo.strip(), chave)


if __name__ == "__main__":
    unittest.main()
