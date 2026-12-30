"""ES1 (19/11/2026): a trava de memória no build (tools/verify/trava_memoria.py).

O gate recusa um ELF de prova que passa do mapa (o ps2link sem memória dinâmica, o jogo do PS2 que invade a arena, o
jogo do PS1 sem pilha) e aceita os que cabem, com e sem os símbolos.
"""
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(RAIZ / "tools" / "verify"))
import trava_memoria  # noqa: E402


class TravaMemoriaTests(unittest.TestCase):
    def test_autoteste(self):
        self.assertEqual(trava_memoria.autoteste(), [])

    def test_o_comando_recusa_o_elf_que_passa(self):
        with tempfile.TemporaryDirectory() as d:
            passa = Path(d) / "passa.elf"
            cabe = Path(d) / "cabe.elf"
            passa.write_bytes(trava_memoria._elf_de_prova(0x000F9000, True))  # a tela PRDS com o pacote no .bss
            cabe.write_bytes(trava_memoria._elf_de_prova(0x000DE660, False))  # o ps2link original, sem símbolos
            script = str(RAIZ / "tools" / "verify" / "trava_memoria.py")
            r1 = subprocess.run([sys.executable, script, "ps2link", str(passa)], capture_output=True, text=True, encoding="utf-8")
            r2 = subprocess.run([sys.executable, script, "ps2link", str(cabe)], capture_output=True, text=True, encoding="utf-8")
            r3 = subprocess.run([sys.executable, script, "ps2link", __file__], capture_output=True, text=True, encoding="utf-8")
        self.assertEqual(r1.returncode, 1, r1.stdout)
        self.assertIn("NÃO CABE", r1.stdout)
        self.assertEqual(r2.returncode, 0, r2.stdout)
        self.assertEqual(r3.returncode, 2, r3.stdout)

    def test_o_jogo_do_ps2_nao_entra_na_arena(self):
        self.assertTrue(trava_memoria.conferir("ps2", trava_memoria.PS2_ARENA)[0])
        self.assertFalse(trava_memoria.conferir("ps2", trava_memoria.PS2_ARENA + 1)[0])


if __name__ == "__main__":
    unittest.main()
