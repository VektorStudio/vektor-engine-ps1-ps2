"""LP9 (28/11/2026): a auditoria automática da engine do PS1, a mesma do PS2 (tools/verify/auditoria_ps2.py) com o
compilador do PS1 (mipsel-none-elf, o de tools/toolchains/ps1 ou o da variável PS1_GCC_BIN), os includes do PSn00bSDK e
as flags do Makefile do jogo. As etapas são as de lá, sem cópia: a compilação com os avisos extras e o -fanalyzer, o
código morto (o .c fora do Makefile, a função e o dado global sem referência, o #define sem uso), a memória (o tamanho
fixo por módulo e a pilha de cada função contra os 2 MB) e o relatório por gravidade com a lista de base.

Uso:
  python tools/verify/auditoria_ps1.py [--saida PASTA] [--gravar-base] [--sem-analyzer]
Sai com 1 quando há achado crítico novo (fora da base); 0 nos outros casos; 2 sem o compilador (SKIP não é aprovação).
"""
from __future__ import annotations

import argparse
import os
import sys
import time
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import auditoria_ps2 as au  # noqa: E402

ROOT = au.ROOT
ENGINE = ROOT / "engines" / "ps1"
JOGO = ROOT / "projects" / "MeuJogoPS1"  # o Makefile que diz o que entra no EXE (o ENGINE_C)
LIMITE_RAM = 2 * 1024 * 1024
# as flags do Makefile do jogo (sem as de saída e de dependência): o R3000 sem ponto flutuante
FLAGS = ["-march=r3000", "-mabi=32", "-EL", "-msoft-float", "-mno-gpopt", "-nostdlib", "-mdivide-breaks", "-fno-builtin",
         "-fno-strict-aliasing", "-D__NO_FLOAT__", "-std=c99", "-ffreestanding"]


def bin_ps1() -> Path:
    d = os.environ.get("PS1_GCC_BIN")
    return Path(d) if d else ROOT / "tools" / "toolchains" / "ps1" / "bin"


def projeto_ps1(raiz: Path = ENGINE, makefile_de: Path = JOGO) -> au.Projeto:
    """A engine do PS1 como um projeto da auditoria. A variante principal leva o nome "vu1" porque é o nome que as etapas
    de lá usam para a análise (o -fanalyzer, a pilha e o código morto); aqui ela é o build de sempre."""
    incs = [raiz / "include", makefile_de / "include", ROOT / "sdk" / "include"]
    p = au.Projeto("ps1", makefile_de, [raiz / "src"], incs, FLAGS, {"vu1": [], "teste": ["-DPS1_SELFTEST_GAMEPLAY", "-DPS1_SELFTEST_MC"],
                                                                         "final": ["-DPS1_FINAL"]}, iop=True)
    return p


def preparar(ps1_bin: Path) -> None:
    """As etapas de lá com o compilador do PS1 no lugar do do IOP (o mesmo alvo mipsel-none-elf) e sem os includes do IOP."""
    au.IOP_BIN = ps1_bin
    au.IOP_INCS = []
    au.ENGINE = ENGINE  # o inventário (AE1) anda pela engine do PS1
    au.BASE = ROOT / "tools" / "verify" / "auditoria_ps1_base.json"
    au.LIMITE_RAM = LIMITE_RAM


def fora_do_build(p: au.Projeto) -> list[au.Achado]:
    """O .c da engine que o Makefile do jogo não compila (fora do ENGINE_C: não entra no EXE). A etapa de lá procura o
    "nome.o" e pula o compilador do IOP; o Makefile do PS1 lista os nomes soltos."""
    import re
    mk = (p.pasta / "Makefile").read_text(encoding="utf-8", errors="replace") if (p.pasta / "Makefile").exists() else ""
    m = re.search(r"^ENGINE_C\s*=\s*(.*)$", mk, re.M)
    nomes = set(m.group(1).split()) if m else set()
    r = []
    for pasta in p.fontes:
        for f in sorted(pasta.glob("*.c")):
            if nomes and f.stem not in nomes and not au.de_fora(f):
                r.append(au.Achado("AE4", "medio", au.rel(f), 1, "arquivo-fora-do-build",
                                   "o Makefile do jogo não compila este arquivo (fora do ENGINE_C: não entra no EXE)"))
    return r


def main(argv: list[str] | None = None) -> int:
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    temp = Path("D:/PSX_TEMP") if Path("D:/").exists() else Path(os.environ.get("TEMP", "."))
    ap.add_argument("--saida", type=Path, default=temp / "auditoria_ps1" / time.strftime("%Y%m%d_%H%M%S"))
    ap.add_argument("--gravar-base", action="store_true")
    ap.add_argument("--sem-analyzer", action="store_true")
    a = ap.parse_args(argv)
    b = bin_ps1()
    if not (b / "mipsel-none-elf-gcc.exe").exists():
        print(f"SKIP: o gcc do PS1 não está em {b} (ponha o caminho em PS1_GCC_BIN; SKIP não é aprovação)")
        return 2
    preparar(b)
    t0 = time.time()
    ps = [projeto_ps1()]
    a.saida.mkdir(parents=True, exist_ok=True)
    achados, headers, objetos = au.etapa_compilar(ps, a.saida, not a.sem_analyzer)
    print("AE4: o código morto...", flush=True)
    achados += au.etapa_morto(ps, objetos) + fora_do_build(ps[0])
    print("AE5: a memória...", flush=True)
    am, tabela = au.etapa_memoria(ps, objetos)
    achados += am
    inv, resumo = au.etapa_inventario(ps, headers, objetos)
    return au.relatorio(a.saida, achados, inv, resumo, tabela, a.gravar_base, time.time() - t0)


if __name__ == "__main__":
    sys.exit(main())
