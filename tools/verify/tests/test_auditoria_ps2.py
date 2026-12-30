"""AE (24/11/2026): a auditoria do PS2 acha os erros plantados de propósito (tools/verify/auditoria_ps2.py)."""
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import auditoria_ps2 as au  # noqa: E402

FONTE = r"""
#include <stdlib.h>
#define USADO 3
#define NUNCA_USADO 7
int Funcao_Morta(int x) { return x * USADO; }
static int Local(int x) { return x + 1; }
int Usada_Aqui(int x) { return Local(x); }
int g_uso(void) { return Usada_Aqui(2); }
extern void usa(const char *p);
int Vaza(int n)
{
    char *p = malloc((size_t)n);
    if (!p) return 0;
    usa(p);
    if (n > 5) return 2;
    free(p);
    return 1;
}
int Pilha_Grande(int i)
{
    volatile char b[20000];
    b[i] = 1;
    return b[0];
}
"""
OUTRO = "int g_uso(void);\nint chama(void) { return g_uso(); }\n"
MAKE = "EE_OBJS = build/plantado.o build/outro.o\n"


@unittest.skipUnless((au.EE_BIN / "mips64r5900el-ps2-elf-gcc.exe").exists(), "o ps2dev não está instalado")
class AuditoriaPlantadaTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = tempfile.TemporaryDirectory()
        raiz = Path(cls.tmp.name)
        (raiz / "src").mkdir()
        (raiz / "src" / "plantado.c").write_text(FONTE, encoding="utf-8")
        (raiz / "src" / "outro.c").write_text(OUTRO, encoding="utf-8")
        (raiz / "src" / "sobra.c").write_text("int g_sobra = 1;\n", encoding="utf-8")
        (raiz / "Makefile").write_text(MAKE, encoding="utf-8")
        p = au.Projeto("plantado", raiz, [raiz / "src"], [raiz / "src"], [], {"vu1": []})
        saida = raiz / "saida"
        cls.achados, cls.headers, objetos = au.etapa_compilar([p], saida, analyzer=True)
        cls.achados += au.etapa_morto([p], objetos)
        mem, cls.tabela = au.etapa_memoria([p], objetos)
        cls.achados += mem

    @classmethod
    def tearDownClass(cls):
        cls.tmp.cleanup()

    def _tem(self, regra: str, texto: str = "") -> bool:
        return any(a.regra == regra and texto in a.mensagem for a in self.achados)

    def test_vazamento_pelo_analyzer(self):
        self.assertTrue(self._tem("-Wanalyzer-malloc-leak"), [a.regra for a in self.achados])
        self.assertTrue(any(a.gravidade == "critico" for a in self.achados if a.regra == "-Wanalyzer-malloc-leak"))

    def test_funcao_sem_uso(self):
        self.assertTrue(self._tem("sem-uso", "Funcao_Morta"))
        self.assertFalse(self._tem("sem-uso", "g_uso"))

    def test_pode_ser_static(self):
        self.assertTrue(self._tem("pode-ser-static", "Usada_Aqui"))

    def test_define_sem_uso(self):
        self.assertTrue(self._tem("define-sem-uso", "NUNCA_USADO"))
        self.assertFalse(self._tem("define-sem-uso", "#define USADO "))

    def test_arquivo_fora_do_build(self):
        self.assertTrue(any(a.regra == "arquivo-fora-do-build" and a.arquivo.endswith("sobra.c") for a in self.achados))

    def test_pilha_grande(self):
        self.assertTrue(any(a.regra == "pilha-grande" and "Pilha_Grande" in a.mensagem and a.gravidade == "alto"
                            for a in self.achados))

    def test_a_base_tira_o_que_ja_foi_aceito(self):
        a = au.Achado("AE2", "critico", "x.c", 10, "-Wanalyzer-malloc-leak", "leak of 'p' 12")
        b = au.Achado("AE2", "critico", "x.c", 99, "-Wanalyzer-malloc-leak", "leak of 'p' 40")
        self.assertEqual(a.chave(), b.chave())  # a linha e os números mudam; o achado é o mesmo


if __name__ == "__main__":
    unittest.main()
