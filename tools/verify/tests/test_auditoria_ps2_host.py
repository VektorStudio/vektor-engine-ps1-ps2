"""AE6 (28/11/2026): os detectores do PC (ASan, UBSan, LeakSanitizer) acham os erros plantados de propósito nos
autotestes de um módulo sem hardware (tools/verify/auditoria_ps2_host.py)."""
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import auditoria_ps2 as au  # noqa: E402
import auditoria_ps2_host as host  # noqa: E402

H = """#ifndef PLANTADO_H
#define PLANTADO_H
int Plant_TesteEstouro(char *msg, int max);
int Plant_TesteConta(char *msg, int max);
int Plant_TesteVaza(char *msg, int max);
int Plant_TesteFalha(char *msg, int max);
int Plant_TesteBom(char *msg, int max);
int Plant_TesteHardware(char *msg, int max);
#endif
"""
C = r"""#include <stdio.h>
#include <stdlib.h>
#include <tamtypes.h>
#include "plantado.h"
void Gs_DoConsole(void);
int Plant_TesteEstouro(char *msg, int max) { volatile int n = 8; int *v = malloc(8 * sizeof(int)); v[n] = 1;
    free(v); snprintf(msg, (size_t)max, "x"); return 1; }
int Plant_TesteConta(char *msg, int max) { volatile int s = 40; volatile int x = 1 << s; snprintf(msg, (size_t)max, "%d", x);
    return 1; }
int Plant_TesteVaza(char *msg, int max) { char *volatile p = malloc(77); p[0] = 1; p = 0; snprintf(msg, (size_t)max, "v");
    return 1; }
int Plant_TesteFalha(char *msg, int max) { snprintf(msg, (size_t)max, "a conta deu 3, esperava 4"); return 0; }
int Plant_TesteBom(char *msg, int max) { u32 a = 2; snprintf(msg, (size_t)max, "%u", (unsigned)a); return 1; }
int Plant_TesteHardware(char *msg, int max) { Gs_DoConsole(); snprintf(msg, (size_t)max, "h"); return 1; }
"""


@unittest.skipUnless(host.tem_wsl(), "sem o gcc do WSL")
class AuditoriaHostPlantadaTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = tempfile.TemporaryDirectory(dir="D:/PSX_TEMP" if Path("D:/PSX_TEMP").exists() else None)
        raiz = Path(cls.tmp.name)
        src = raiz / "engines" / "ps2" / "plantado"
        src.mkdir(parents=True)
        (src / "plantado.h").write_text(H, encoding="utf-8")
        (src / "plantado.c").write_text(C, encoding="utf-8")
        (src / "precisa.c").write_text("#include <kernel.h>\nint x;\n", encoding="utf-8")
        p = au.Projeto("plantado", src, [src], [src], [], {"vu1": []})
        cls.achados, cls.tabela, cls.resumo = host.etapa_host([p], raiz / "saida")

    @classmethod
    def tearDownClass(cls):
        cls.tmp.cleanup()

    def _regra(self, regra: str, teste: str) -> bool:
        return any(a.regra == regra and teste in a.mensagem for a in self.achados)

    def test_estouro_acusado(self):
        """O estouro do vetor: o UBSan (o tamanho do objeto) ou o ASan o pega primeiro, crítico, na linha certa."""
        a = next((a for a in self.achados if "Plant_TesteEstouro" in a.mensagem), None)
        self.assertIsNotNone(a, self.achados)
        self.assertEqual((a.gravidade, a.linha), ("critico", 6))
        self.assertTrue(a.arquivo.endswith("plantado.c"), a.arquivo)

    def test_conta_indefinida_pelo_ubsan(self):
        self.assertTrue(self._regra("ubsan", "Plant_TesteConta"), self.achados)

    def test_vazamento_pelo_lsan(self):
        self.assertTrue(self._regra("lsan-vazamento", "Plant_TesteVaza"), self.achados)

    def test_teste_que_falha(self):
        self.assertTrue(self._regra("host-teste-falhou", "esperava 4"), self.achados)

    def test_bom_e_hardware_sem_achado(self):
        self.assertFalse(any("Plant_TesteBom" in a.mensagem or "Plant_TesteHardware" in a.mensagem for a in self.achados))
        r = self.resumo["plantado"]
        self.assertEqual((r["modulos"], r["OK"], r["nao_liga"]), ((1, 2), 1, 1))
        self.assertEqual(r["falta"], {"kernel.h": 1})


if __name__ == "__main__":
    unittest.main()
