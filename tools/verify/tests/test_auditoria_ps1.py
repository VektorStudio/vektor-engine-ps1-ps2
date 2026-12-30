"""LP9 (28/11/2026): a auditoria do PS1 (tools/verify/auditoria_ps1.py) acha os erros plantados de propósito, com o
compilador do PS1 (o mesmo fonte do teste da auditoria do PS2). Sem o gcc do PS1 na máquina, o teste é pulado."""
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import auditoria_ps1 as a1  # noqa: E402
import auditoria_ps2 as au  # noqa: E402

FONTE = r"""
#include <stdlib.h>
#define USADO 3
#define NUNCA_USADO 7
void *malloc(size_t n);
void free(void *p);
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
MAKE = "ENGINE_C = plantado outro\n"


@unittest.skipUnless((a1.bin_ps1() / "mipsel-none-elf-gcc.exe").exists(), "o gcc do PS1 não está instalado")
class AuditoriaPs1PlantadaTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = tempfile.TemporaryDirectory()
        raiz = Path(cls.tmp.name)
        (raiz / "src").mkdir()
        (raiz / "include").mkdir()
        (raiz / "src" / "plantado.c").write_text(FONTE, encoding="utf-8")
        (raiz / "src" / "outro.c").write_text(OUTRO, encoding="utf-8")
        (raiz / "src" / "sobra.c").write_text("int g_sobra = 1;\n", encoding="utf-8")
        (raiz / "Makefile").write_text(MAKE, encoding="utf-8")
        a1.preparar(a1.bin_ps1())
        p = a1.projeto_ps1(raiz, raiz)
        p.variantes = {"vu1": []}
        cls.achados, _, objetos = au.etapa_compilar([p], raiz / "saida", analyzer=True)
        cls.achados += au.etapa_morto([p], objetos) + a1.fora_do_build(p)
        mem, _ = au.etapa_memoria([p], objetos)
        cls.achados += mem
        cls.objetos = objetos

    @classmethod
    def tearDownClass(cls):
        cls.tmp.cleanup()

    def _tem(self, regra: str, texto: str = "") -> bool:
        return any(a.regra == regra and texto in a.mensagem for a in self.achados)

    def test_compilou_pelo_gcc_do_ps1(self):
        self.assertTrue(all(o.exists() for o in self.objetos[("ps1", "vu1")]), "nenhum objeto do mipsel-none-elf")
        self.assertEqual(au.IOP_BIN, a1.bin_ps1())

    def test_vazamento_pelo_analyzer(self):
        self.assertTrue(self._tem("-Wanalyzer-malloc-leak"), sorted({a.regra for a in self.achados}))

    def test_codigo_morto(self):
        self.assertTrue(self._tem("sem-uso", "Funcao_Morta"))
        self.assertFalse(self._tem("sem-uso", "g_uso"))
        self.assertTrue(self._tem("pode-ser-static", "Usada_Aqui"))
        self.assertTrue(self._tem("define-sem-uso", "NUNCA_USADO"))
        self.assertTrue(any(a.regra == "arquivo-fora-do-build" and a.arquivo.endswith("sobra.c") for a in self.achados))

    def test_pilha_grande(self):
        self.assertTrue(any(a.regra == "pilha-grande" and "Pilha_Grande" in a.mensagem for a in self.achados))


if __name__ == "__main__":
    unittest.main()
