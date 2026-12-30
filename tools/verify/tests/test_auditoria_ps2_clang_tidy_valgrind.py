"""AE3 (o clang-tidy) e AE6 (o valgrind): os leitores das saídas (a gravidade, o arquivo da engine, o falso que vira info,
a fonte que não compilou e o lugar do erro do memcheck)."""
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import auditoria_ps2_clang_tidy as ct  # noqa: E402
import auditoria_ps2_host as host  # noqa: E402
from auditoria_ps2_cppcheck import chave  # noqa: E402


class ClangTidyTests(unittest.TestCase):
    def test_achados_falso_e_nao_compilou(self):
        a = ("/mnt/c/x/engines/ps2/modelo3d/src/a.c:10:5: warning: Dereference of null pointer [clang-analyzer-core.NullDereference]\n"
             "/mnt/c/x/engines/ps2/modelo3d/src/a.c:20:5: warning: result of integer division used [bugprone-integer-division]\n"
             "/mnt/c/x/tools/ps2/ps2sdk/ee/include/kernel.h:3:1: warning: algo [bugprone-foo]\n")
        b = "/mnt/c/x/engines/ps2/modelo3d/src/b.c:1:10: error: 'x.h' file not found [clang-diagnostic-error]\n"
        fs = {chave("bugprone-integer-division", "engines/ps2/modelo3d/src/a.c", "result of integer division used"): "de propósito"}
        acs, nao = ct.ler({"a.c": a, "b.c": b}, fs)
        self.assertEqual(nao, {"b.c"})
        self.assertEqual([(x.gravidade, x.linha) for x in acs], [("alto", 10), ("info", 20)])  # o header do ps2sdk fica de fora

    def test_os_falsos_tem_motivo(self):
        for k, v in ct.falsos().items():
            self.assertTrue(len(v) > 15, k)


class ValgrindTests(unittest.TestCase):
    def test_o_lugar_e_a_gravidade(self):
        saida = ("==7== Invalid read of size 4\n"
                 "==7==    at 0x10A1B2: Copia (libc.c:5)\n"
                 "==7==    by 0x10A1C3: Sala_Teste (sala.c:88)\n"
                 "==7== \n"
                 "==7== Conditional jump or move depends on uninitialised value(s)\n"
                 "==7==    at 0x10B000: Mapa_Teste (mapa.c:12)\n"
                 "==7== 40 bytes in 1 blocks are definitely lost in loss record 1 of 1\n"
                 "==7==    at 0x4840: malloc (vg_replace_malloc.c:1)\n"
                 "==7==    by 0x10C000: Pacote_Teste (pacote.c:300)\n")
        cam = {"sala.c": "engines/ps2/modelo3d/src/sala.c", "mapa.c": "engines/ps2/modelo3d/src/mapa.c",
               "pacote.c": "engines/ps2/modelo3d/src/pacote.c"}
        acs = host.ler_valgrind("X_Teste", saida, cam)
        self.assertEqual([(x.gravidade, x.arquivo.split("/")[-1], x.linha, x.regra) for x in acs],
                         [("critico", "sala.c", 88, "vg-memoria"), ("alto", "mapa.c", 12, "vg-sem-valor"),
                          ("medio", "pacote.c", 300, "vg-vazamento")])

    def test_as_flags_sem_o_asan(self):
        self.assertFalse(any("sanitize" in f for f in host.FLAGS_VG))


if __name__ == "__main__":
    unittest.main()
