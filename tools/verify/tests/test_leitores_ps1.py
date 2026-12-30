"""AU3 (16/11/2026): os leitores de TMD e de TIM do PS1 compilados no PC e conferidos.

Extrai do engines/ps1/src/room_render.c o Tmd_BindStart/Tmd_BindStep/Tmd_Bind de verdade (com os tipos do
room_render.h) e compila, com o gcc -m32, junto com o engines/ps1/include/tim_check.h (a conferência única das TIM) e
o dados_leitores_ps1/harness.c. Passa por eles todos os .tmd e .tim do git (nenhum arquivo bom pode ser recusado) e
arquivos estragados de propósito (têm de ser recusados): os achados PS1-A03-* do registro docs/ps1/AUDITORIA_PS1.md.
Confere também que os leitores de TIM da engine passam pela conferência única. Sem o gcc com -m32 o teste é pulado.
"""

from __future__ import annotations

import re
import subprocess
import tempfile
import unittest
from pathlib import Path

from test_libc_sdk_ps1 import extrair_funcoes, gcc_32

RAIZ = Path(__file__).resolve().parents[3]
HARNESS = Path(__file__).resolve().parent / "dados_leitores_ps1" / "harness.c"
FORA = ("_arquivado", "terceiros", "referencias", "codigo_fonte_partes", ".claude/")


def arquivos_do_git(*padroes: str) -> list[str]:
    r = subprocess.run(["git", "ls-files", "-z", "--", *padroes], cwd=RAIZ, capture_output=True)
    nomes = [n for n in r.stdout.decode("utf-8", "replace").split("\0") if n]
    return [str(RAIZ / n) for n in nomes if not any(f in n for f in FORA)]


class LeitoresPs1(unittest.TestCase):
    def test_tmd_e_tim(self) -> None:
        gcc = gcc_32()
        if not gcc:
            self.skipTest("sem o gcc com -m32 nesta máquina")
        rr = (RAIZ / "engines" / "ps1" / "src" / "room_render.c").read_text(encoding="utf-8")
        hh = (RAIZ / "engines" / "ps1" / "include" / "room_render.h").read_text(encoding="utf-8")
        tipo_m = re.search(r"typedef struct \{[^{}]*\} TmdModel;", hh)
        tipo_j = re.search(r"typedef struct TmdBindJob \{[^{}]*\} TmdBindJob;", hh)
        self.assertIsNotNone(tipo_m, "o TmdModel sumiu do room_render.h")
        self.assertIsNotNone(tipo_j, "o TmdBindJob sumiu do room_render.h")
        cabecalho = (
            "#include <stdint.h>\n#include <stdbool.h>\n#include <string.h>\n#include <psxgte.h>\n"
            + tipo_m.group(0) + "\n" + tipo_j.group(0) + "\n"
            # a raiz inteira do jogo (game_combat.c) só para a esfera; aqui a conta simples
            + "static uint32_t Combat_Isqrt(uint32_t v) { uint32_t r = 0, b = 1u << 30; while (b > v) b >>= 2;"
            " while (b) { if (v >= r + b) { v -= r + b; r = (r >> 1) + b; } else r >>= 1; b >>= 2; } return r; }\n"
            + extrair_funcoes(rr, ["rd32", "rd16", "Tmd_BindStart", "Tmd_BindStep", "Tmd_Bind"])
        )
        arquivos = arquivos_do_git("*.tmd", "*.TMD", "*.tim", "*.TIM")
        self.assertGreater(len(arquivos), 100, "poucos arquivos de TMD e TIM no git")
        with tempfile.TemporaryDirectory() as d:
            pasta = Path(d)
            (pasta / "tmd_extraido.h").write_text(cabecalho, encoding="utf-8")
            exe = pasta / "leitores.exe"
            cmd = [gcc, "-m32", "-std=gnu11", "-O1", "-fno-builtin", "-w", "-I", str(pasta),
                   # o SDK depois dos cabeçalhos do PC: o stdio.h e o stdlib.h do harness são os do PC
                   "-I", str(RAIZ / "engines" / "ps1" / "include"), "-idirafter", str(RAIZ / "sdk" / "include"),
                   str(HARNESS), "-o", str(exe)]
            r = subprocess.run(cmd, capture_output=True, text=True)
            self.assertEqual(r.returncode, 0, f"não compilou:\n{r.stderr[-3000:]}")
            lista = pasta / "arquivos.txt"
            # os nomes vão pela linha de comando em lotes (o Windows limita o tamanho dela)
            saidas, codigo = [], 0
            for i in range(0, len(arquivos), 150):
                r = subprocess.run([str(exe), *arquivos[i:i + 150]], capture_output=True, text=True, timeout=300)
                saidas.append(r.stdout)
                codigo |= r.returncode
            saida = "\n".join(saidas)
            self.assertEqual(codigo, 0, saida[-3000:])
            self.assertIsNone(re.search(r"^FALHA ", saida, re.M), saida[-3000:])
            self.assertEqual(len(re.findall(r"FALHAS 0\b", saida)), len(saidas), saida[-3000:])

    def test_os_leitores_de_tim_usam_a_conferencia(self) -> None:
        # PS1-A03-ERR-005: os quatro leitores de cabeçalho de TIM da engine passam pelo Tim_Check
        src = RAIZ / "engines" / "ps1" / "src"
        for arq in ("assets.c", "scene_manager.c", "font.c", "main.c"):
            texto = (src / arq).read_text(encoding="utf-8")
            self.assertIn("Tim_Check(", texto, f"{arq} não usa a conferência única da TIM")
        self.assertNotIn("UploadTimClut", (src / "scene_manager.c").read_text(encoding="utf-8"))


if __name__ == "__main__":
    unittest.main()
