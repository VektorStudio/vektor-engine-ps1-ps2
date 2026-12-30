"""PR3 da fila (12/11/2026): o texto entre aspas aberto no fim da linha do C é achado antes do compilador."""
import sys
import unittest
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(RAIZ / "tools" / "verify"))
import texto_c_aberto  # noqa: E402


class TextoCAbertoTests(unittest.TestCase):
    def test_o_n_quebrado_e_achado(self):
        c = 'int f(void) {\n    printf("PS1ENGINE:FOTOPOS quadro=%u\n", 1);\n}\n'
        # as duas metades do texto partido: a que abre e a que sobra na linha de baixo
        self.assertEqual(texto_c_aberto.abertos(c), [2, 3])

    def test_o_que_e_valido_passa(self):
        c = (
            '/* o usuário: "as imagens estão borradas" (aspas no comentário) */\n'
            '// e "aqui" também\n'
            'char a = \'"\', b = \'\\\'\', d = \'\\\\\';\n'
            'const char *s = "com \\"aspas\\" escapadas e \\\\ barra";\n'
            'printf("linha um "\n'
            '       "linha dois\\n");\n'
            '/* comentário de várias linhas com " uma aspa\n'
            '   e outra " aqui */ int x = 1;\n'
            '#define LONGO "abre e continua \\\n'
            'na outra"\n'
        )
        self.assertEqual(texto_c_aberto.abertos(c), [])

    def test_o_codigo_do_projeto_esta_limpo(self):
        self.assertEqual(texto_c_aberto.conferir(RAIZ), [])


if __name__ == "__main__":
    unittest.main()
