"""AU1 (16/11/2026): as funções da libc do SDK do PS1 compiladas no PC e conferidas.

O teste extrai as funções de verdade de sdk/src (o vsnprintf inteiro; o strtoll e o strtol; o qsort e o
ps1_safe_vsnprintf), renomeia cada uma com o sufixo _sdk e compila com o gcc -m32 (o long de 32 bits, como no R3000)
junto com dados_libc_sdk/harness.c, que confere os resultados. Prova as correções PS1-A01-ERR-001 a ERR-005 do registro
docs/ps1/AUDITORIA_PS1.md. Sem o gcc com -m32 o teste é pulado (e o gate mostra o SKIP).
"""

from __future__ import annotations

import re
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[3]
SDK = RAIZ / "sdk" / "src"
HARNESS = Path(__file__).resolve().parent / "dados_libc_sdk" / "harness.c"


def extrair_funcoes(texto: str, nomes: list[str]) -> str:
    """Devolve a definição de cada função (do começo da linha da assinatura até a chave que fecha o corpo)."""
    partes = []
    for nome in nomes:
        achou = False
        for m in re.finditer(r"^[A-Za-z_][^\n;{}#=]*?\b" + re.escape(nome) + r"\s*\(", texto, re.M):
            resto = texto[m.end():]
            chave, ponto = resto.find("{"), resto.find(";")
            if chave < 0 or (0 <= ponto < chave):
                continue  # só um protótipo
            i = m.end() + chave
            nivel = 0
            for j in range(i, len(texto)):
                if texto[j] == "{":
                    nivel += 1
                elif texto[j] == "}":
                    nivel -= 1
                    if nivel == 0:
                        partes.append(texto[m.start():j + 1])
                        achou = True
                        break
            break
        if not achou:
            raise AssertionError(f"a função {nome} não foi achada no SDK")
    return "\n\n".join(partes) + "\n"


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


class LibcSdkPs1(unittest.TestCase):
    def test_as_funcoes_corrigidas_no_au1(self) -> None:
        gcc = gcc_32()
        if not gcc:
            self.skipTest("sem o gcc com -m32 nesta máquina")
        with tempfile.TemporaryDirectory() as d:
            pasta = Path(d)
            # 1. o vsnprintf: o arquivo inteiro, sem os #include do SDK (o PC tem os dele)
            vs = (SDK / "libc_vsprintf.c").read_text(encoding="utf-8")
            vs = "\n".join(l for l in vs.splitlines() if not l.lstrip().startswith("#include"))
            (pasta / "u_vsprintf.c").write_text(
                "#include <stdarg.h>\n#include <stddef.h>\nunsigned int strlen(const char *);\n" + vs, encoding="utf-8")
            # 2. o strtoll e o strtol (e os ajudantes)
            st = (SDK / "libc_string.c").read_text(encoding="utf-8")
            (pasta / "u_strtol.c").write_text(
                "#include <stddef.h>\n" + extrair_funcoes(st, ["isspace", "valor_do_digito", "le_inteiro", "strtoll", "strtol"]),
                encoding="utf-8")
            # 3. o qsort e o ps1_safe_vsnprintf
            pl = (SDK / "ps1_libc.c").read_text(encoding="utf-8")
            tipo = re.search(r"typedef struct \{[^}]*\} PartitionRange;", pl)
            self.assertIsNotNone(tipo, "o PartitionRange sumiu do ps1_libc.c")
            (pasta / "u_ps1libc.c").write_text(
                "#include <stdint.h>\n#include <stddef.h>\n#include <stdarg.h>\n" + tipo.group(0) + "\n"
                + extrair_funcoes(pl, ["swap_elements", "insertion_sort", "partition_step", "qsort", "format_unsigned",
                                       "ps1_safe_vsnprintf"]),
                encoding="utf-8")

            renomear = {
                "u_vsprintf.c": ["vsnprintf", "vsprintf", "sprintf", "snprintf", "libc_ulltoa", "put_in_string",
                                 "get_arg_in_size"],
                "u_strtol.c": ["isspace", "strtoll", "strtol"],
                "u_ps1libc.c": ["qsort", "ps1_safe_vsnprintf"],
            }
            objetos = []
            for fonte, nomes in renomear.items():
                obj = pasta / (fonte[:-2] + ".o")
                cmd = [gcc, "-m32", "-std=gnu11", "-O2", "-fno-builtin", "-w", "-c", str(pasta / fonte), "-o", str(obj)]
                cmd += [f"-D{n}={n}_sdk" for n in nomes]
                r = subprocess.run(cmd, capture_output=True, text=True)
                self.assertEqual(r.returncode, 0, f"{fonte} não compilou:\n{r.stderr[-2000:]}")
                objetos.append(str(obj))
            exe = pasta / "harness.exe"
            r = subprocess.run([gcc, "-m32", "-O1", "-D__USE_MINGW_ANSI_STDIO=1", str(HARNESS), *objetos, "-o", str(exe)],
                               capture_output=True, text=True)
            self.assertEqual(r.returncode, 0, f"o harness não compilou:\n{r.stderr[-2000:]}")
            r = subprocess.run([str(exe)], capture_output=True, text=True, timeout=120)
            saida = r.stdout.strip()
            self.assertIn("CONFERIDOS", saida, saida[-2000:])
            self.assertEqual(r.returncode, 0, saida[-3000:])
            self.assertRegex(saida, r"CONFERIDOS \d{3,} FALHAS 0")


if __name__ == "__main__":
    unittest.main()
