"""P38 (14/11/2026): o 4º muro contra o float no PS1, no binário.

O PS1 não tem a unidade de ponto flutuante (o COP1): uma instrução dela no programa trava o console com a exceção de
coprocessador inexistente. As 3 camadas de antes olham o código-fonte (o SilicioLinter.cs, o `#pragma GCC poison` e as
flags `-msoft-float -Wdouble-promotion -Werror`); esta olha o ELF (antes de virar EXE, para ter os nomes das funções),
e pega o float que venha de uma biblioteca já compilada ou de asm. O `lwc2`/`swc2`/`mfc2`/`ctc2` são da GTE (o COP2) e
são certos.

Uso: python float_binario.py <MAIN.ELF> [objdump]   (sai com 1 se achar)
"""
from __future__ import annotations

import re
import subprocess
import sys
from pathlib import Path

# as instruções do COP1 (MIPS I/II, as que o GCC ou o asm poderiam pôr): load/store, move, controle, aritmética,
# conversão, comparação e desvio pelo resultado da comparação
_COP1 = re.compile(r"^(lwc1|swc1|ldc1|sdc1|mtc1|mfc1|ctc1|cfc1|dmtc1|dmfc1|bc1[ft]l?|"
                   r"(add|sub|mul|div|abs|neg|mov|sqrt|round\.w|trunc\.w|ceil\.w|floor\.w)\.[sd]|"
                   r"cvt\.[sdw]\.[sdw]|c\.[a-z]+\.[sd])$")
_FUNCAO = re.compile(r"^[0-9a-fA-F]+ <(.+)>:$")
_LINHA = re.compile(r"^\s*([0-9a-fA-F]+):\s+[0-9a-fA-F]{8}\s+(\S+)")


def achar(elf: Path, objdump: Path) -> list[tuple[str, str, str]]:
    """(endereço, instrução, função) de cada instrução do COP1 no código do ELF."""
    r = subprocess.run([str(objdump), "-d", str(elf)], capture_output=True, text=True, encoding="utf-8", errors="replace",
                       timeout=300)
    if r.returncode != 0:
        raise RuntimeError(f"o objdump falhou ({r.returncode}): {r.stderr[:200]}")
    achados, funcao = [], "?"
    for linha in r.stdout.splitlines():
        m = _FUNCAO.match(linha.strip())
        if m:
            funcao = m.group(1)
            continue
        m = _LINHA.match(linha)
        if m and _COP1.match(m.group(2)):
            achados.append((m.group(1), m.group(2), funcao))
    return achados


def objdump_padrao(raiz: Path) -> Path:
    exe = ".exe" if sys.platform == "win32" else ""
    return raiz / "tools" / "toolchains" / "ps1" / "bin" / f"mipsel-none-elf-objdump{exe}"


if __name__ == "__main__":
    if len(sys.argv) < 2:
        print(__doc__)
        sys.exit(2)
    raiz = Path(__file__).resolve().parents[2]
    od = Path(sys.argv[2]) if len(sys.argv) > 2 else objdump_padrao(raiz)
    lista = achar(Path(sys.argv[1]), od)
    for end, ins, fn in lista[:20]:
        print(f"FLOAT {end} {ins} em {fn}")
    print(f"{len(lista)} instrução(ões) de float (COP1) no binário")
    sys.exit(1 if lista else 0)
