"""AU2 (16/11/2026): a matemática fixa e a GTE do PS1 compiladas no PC e conferidas.

Compila com o gcc -m32 o dados_gte_ps1/harness.c junto com os arquivos de verdade: o engines/ps1/include/math_fix.h,
o engines/ps1/src/ps1_libgte.c (no PC ele usa a imitação da GTE em C) e o sdk/src/psxgte_isin.c. O harness confere
contra a conta em double do PC (o registro docs/ps1/AUDITORIA_PS1.md, achados PS1-A02-*). Confere também, no
assembly e no C da engine, o que só existe no console: os códigos das instruções da GTE em sdk/src/ps1_gte_ops.s iguais
aos do sdk/include/inline_c.h, e que nada da engine volta a declarar o RotMatrix/MulMatrix0 "weak" nem o FastSinQ12.
Sem o gcc com -m32 o teste é pulado.
"""

from __future__ import annotations

import re
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[3]
HARNESS = Path(__file__).resolve().parent / "dados_gte_ps1" / "harness.c"


def gcc_32() -> str | None:
    gcc = shutil.which("gcc")
    if not gcc:
        return None
    with tempfile.TemporaryDirectory() as d:
        c = Path(d) / "t.c"
        c.write_text("int main(void){return sizeof(long)==4?0:1;}\n", encoding="utf-8")
        r = subprocess.run([gcc, "-m32", str(c), "-o", str(Path(d) / "t.exe")], capture_output=True, text=True)
        if r.returncode != 0:
            return None
    return gcc


class GtePs1(unittest.TestCase):
    def test_a_matematica_e_a_imitacao_da_gte(self) -> None:
        gcc = gcc_32()
        if not gcc:
            self.skipTest("sem o gcc com -m32 nesta máquina")
        with tempfile.TemporaryDirectory() as d:
            exe = Path(d) / "gte.exe"
            cmd = [gcc, "-m32", "-std=gnu11", "-O1", "-fno-builtin", "-w",
                   "-I", str(RAIZ / "engines" / "ps1" / "include"), "-I", str(RAIZ / "sdk" / "include"),
                   str(HARNESS), str(RAIZ / "engines" / "ps1" / "src" / "ps1_libgte.c"),
                   str(RAIZ / "sdk" / "src" / "psxgte_isin.c"), "-o", str(exe), "-lm"]
            r = subprocess.run(cmd, capture_output=True, text=True)
            self.assertEqual(r.returncode, 0, f"não compilou:\n{r.stderr[-3000:]}")
            r = subprocess.run([str(exe)], capture_output=True, text=True, timeout=300)
            saida = r.stdout.strip()
            self.assertIn("CONFERIDOS", saida, saida[-2000:])
            self.assertEqual(r.returncode, 0, saida[-3000:])
            self.assertRegex(saida, r"CONFERIDOS \d{3,} FALHAS 0")

    def test_os_codigos_da_gte_no_assembly(self) -> None:
        # PS1-A02-ERR-008: cada cop2 do ps1_gte_ops.s igual ao da macro do inline_c.h do SDK
        inline = (RAIZ / "sdk" / "include" / "inline_c.h").read_text(encoding="utf-8", errors="replace")
        ops = (RAIZ / "sdk" / "src" / "ps1_gte_ops.s").read_text(encoding="utf-8")
        nomes = {"RTPS": "rtps", "RTPT": "rtpt", "NCLIP": "nclip", "NCT": "nct", "DPCT": "dpct"}
        for instr, macro in nomes.items():
            m = re.search(r"#define gte_" + macro + r"\(\)[^#]*?cop2 (0x[0-9A-Fa-f]+)", inline, re.S)
            self.assertIsNotNone(m, f"a macro gte_{macro} sumiu do inline_c.h")
            certo = int(m.group(1), 16)
            achado = re.search(r"cop2\s+(0x[0-9A-Fa-f]+)\s+/\*[^*]*\b" + instr + r"\b", ops)
            self.assertIsNotNone(achado, f"o {instr} sumiu do ps1_gte_ops.s")
            self.assertEqual(int(achado.group(1), 16), certo, f"{instr}: o código do assembly difere do inline_c.h")

    def test_sem_a_segunda_rotmatrix(self) -> None:
        # PS1-A02-ERR-001/002: a RotMatrix e o MulMatrix0 são os do SDK (X·Y·Z, só a rotação); nada de cópia "weak"
        for pasta in (RAIZ / "engines" / "ps1" / "src", RAIZ / "engines" / "ps1" / "include"):
            for arq in list(pasta.glob("*.c")) + list(pasta.glob("*.h")):
                texto = arq.read_text(encoding="utf-8", errors="replace")
                # só as definições (o comentário que explica a saída pode citar o nome)
                self.assertIsNone(re.search(r"int32_t\s+FastSinQ12\s*\(", texto), f"{arq.name}: o seno errado voltou")
                self.assertIsNone(re.search(r"weak\)\)\s*\n\s*MATRIX \*(RotMatrix|MulMatrix0)\b", texto),
                                  f"{arq.name}: uma RotMatrix/MulMatrix0 'weak' voltou")


if __name__ == "__main__":
    unittest.main()
