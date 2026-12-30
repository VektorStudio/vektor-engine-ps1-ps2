"""AU7 (16/11/2026): o som do PS1 (engines/ps1/src/spu_audio.c) compilado no PC.

O dados_spu_ps1/harness.c confere a amostra que passaria do fim da RAM de som (PS1-A07-ERR-001 do registro
docs/ps1/AUDITORIA_PS1.md). Confere também, no código, que o SPU_PlaySound grava o quadro do KEY_ON (PS1-A07-ERR-002;
o SPUGROUPTEST do gate do emulador prova o comportamento com a SPU de verdade). Sem o gcc com -m32, pulado.
"""

from __future__ import annotations

import re
import subprocess
import tempfile
import unittest
from pathlib import Path

from test_libc_sdk_ps1 import gcc_32

RAIZ = Path(__file__).resolve().parents[3]
HARNESS = Path(__file__).resolve().parent / "dados_spu_ps1" / "harness.c"
SPU = RAIZ / "engines" / "ps1" / "src" / "spu_audio.c"


class SpuPs1(unittest.TestCase):
    def test_a_ram_de_som(self) -> None:
        gcc = gcc_32()
        if not gcc:
            self.skipTest("sem o gcc com -m32 nesta máquina")
        with tempfile.TemporaryDirectory() as d:
            exe = Path(d) / "spu.exe"
            cmd = [gcc, "-m32", "-std=gnu11", "-O1", "-w",
                   "-I", str(RAIZ / "engines" / "ps1" / "include"),
                   "-I", str(RAIZ / "projects" / "MeuJogoPS1" / "include"),
                   "-idirafter", str(RAIZ / "sdk" / "include"), str(HARNESS), str(SPU), "-o", str(exe)]
            r = subprocess.run(cmd, capture_output=True, text=True)
            self.assertEqual(r.returncode, 0, f"não compilou:\n{r.stderr[-3000:]}")
            r = subprocess.run([str(exe)], capture_output=True, text=True, timeout=60)
            self.assertEqual(r.returncode, 0, r.stdout[-3000:])
            self.assertRegex(r.stdout, r"CONFERIDOS \d+ FALHAS 0")

    def test_cada_caminho_grava_o_quadro_do_key_on(self) -> None:
        # cada função que liga uma voz (SPU_PlaySound, SPU_PlaySample, SPU_PlaySampleIn) grava o start_vbl
        texto = SPU.read_text(encoding="utf-8")
        for nome in ("SPU_PlaySound", "SPU_PlaySample", "SPU_PlaySampleIn"):
            m = re.search(r"^int " + nome + r"\(.*?^\}", texto, re.S | re.M)
            self.assertIsNotNone(m, f"{nome} sumiu do spu_audio.c")
            self.assertIn("start_vbl = NowVbl()", m.group(0), f"{nome} não grava o quadro do KEY_ON")


if __name__ == "__main__":
    unittest.main()
