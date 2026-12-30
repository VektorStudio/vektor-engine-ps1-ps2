#!/usr/bin/env python3
"""Gera o codigo_fonte_completo_engine.txt: todo o código-fonte do projeto num arquivo só, por módulo.

Pega os arquivos que o git conhece (e os novos ainda não commitados, fora os ignorados), só os de código
(C#, C, assembly, microprograma da VU1, Lua, Python, shell, Makefiles, Kotlin do app Android), e deixa de fora:
  - o _arquivado/ e o docs/historico/ (não são fonte de verdade);
  - as texturas, os modelos e os sons (não são código);
  - os arquivos gerados grandes (mais de 300 KB: os dados dos objetos, dos vídeos e das fontes em C), que aparecem
    só pelo nome e o tamanho;
  - no projects_ps2/MeuJogoPS2, os arquivos iguais aos da engine (engines/ps2/modelo3d), que já estão no módulo dela.

Uso: python tools/scripts/exportar_codigo_fonte.py [saida.txt]
"""
from __future__ import annotations

import subprocess
import sys
from datetime import datetime
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[2]
LIMITE = 300 * 1024
EXT = {".cs", ".axaml", ".csproj", ".props", ".sln", ".c", ".h", ".cpp", ".s", ".S", ".inc", ".ld", ".vsm", ".lua", ".py", ".sh", ".ps1", ".cmd", ".kt", ".kts"}
NOMES = {"Makefile"}

MODULOS = [
    ("MÓDULO 1: STUDIO E CLI (C# / .NET, interface Avalonia)",
     "O programa do PC: a janela do Studio (abas do PS1 e do PS2), o ps1cli (build, ISO, importação, console) e o núcleo "
     "que converte modelos, texturas, sons, vídeos e gera o código C dos jogos.",
     ("src/", "Ps1EngineStudio.sln", "Directory.Build.props")),
    ("MÓDULO 2: ENGINE DO PS1 (PSn00bSDK)",
     "O runtime dos jogos de PS1 (GPU, GTE, SPU, CD, controle, cartão) e o SDK que vai junto.",
     ("runtime/", "sdk/")),
    ("MÓDULO 3: ENGINE DO PS2 (ps2sdk: EE, VU1, GS, SPU2, IPU)",
     "O modelo 3D da engine de PS2: o desenho pela VU1 (vu1.vsm), o recorte do EE, a luz, o skin, as partículas, a água, "
     "os efeitos do GS, o anel de texturas, o Doutor, a tela de crash, o Lua, o som, o vídeo e a orwf (RenderWare).",
     ("engines/",)),
    ("MÓDULO 4: PROJETOS DE EXEMPLO",
     "Os jogos de exemplo do PS1 (projects/) e o do PS2 (projects_ps2/: só o que difere da engine).",
     ("projects/", "projects_ps2/")),
    ("MÓDULO 5: FERRAMENTAS E VERIFICAÇÃO",
     "As ferramentas (Python, shell, Lua), o app Android de captura (Kotlin, tools/ps2_captura_android) e o gate (tools/verify/verify.py) que prova cada função.",
     ("tools/", "Makefile", "ps1cli.cmd")),
    ("MÓDULO 6: TESTES (xUnit)",
     "Os testes do C#: o do PS1 e o do PS2 separados (tests/Ps2Engine.Tests).",
     ("tests/",)),
]


def arquivos() -> list[str]:
    def git(*a: str) -> list[str]:
        r = subprocess.run(["git", *a], cwd=RAIZ, capture_output=True, text=True, encoding="utf-8", check=True)
        return [l for l in r.stdout.splitlines() if l]

    todos = set(git("ls-files")) | set(git("ls-files", "--others", "--exclude-standard"))
    saida = []
    for f in sorted(todos):
        p = Path(f)
        if f.startswith(("_arquivado/", "docs/historico/")) or not (RAIZ / f).is_file():
            continue
        if p.suffix in EXT or p.name in NOMES:
            saida.append(f)
    return saida


def igual_a_engine(f: str) -> bool:
    """O arquivo de um projeto é a cópia sem mudança do mesmo arquivo da engine de referência."""
    partes = f.split("/")
    if len(partes) < 3 or partes[0] not in ("projects", "projects_ps2"):
        return False
    rel = "/".join(partes[2:])
    refs = ["runtime"] if partes[0] == "projects" else ["engines/ps2/modelo3d", "engines/ps2/modelo2d"]
    dados = None
    for r in refs:
        par = RAIZ / r / rel
        if par.is_file():
            if dados is None:
                dados = (RAIZ / f).read_bytes()
            if par.read_bytes() == dados:
                return True
    return False


def modulo_de(f: str) -> int:
    for i, (_, _, pref) in enumerate(MODULOS):
        if any(f == x or f.startswith(x) for x in pref):
            return i
    return -1


def main() -> int:
    destino = Path(sys.argv[1]) if len(sys.argv) > 1 else RAIZ / "codigo_fonte_completo_engine.txt"
    por_mod: list[list[str]] = [[] for _ in MODULOS]
    for f in arquivos():
        m = modulo_de(f)
        if m < 0:
            continue
        # os projetos: só o que difere da engine de referência (o runtime/ no PS1; o modelo3d ou o modelo2d no PS2), e
        # nunca as cópias guardadas pelo atualizar-engine (engine_anterior/)
        if "/engine_anterior/" in f:
            continue
        if igual_a_engine(f):
            continue
        por_mod[m].append(f)
    total = sum(len(x) for x in por_mod)
    linhas = []
    sep = "=" * 80
    linhas += [sep, "CÓDIGO-FONTE COMPLETO DO PROJETO - ENGINE DE PS1 E PS2 E O STUDIO", sep,
               f"Data de Geração: {datetime.now():%Y-%m-%d %H:%M:%S}",
               "Gerado por: tools/scripts/exportar_codigo_fonte.py (a partir do git: o código real, sem o _arquivado/)",
               "PC: Studio e ps1cli em C# (.NET, Avalonia)",
               "PS1: PSn00bSDK (MIPS R3000A, GTE, GPU, SPU)",
               "PS2: ps2sdk (Emotion Engine R5900, VU1, GS, SPU2, IPU); a orwf (MIT) para os formatos RenderWare",
               "Prova de cada função: python tools/verify/verify.py (os gates em GATES.md)",
               f"Módulos: {len(MODULOS)}", f"Arquivos: {total}", sep, ""]
    linhas += [sep, "ÍNDICE", sep]
    for (nome, desc, _), fs in zip(MODULOS, por_mod):
        linhas += ["", "-" * 80, nome, desc, f"{len(fs)} arquivo(s)", "-" * 80]
        for f in fs:
            tam = (RAIZ / f).stat().st_size
            linhas.append(f"  {f}" + (f"  (omitido: gerado, {tam // 1024} KB)" if tam > LIMITE else ""))
    linhas.append("")
    for (nome, _, _), fs in zip(MODULOS, por_mod):
        linhas += ["", "#" * 80, nome, "#" * 80, ""]
        for f in fs:
            tam = (RAIZ / f).stat().st_size
            linhas += [sep, f"ARQUIVO: [{f}]", f"TAMANHO: {tam} bytes", sep]
            if tam > LIMITE:
                linhas += [f"(omitido: arquivo gerado de {tam // 1024} KB, com dados e não lógica)", ""]
                continue
            texto = (RAIZ / f).read_bytes().decode("utf-8", errors="replace").replace("\r\n", "\n")
            linhas += [texto.rstrip("\n"), ""]
    destino.write_text("\n".join(linhas) + "\n", encoding="utf-8")
    print(f"{destino}: {total} arquivos em {len(MODULOS)} módulos, {destino.stat().st_size // 1024} KB")
    for (nome, _, _), fs in zip(MODULOS, por_mod):
        print(f"  {len(fs):4d}  {nome}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
