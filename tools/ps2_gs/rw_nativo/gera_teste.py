"""Gera engines/ps2/modelo3d/src/rw_nativo_teste.c: os cubos de referência do teste RWNATIVO (item 23 da fila).

1. gera_cubo.c (com a orwf) faz o cubo comum, em lista (cubo_lista.dff) e em faixa com 2 materiais (cubo_faixa.dff);
2. converte.cpp (com o librw, MIT, compilado na plataforma NULL) instancia os dois para o nativo de PS2;
3. os 4 arquivos vão como vetores em C para a engine: o teste lê o nativo e compara os triângulos com o comum.

Precisa do gcc/g++ do PC (w64devkit), do cmake e das duas bibliotecas nos lugares do aval:
  Documents/RW-OpenSpec/src (a orwf) e Documents/RW-OpenSpec-ref/librw (o librw).
Uso: python tools/ps2_gs/rw_nativo/gera_teste.py
"""
from __future__ import annotations

import subprocess
import sys
import tempfile
from pathlib import Path

AQUI = Path(__file__).resolve().parent
RAIZ = AQUI.parents[2]
DOCS = RAIZ.parent
ORWF = DOCS / "RW-OpenSpec" / "src"
LIBRW = DOCS / "RW-OpenSpec-ref" / "librw"
SAIDA = RAIZ / "engines" / "ps2" / "modelo3d" / "src" / "rw_nativo_teste.c"


def rodar(cmd: list[str], cwd: Path | None = None) -> None:
    r = subprocess.run(cmd, cwd=cwd, capture_output=True, text=True)
    if r.returncode != 0:
        sys.exit(f"falhou: {' '.join(cmd)}\n{r.stdout}\n{r.stderr}")


def main() -> int:
    tmp = Path(tempfile.mkdtemp(prefix="rw_nativo_"))
    exe = ".exe" if sys.platform == "win32" else ""
    # o librw na plataforma NULL (só a parte portátil)
    b = tmp / "librw"
    b.mkdir()
    gen = ["-G", "MinGW Makefiles"] if sys.platform == "win32" else []
    rodar(["cmake", *gen, "-DLIBRW_PLATFORM=NULL", "-DLIBRW_TOOLS=OFF", "-DLIBRW_INSTALL=OFF", str(LIBRW)], cwd=b)
    rodar(["cmake", "--build", ".", "-j8"], cwd=b)
    lib = next(b.rglob("librw.a"))
    rodar(["gcc", "-std=c99", "-O1", f"-I{ORWF}", str(AQUI / "gera_cubo.c"), *map(str, sorted(ORWF.glob("orwf_*.c"))), "-o", str(tmp / f"gera_cubo{exe}")])
    rodar(["g++", "-std=c++11", "-O1", f"-I{LIBRW}", f"-I{LIBRW / 'src'}", str(AQUI / "converte.cpp"), str(lib), "-o", str(tmp / f"converte{exe}")])
    arquivos = {}
    for nome, extra in (("lista", []), ("faixa", ["faixa"])):
        comum, nativo = tmp / f"cubo_{nome}.dff", tmp / f"cubo_{nome}_ps2.dff"
        rodar([str(tmp / f"gera_cubo{exe}"), str(comum), *extra])
        rodar([str(tmp / f"converte{exe}"), str(comum), str(nativo)])
        arquivos[f"g_RwCubo{nome.capitalize()}Comum"] = comum.read_bytes()
        arquivos[f"g_RwCubo{nome.capitalize()}Ps2"] = nativo.read_bytes()
    linhas = ["/* GERADO por tools/ps2_gs/rw_nativo/gera_teste.py: os cubos de referência do RWNATIVO (item 23 da fila).",
              " * O comum foi feito pela orwf (gera_cubo.c) e o nativo de PS2 pelo librw (converte.cpp, MIT). Não edite à mão. */",
              "#include <stddef.h>", ""]
    for nome, dados in arquivos.items():
        linhas.append(f"const unsigned char {nome}[{len(dados)}] __attribute__((aligned(16))) = {{")
        for i in range(0, len(dados), 24):
            linhas.append("    " + ", ".join(f"0x{x:02X}" for x in dados[i:i + 24]) + ",")
        linhas.append("};")
        linhas.append(f"const size_t {nome}Tam = {len(dados)};")
        linhas.append("")
    SAIDA.write_text("\n".join(linhas), encoding="utf-8")
    print(f"{SAIDA}: " + ", ".join(f"{n} {len(d)} bytes" for n, d in arquivos.items()))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
