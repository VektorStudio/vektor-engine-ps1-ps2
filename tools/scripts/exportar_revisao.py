#!/usr/bin/env python3
"""O pacote de revisão para uma IA de fora (17/11/2026, pedido do usuário): o código atual do git, separado por área,
em arquivos de texto de até ~4 MB, mais as regras do projeto e o prompt de SOMENTE LEITURA. A IA de fora só lê e devolve
um relatório; quem confere e corrige é o Claude Code (a regra 18 do CLAUDE.md).

    python tools/scripts/exportar_revisao.py [pasta] [--limite-mb 1]      (padrão: revisao_ia/ e 4 MB, fora do git)

Áreas: a engine do PS1 (com o SDK), a engine do PS2, a bancada do PS1, a bancada do PS2, o Studio por dentro (C#), a
estética do Studio (as telas .axaml, os temas e o código das telas), o Core (C#) e as ferramentas e os gates. Ficam de
fora os dados gerados (*_ia.c, *_data.c, as tabelas grandes), o código de terceiros e o _arquivado/.
"""
from __future__ import annotations

import subprocess
import sys
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[2]
LIMITE = 4 * 1024 * 1024
LOTE = 1500  # as linhas de código por resposta da IA de fora (17/11: um arquivo por resposta dava ~1.260 "continue")
FORA = ("_arquivado/", "docs/historico/", "/terceiros/", "/libmpeg/", "/referencias/", "tools/ps2/", "tools/ia/",
        "/bin/", "/obj/", "orwf_", "lz4.c", "lz4.h")
GERADOS = ("_ia.c", "_ia.h", "_data.c", "_data.h", "fonte_ps2.c", "crash_fonte.c", "psxgpu_font_data.c")
AREAS = [
    ("1_engine_ps1", ["engines/ps1/", "sdk/src/", "sdk/include/"], (".c", ".h", ".s", ".ld", "Makefile")),
    ("2_engine_ps2", ["engines/ps2/modelo3d/src/", "engines/ps2/modelo3d/teste/", "engines/ps2/modelo2d/src/",
                      "engines/ps2/modelo3d/Makefile"], (".c", ".h", ".cpp", ".vsm", ".lua", "Makefile")),
    ("3_bancada_ps1", ["projects/MeuJogoPS1/bancada/", "projects/MeuJogoPS1/src/bancada_"], (".c", ".h", "Makefile")),
    ("4_bancada_ps2", ["engines/ps2/bancada/"], (".c", ".h", ".lua", "Makefile")),
    # a estética: todas as telas (.axaml) do Studio, o código delas (.axaml.cs) e os temas
    ("5_studio_estetica", ["src/Ps1Engine.Studio/"], (".axaml", ".axaml.cs", ".xaml")),
    # o resto do Studio: os ViewModels, o MainWindow.*.cs do PS1, os controles, o viewport
    ("6_studio_por_dentro", ["src/Ps1Engine.Studio/"], (".cs",)),
    ("7_core", ["src/Ps1Engine.Core/"], (".cs",)),
    ("8_ferramentas_e_gates", ["tools/verify/", "tools/scripts/", "src/Ps1Engine.Cli/"], (".py", ".cs")),
]
REGRAS = ["CLAUDE.md", "docs/ps1/REGRAS_DO_PS1.md", "docs/ps2/REGRAS_DO_PS2.md", "GATES.md", "ARQUITETURA_DO_PROJETO.md"]


def arquivos_git() -> list[str]:
    r = subprocess.run(["git", "ls-files"], cwd=RAIZ, capture_output=True, text=True, encoding="utf-8")
    return [l for l in r.stdout.splitlines() if l]


def main() -> int:
    for f in (sys.stdout, sys.stderr):
        try:
            f.reconfigure(encoding="utf-8")
        except (AttributeError, ValueError):
            pass
    args = sys.argv[1:]
    global LIMITE
    if "--limite-mb" in args:  # (17/11) pedaços menores: a IA de fora lê cada um com mais atenção
        i = args.index("--limite-mb")
        LIMITE = int(float(args[i + 1]) * 1024 * 1024)
        del args[i:i + 2]
    pasta = Path(args[0]) if args else RAIZ / "revisao_ia"
    pasta.mkdir(parents=True, exist_ok=True)
    for velho in pasta.glob("*.txt"):
        velho.unlink()
    todos = arquivos_git()
    commit = subprocess.run(["git", "log", "-1", "--format=%h %ad", "--date=format:%d/%m/%Y %H:%M"], cwd=RAIZ,
                            capture_output=True, text=True, encoding="utf-8").stdout.strip()
    resumo = []
    for nome, prefixos, exts in AREAS:
        sel = [f for f in todos if any(f.startswith(p) for p in prefixos) and f.endswith(exts)
               and not any(x in f for x in FORA) and not f.endswith(GERADOS)]
        if nome == "5_studio_estetica":  # os temas (C#) também são estética
            sel += [f for f in todos if f.startswith("src/Ps1Engine.Studio/Temas/") and f.endswith(".cs") and f not in sel]
        if nome == "6_studio_por_dentro":  # sem o que já foi na estética
            sel = [f for f in sel if not f.endswith(".axaml.cs") and not f.startswith("src/Ps1Engine.Studio/Temas/")]
        partes, atual, tam = [], [], 0
        for f in sorted(sel):
            try:
                txt = (RAIZ / f).read_text(encoding="utf-8", errors="replace")
            except OSError:
                continue
            bloco = f"\n{'=' * 100}\n=== ARQUIVO: {f}\n{'=' * 100}\n{txt}"
            if tam + len(bloco.encode("utf-8")) > LIMITE and atual:
                partes.append(atual)
                atual, tam = [], 0
            atual.append(bloco)
            tam += len(bloco.encode("utf-8"))
        if atual:
            partes.append(atual)
        for k, p in enumerate(partes, 1):
            sufixo = f"_parte{k}de{len(partes)}" if len(partes) > 1 else ""
            # (17/11) o índice no topo: cada arquivo da parte, as linhas dele e a linha do pacote onde começa. A IA de
            # fora lia só o começo do pacote; com o índice ela sabe o que tem de ler e marca a cobertura arquivo por arquivo
            nomes = [b.split("=== ARQUIVO: ", 1)[1].split("\n", 1)[0] for b in p]
            linhas_de = [b.count("\n") for b in p]  # as linhas que o bloco ocupa no pacote (com as 4 do separador)
            codigo_de = [len(b.split("\n", 4)[4].splitlines()) for b in p]  # só as do código
            cab0 = [f"PACOTE DE REVISÃO (somente leitura) — área {nome}{sufixo}", f"Do git, commit {commit}",
                    f"ESTA PARTE TEM {len(p)} ARQUIVOS. LEIA TODOS, DO PRIMEIRO AO ÚLTIMO, PELA ORDEM DO ÍNDICE.", "",
                    "ÍNDICE (lote | nº | arquivo | linhas de código | a linha do pacote com o '=== ARQUIVO'; o código começa 2 linhas depois):",
                    f"(17/11) UMA RESPOSTA POR LOTE: cada lote tem até {LOTE} linhas (arquivos inteiros; o arquivo maior que isso vira um lote só dele, em pedaços de {LOTE} linhas, um pedaço por resposta)."]
            inicio = len(cab0) + len(p) + 3  # a linha (1-based) onde começa o 1º bloco (a linha em branco), depois do índice
            idx = []
            lote, soma = 1, 0
            for i, (n, nl, nc) in enumerate(zip(nomes, linhas_de, codigo_de), 1):
                if soma and soma + nc > LOTE:  # (17/11) os arquivos juntados em lotes de até LOTE linhas
                    lote, soma = lote + 1, 0
                idx.append(f"L{lote:02d} | {i:3d} | {n} | {nc} | {inicio + 2}")
                soma += nc
                if soma >= LOTE:
                    lote, soma = lote + 1, 0
                inicio += nl
            cab = "\n".join(cab0 + idx + ["", "FIM DO ÍNDICE"]) + "\n"
            (pasta / f"{nome}{sufixo}.txt").write_text(cab + "".join(p), encoding="utf-8")
        resumo.append(f"{nome}: {len(sel)} arquivos em {len(partes)} parte(s)")
    regras = [f"\n{'=' * 100}\n=== ARQUIVO: {f}\n{'=' * 100}\n" + (RAIZ / f).read_text(encoding="utf-8", errors="replace")
              for f in REGRAS if (RAIZ / f).exists()]
    (pasta / "0_regras_do_projeto.txt").write_text(f"AS REGRAS DO PROJETO (commit {commit})\n" + "".join(regras), encoding="utf-8")
    prompt = RAIZ / "docs" / "revisao" / "PROMPT_REVISAO_SOMENTE_LEITURA.md"
    if prompt.exists():  # o prompt de somente leitura vai junto (a primeira mensagem da conversa)
        texto = prompt.read_text(encoding="utf-8")
        (pasta / "PROMPT_SOMENTE_LEITURA.md").write_text(texto, encoding="utf-8")
        if "Você é um revisor sênior" in texto:  # só o texto para colar nas instruções do ChatGPT
            (pasta / "PROMPT_PARA_COLAR.txt").write_text(texto[texto.index("Você é um revisor sênior"):], encoding="utf-8")
    print(f"pacote em {pasta} (commit {commit})")
    for l in resumo:
        print("  " + l)
    return 0


if __name__ == "__main__":
    sys.exit(main())
