"""AU4 (16/11/2026): as duas máquinas virtuais do PS1 (o roteiro e a IA) compiladas no PC e conferidas.

Compila com o gcc -m32 o engines/ps1/src/script_vm.c (com o PS1_HOTRELOAD, o arquivo de roteiro ao vivo) e o
engines/ps1/src/ai_vm.c de verdade junto com o dados_vm_ps1/harness.c, que troca o resto do jogo por funções que só
anotam o que receberam: os achados PS1-A04-* do registro docs/ps1/AUDITORIA_PS1.md. Sem o gcc com -m32, pulado.
"""

from __future__ import annotations

import subprocess
import tempfile
import unittest
from pathlib import Path

from test_libc_sdk_ps1 import gcc_32

RAIZ = Path(__file__).resolve().parents[3]
HARNESS = Path(__file__).resolve().parent / "dados_vm_ps1" / "harness.c"


class VmPs1(unittest.TestCase):
    def test_roteiro_e_ia(self) -> None:
        gcc = gcc_32()
        if not gcc:
            self.skipTest("sem o gcc com -m32 nesta máquina")
        with tempfile.TemporaryDirectory() as d:
            exe = Path(d) / "vm.exe"
            cmd = [gcc, "-m32", "-std=gnu11", "-O1", "-w", "-DPS1_HOTRELOAD",
                   "-I", str(RAIZ / "engines" / "ps1" / "include"),
                   "-I", str(RAIZ / "projects" / "MeuJogoPS1" / "include"),
                   "-idirafter", str(RAIZ / "sdk" / "include"),
                   str(HARNESS), str(RAIZ / "engines" / "ps1" / "src" / "script_vm.c"),
                   str(RAIZ / "engines" / "ps1" / "src" / "ai_vm.c"), "-o", str(exe)]
            r = subprocess.run(cmd, capture_output=True, text=True)
            self.assertEqual(r.returncode, 0, f"não compilou:\n{r.stderr[-3000:]}")
            r = subprocess.run([str(exe)], capture_output=True, text=True, timeout=60)
            self.assertEqual(r.returncode, 0, r.stdout[-3000:])
            self.assertRegex(r.stdout, r"CONFERIDOS \d+ FALHAS 0")


if __name__ == "__main__":
    unittest.main()
