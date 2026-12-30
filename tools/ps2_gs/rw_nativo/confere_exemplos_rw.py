"""A prova extra do personagem RenderWare (DT-109) com arquivos de fora do repositório: cada .dff com .anm ao lado (nas
pastas dadas, ou nas pastas de documentação do usuário em Downloads) é animado pelo librw (gera_personagem_rw confere) e
o teste RwPs2LibrwTests.OutsideSkinnedModelsMatchTheLibrwSkin compara o leitor do Studio vértice a vértice. Nada desses
arquivos é copiado para o repositório: tudo fica numa pasta temporária.

Uso: python tools/ps2_gs/rw_nativo/confere_exemplos_rw.py [librw.a já compilado] [pasta ...]
"""
from __future__ import annotations

import os
import subprocess
import sys
import tempfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import gera_referencias_rw as ref  # noqa: E402

TIPO_1 = bytes([1, 0, 0, 0])


def main() -> int:
    args = sys.argv[1:]
    lib = Path(args.pop(0)) if args and args[0].endswith(".a") else None
    pastas = [Path(a) for a in args] or [Path.home() / "Downloads" / p for p in ("PS2 documentação", "ps2 documentação 2", "ps2 documentação 3")]
    tmp = Path(tempfile.mkdtemp(prefix="rwconf_"))
    exe = ".exe" if sys.platform == "win32" else ""
    lib = lib or ref.compilar_librw(tmp)
    prog = tmp / f"gera_personagem_rw{exe}"
    ref.rodar(["g++", "-std=c++11", "-O1", "-DRW_NULL", f"-I{ref.LIBRW}", f"-I{ref.LIBRW / 'src'}", str(ref.AQUI / "gera_personagem_rw.cpp"), str(lib), "-o", str(prog)])
    linhas = []
    for pasta in pastas:
        if not pasta.exists():
            continue
        for dff in sorted(pasta.rglob("*.dff")):
            # só as chaves do tipo 1 (as comprimidas, tipo 2, nem o librw lê: ele para)
            anms = [a for a in sorted(dff.parent.glob("*.anm")) if a.read_bytes()[16:20] == TIPO_1]
            if not anms:
                continue
            saida = tmp / f"{len(linhas)}.txt"
            r = subprocess.run([str(prog), "confere", str(dff), str(saida), *map(str, anms)], capture_output=True, text=True)
            if r.returncode != 0 or not saida.exists():
                print(f"{dff}: o librw não animou ({r.stdout.strip()} {r.returncode})")
                continue
            lidas = {l.split(" ")[1] for l in saida.read_text(encoding="utf-8").splitlines() if l.startswith("personagem ")}
            usadas = [a for a in anms if a.stem in lidas]
            linhas.append("|".join([str(dff), str(saida), *map(str, usadas)]))
            print(f"{dff}: {len(usadas)} clipe(s) animados pelo librw")
    if not linhas:
        print("nenhum .dff com .anm encontrado")
        return 1
    lista = tmp / "lista.txt"
    lista.write_text("\n".join(linhas) + "\n", encoding="utf-8")
    env = dict(os.environ, PS1ENGINE_RW_CONFERE=str(lista))
    r = subprocess.run(["dotnet", "test", str(ref.RAIZ / "tests" / "Ps2Engine.Tests"), "--filter",
                        "FullyQualifiedName~RwPs2LibrwTests.OutsideSkinnedModelsMatchTheLibrwSkin"], env=env, capture_output=True, text=True)
    print("\n".join(l for l in r.stdout.splitlines() if "Aprovado" in l or "falha" in l.lower() or "vértices, pior" in l))
    resultado = tmp / "resultado.txt"
    if resultado.exists():
        print(resultado.read_text(encoding="utf-8"))
    return r.returncode


if __name__ == "__main__":
    raise SystemExit(main())
