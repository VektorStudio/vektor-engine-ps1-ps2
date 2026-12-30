"""PR3 da fila (12/11/2026): o texto entre aspas que fica aberto no fim da linha, no C dos jogos e das engines.

Em 12/11 o "\\n" de um printf virou uma quebra de linha de verdade três vezes (o código passava por um script Python), e
só o compilador do gate do emulador achava, minutos depois. Esta checagem lê o C como o compilador lê (os comentários
/* */ e //, os caracteres entre aspas simples, a barra de escape) e acusa a linha em que um texto "..." abre e não fecha.
Roda no gate docs (segundos), antes de qualquer emulador.
"""
from __future__ import annotations

import subprocess
from pathlib import Path

PASTAS = ("projects", "engines")


def abertos(texto: str) -> list[int]:
    """As linhas (contando de 1) em que um texto entre aspas duplas abre e a linha acaba sem fechar (nem continuar com
    a barra no fim)."""
    ruins: list[int] = []
    em_bloco = False
    continua = False  # a linha anterior acabou dentro de um texto, com a barra (o texto segue nesta)
    for n, linha in enumerate(texto.splitlines(), 1):
        i, tam = 0, len(linha)
        em_texto = continua
        continua = False
        while i < tam:
            c = linha[i]
            if em_bloco:
                if linha.startswith("*/", i):
                    em_bloco = False
                    i += 2
                    continue
                i += 1
                continue
            if em_texto:
                if c == "\\":
                    i += 2
                    continue
                if c == '"':
                    em_texto = False
                i += 1
                continue
            if linha.startswith("//", i):
                break
            if linha.startswith("/*", i):
                em_bloco = True
                i += 2
                continue
            if c == "'":
                # o caractere: '"', '\'', '\\' (até a próxima aspa simples, com a barra)
                j = i + 1
                while j < tam and linha[j] != "'":
                    j += 2 if linha[j] == "\\" else 1
                i = j + 1
                continue
            if c == '"':
                em_texto = True
            i += 1
        if em_texto:
            if linha.endswith("\\"):
                continua = True
            else:
                ruins.append(n)
    return ruins


def conferir(raiz: Path) -> list[str]:
    """Os arquivos .c e .h do git (e os novos ainda fora dele) nas pastas dos jogos e das engines com texto aberto."""
    saida = subprocess.run(["git", "ls-files", "-z", "--cached", "--others", "--exclude-standard", "--", *PASTAS],
                           capture_output=True, cwd=raiz)
    problemas: list[str] = []
    for rel in saida.stdout.decode("utf-8", errors="replace").split("\x00"):
        # as cópias antigas da engine (engine_anterior: o backup da atualização, não compila) e o código de terceiros ficam fora
        if not rel.endswith((".c", ".h")) or "/terceiros/" in rel or "/referencias/" in rel or "/engine_anterior/" in rel:
            continue
        arq = raiz / rel
        try:
            texto = arq.read_text(encoding="utf-8", errors="replace")
        except OSError:
            continue
        for n in abertos(texto):
            problemas.append(f"{rel}:{n}: o texto entre aspas abre e não fecha nesta linha")
    return problemas
