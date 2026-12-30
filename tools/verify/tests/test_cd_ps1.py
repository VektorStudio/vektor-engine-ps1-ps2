"""AU5 (16/11/2026): a leitura em segundo plano do CD do PS1 (engines/ps1/src/cd_stream.c) compilada no PC.

Fora do console o cd_stream.c usa a imitação do leitor que ele mesmo traz; o dados_cd_ps1/harness.c confere o buffer
que não cabe (recusado), a leitura que cabe (até o fim) e a troca de disco que não pode dizer "sucesso" sem a tampa
abrir: os achados PS1-A05-* do registro docs/ps1/AUDITORIA_PS1.md. Sem o gcc com -m32, pulado.
"""

from __future__ import annotations

import subprocess
import tempfile
import unittest
from pathlib import Path

from test_libc_sdk_ps1 import gcc_32

RAIZ = Path(__file__).resolve().parents[3]
HARNESS = Path(__file__).resolve().parent / "dados_cd_ps1" / "harness.c"


class CdPs1(unittest.TestCase):
    def test_leitura_e_troca_de_disco(self) -> None:
        gcc = gcc_32()
        if not gcc:
            self.skipTest("sem o gcc com -m32 nesta máquina")
        with tempfile.TemporaryDirectory() as d:
            exe = Path(d) / "cd.exe"
            cmd = [gcc, "-m32", "-std=gnu11", "-O1", "-w",
                   "-I", str(RAIZ / "engines" / "ps1" / "include"),
                   "-I", str(RAIZ / "projects" / "MeuJogoPS1" / "include"),
                   "-idirafter", str(RAIZ / "sdk" / "include"),
                   str(HARNESS), str(RAIZ / "engines" / "ps1" / "src" / "cd_stream.c"), "-o", str(exe)]
            r = subprocess.run(cmd, capture_output=True, text=True)
            self.assertEqual(r.returncode, 0, f"não compilou:\n{r.stderr[-3000:]}")
            r = subprocess.run([str(exe)], capture_output=True, text=True, timeout=60)
            self.assertEqual(r.returncode, 0, r.stdout[-3000:])
            self.assertRegex(r.stdout, r"CONFERIDOS \d+ FALHAS 0")


class FmvPs1(unittest.TestCase):
    def test_o_tamanho_do_quadro_e_conferido(self) -> None:
        # AU6 (PS1-A06-ERR-001): o quadro do .STR maior que a tela (ou vazio) é recusado antes do MDEC; o fmv.c usa a
        # GPU e o MDEC do console, então aqui só a conferência de que a proteção está no código (o STRTEST do gate do
        # emulador prova o vídeo de verdade)
        fmv = (RAIZ / "engines" / "ps1" / "src" / "fmv.c").read_text(encoding="utf-8")
        self.assertIn("f->width > FMV_WIDTH", fmv)
        self.assertIn("f->height > FMV_HEIGHT", fmv)
        self.assertIn("sizeof(FmvFrame) <= SCENE_ARENA_SIZE", fmv)


if __name__ == "__main__":
    unittest.main()
