"""P22 (12/11/2026, a análise Reversa, B14): o fim das faixas de cache do EE na engine de PS2.

A ps2sdk trata o fim do InvalidDCache e do SyncDCache como o ÚLTIMO byte da faixa (o laço opDCache do kernel.S afeta as
linhas com início <= linha <= fim). Com "início + bytes", a linha de 64 bytes logo depois do buffer também entra; no
InvalidDCache, que descarta sem gravar, um dado sujo dessa linha (de outro dono) se perde. A engine usa uma convenção só:
as funções do cache.h (Cache_ParaDma e Cache_DoDma, com "+ bytes - 1"), ou a chamada direta com o fim terminando em "- 1".
Uma exceção de verdade leva o comentário /* CACHE-FIM: motivo */ na mesma linha.

O flush antes do DMA não é conferido: o dma_channel_send_normal e o send_chain da ps2sdk já fazem o SyncDCache do pacote
(ee/dma/src/dma.c; o antigo B7 da análise foi retirado). Roda no gate docs e no ps2 (segundos).
"""
from __future__ import annotations

import re
import subprocess
from pathlib import Path

PASTA = "engines/ps2"
CHAMADA = re.compile(r"\b(InvalidDCache|SyncDCache)\s*\(")


def _argumentos(texto: str, ini: int) -> tuple[list[str], int] | None:
    """Os argumentos da chamada que abre o parêntese em texto[ini - 1] (separados nas vírgulas de fora dos parênteses)
    e a posição depois do fecha; None se a chamada não fecha."""
    nivel, atual, args = 0, [], []
    i = ini
    while i < len(texto):
        c = texto[i]
        if c == "(":
            nivel += 1
        elif c == ")":
            if nivel == 0:
                args.append("".join(atual).strip())
                return args, i + 1
            nivel -= 1
        elif c == "," and nivel == 0:
            args.append("".join(atual).strip())
            atual = []
            i += 1
            continue
        atual.append(c)
        i += 1
    return None


def fins_errados(texto: str) -> list[tuple[int, str]]:
    """As chamadas do InvalidDCache e do SyncDCache cujo fim não termina em "- 1" (nem levam o CACHE-FIM): (linha, a
    chamada). As linhas de comentário (// e as que começam com * ou /*) e as definições de função não contam."""
    ruins: list[tuple[int, str]] = []
    for m in CHAMADA.finditer(texto):
        ini_linha = texto.rfind("\n", 0, m.start()) + 1
        fim_linha = texto.find("\n", m.start())
        linha = texto[ini_linha:fim_linha if fim_linha >= 0 else len(texto)]
        antes = linha[:m.start() - ini_linha].strip()
        if antes.startswith(("//", "*", "/*")) or "CACHE-FIM:" in linha:
            continue
        r = _argumentos(texto, m.end())
        if not r:
            continue
        args, _ = r
        if len(args) != 2:
            continue
        fim = re.sub(r"\s+", "", args[1])
        if fim.endswith("-1"):
            continue
        n = texto.count("\n", 0, m.start()) + 1
        ruins.append((n, f"{m.group(1)}({args[0]}, {args[1]})"))
    return ruins


def conferir(raiz: Path) -> list[str]:
    """Os .c e .h da engine de PS2 (os do git e os novos ainda fora dele), sem o código de terceiros."""
    saida = subprocess.run(["git", "ls-files", "-z", "--cached", "--others", "--exclude-standard", "--", PASTA],
                           capture_output=True, cwd=raiz)
    problemas: list[str] = []
    for rel in saida.stdout.decode("utf-8", errors="replace").split("\x00"):
        if not rel.endswith((".c", ".h")) or "/terceiros/" in rel or "/referencias/" in rel:
            continue
        try:
            texto = (raiz / rel).read_text(encoding="utf-8", errors="replace")
        except OSError:
            continue
        for n, chamada in fins_errados(texto):
            problemas.append(f"{rel}:{n}: {chamada}: o fim da faixa tem de ser o último byte (\"- 1\", ou o cache.h)")
    return problemas


if __name__ == "__main__":
    import sys
    probs = conferir(Path(__file__).resolve().parents[2])
    print("\n".join(probs) if probs else "dma_flush: 0 pendências")
    sys.exit(1 if probs else 0)
