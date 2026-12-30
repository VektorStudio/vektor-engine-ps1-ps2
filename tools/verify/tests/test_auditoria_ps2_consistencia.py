"""AE8 (28/11/2026): a consistência C x C# e .h x .c acha os erros plantados de propósito
(tools/verify/auditoria_ps2_consistencia.py)."""
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import auditoria_ps2 as au  # noqa: E402
import auditoria_ps2_consistencia as co  # noqa: E402

H = """#ifndef PLANT_H
#define PLANT_H
#define PLANT_TAMANHO 32
#define PLANT_VERSAO 3 /* a versão do formato */
enum { PL_OK = 0, PL_CHEIA, PL_SENHA = 5, PL_SEM_SALA };
int Plant_Ler(const unsigned char *b, int n);
int Plant_Fantasma(int x);
#endif
"""
C = 'static const char k[] = "PLT1";\nint Plant_Ler(const unsigned char *b, int n) { return b[0] + n + k[0]; }\n'
CS = """// o formato do plant.c
namespace X;
public enum PlantResp : byte { Ok = 0, Cheia = 1, Senha = 5, SemSala = 7 }
public static class Ps2Plant {
    public const int Tamanho = 32, Versao = 4;
    static readonly byte[] a = "PLT1"u8.ToArray(), b = "SEMC"u8.ToArray();
}
"""


class ConsistenciaPlantadaTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = tempfile.TemporaryDirectory()
        raiz = Path(cls.tmp.name)
        src = raiz / "src"
        src.mkdir()
        (src / "plant.h").write_text(H, encoding="utf-8")
        (src / "plant.c").write_text(C, encoding="utf-8")
        cs = raiz / "cs" / "Ps2"
        cs.mkdir(parents=True)
        (cs / "Ps2Plant.cs").write_text(CS, encoding="utf-8")
        p = au.Projeto("plant", raiz, [src], [src], [], {"vu1": []})
        cls.achados, cls.tabela = co.etapa_consistencia([p], [raiz / "cs"])

    @classmethod
    def tearDownClass(cls):
        cls.tmp.cleanup()

    def _msgs(self, regra: str) -> list[str]:
        return [a.mensagem for a in self.achados if a.regra == regra]

    def test_constante_e_enum_diferentes(self):
        m = self._msgs("c-cs-constante-diferente")
        self.assertTrue(any("PLANT_VERSAO = 3" in x and "Versao = 4" in x for x in m), m)
        self.assertTrue(any("PL_SEM_SALA = 6" in x and "SemSala = 7" in x for x in m), m)  # o enum conta sozinho
        self.assertFalse(any("Tamanho" in x or "Cheia" in x or "Senha" in x for x in m), m)  # os iguais não

    def test_marca_sem_leitor(self):
        m = self._msgs("c-cs-marca-sem-leitor")
        self.assertTrue(any('"SEMC"' in x for x in m), m)
        self.assertFalse(any('"PLT1"' in x for x in m), m)

    def test_c_sem_o_proprio_h_e_declarada_sem_corpo(self):
        self.assertTrue(any(a.arquivo.endswith("plant.c") for a in self.achados if a.regra == "h-c-sem-o-proprio-h"))
        m = self._msgs("h-c-declarada-sem-corpo")
        self.assertTrue(any("Plant_Fantasma" in x for x in m), m)
        self.assertFalse(any("Plant_Ler" in x for x in m), m)


if __name__ == "__main__":
    unittest.main()
