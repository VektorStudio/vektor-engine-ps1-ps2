"""AE3: o leitor da saída do cppcheck (a gravidade, o caminho da engine e o alarme falso conferido que vira info)."""
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import auditoria_ps2_cppcheck as c  # noqa: E402


class LerTests(unittest.TestCase):
    def test_gravidade_caminho_e_falso(self):
        saida = ("/mnt/c/x/engines/ps2/modelo3d/src/a.c:10:error:arrayIndexOutOfBounds:Array 'v[4]' accessed at index 9\n"
                 "/mnt/c/x/engines/ps2/modelo3d/src/b.c:20:warning:uninitvar:Uninitialized variable: m\n"
                 "/mnt/c/x/engines/ps2/modelo3d/src/c.c:30:style:unusedVariable:Unused variable: k\n"
                 "nada que se pareça com um achado\n")
        falso = {c.chave("cppcheck-uninitvar", "engines/ps2/modelo3d/src/b.c", "Uninitialized variable: m"): "preenchida antes"}
        acs = c.ler(saida, falso)
        self.assertEqual(len(acs), 2)  # o style fica de fora
        self.assertEqual((acs[0].gravidade, acs[0].arquivo, acs[0].linha), ("alto", "engines/ps2/modelo3d/src/a.c", 10))
        self.assertEqual(acs[1].gravidade, "info")
        self.assertIn("alarme falso: preenchida antes", acs[1].mensagem)

    def test_a_chave_ignora_os_numeros(self):
        self.assertEqual(c.chave("r", "f.c", "index 9 of 4"), c.chave("r", "f.c", "index 12 of 8"))

    def test_os_falsos_tem_motivo(self):
        for k, v in c.falsos().items():
            self.assertTrue(k.startswith("cppcheck-") and len(v) > 20, k)


if __name__ == "__main__":
    unittest.main()
