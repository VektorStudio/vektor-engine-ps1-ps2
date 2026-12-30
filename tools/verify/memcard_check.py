"""Verificação independente de uma imagem de memory card do PS1 (.mcd/.mcr, 128 KB).

Segunda implementação do formato (a primeira é src/Ps1Engine.Core/Assets/Save/MemoryCardFormat.cs),
usada pela esteira para conferir o cartão que o DuckStation gravou depois do autoteste do jogo (DT-11).
Referência: nocash psx-spx, "Memory Card Data Format".

Uso: python memcard_check.py <cartao.mcd> [nome_do_arquivo_esperado]
"""
from __future__ import annotations

import sys
from pathlib import Path

CARD_SIZE = 128 * 1024
BLOCK = 8192
FRAME = 128


def _xor(data: bytes) -> int:
    x = 0
    for b in data:
        x ^= b
    return x


INVENTARIO = 512 + 44 + 20  # o bloco INVT do jogo (item 48c): depois do cabeçalho SC, do payload e das opções


def _inventario(name: str, data: bytes) -> list[str]:
    """O bloco "INVT" das quantidades, quando o save da engine tem um: a versão e o XOR das 18 palavras ^ 0x1A7E5."""
    if len(data) < INVENTARIO + 76 or int.from_bytes(data[512:516], "little") != 0x53415645:
        return []  # não é um save da engine
    b = data[INVENTARIO:INVENTARIO + 76]
    if int.from_bytes(b[0:4], "little") != 0x54564E49:
        return []  # save de antes do inventário
    x = 0
    for i in range(18):
        x ^= int.from_bytes(b[i * 4:i * 4 + 4], "little")
    problems = []
    if int.from_bytes(b[4:8], "little") != 1:
        problems.append(f"{name}: inventário com a versão {int.from_bytes(b[4:8], 'little')} (esperado 1)")
    if x ^ 0x1A7E5 != int.from_bytes(b[72:76], "little"):
        problems.append(f"{name}: checksum do inventário (INVT) incorreto")
    return problems


def check(card: bytes, expected_name: str | None = None) -> tuple[list[str], dict[str, bytes]]:
    """Devolve (problemas, arquivos {nome: dados})."""
    problems: list[str] = []
    files: dict[str, bytes] = {}
    if len(card) != CARD_SIZE:
        return [f"tamanho {len(card)} (esperado {CARD_SIZE})"], files
    if card[0:2] != b"MC":
        return ["quadro 0 sem a assinatura MC"], files
    for i in range(0, 36):
        f = card[i * FRAME:(i + 1) * FRAME]
        if _xor(f[:127]) != f[127]:
            problems.append(f"quadro {i}: checksum incorreto")
    for i in range(1, 16):
        d = card[i * FRAME:(i + 1) * FRAME]
        if d[0] != 0x51:
            continue
        size = int.from_bytes(d[4:8], "little")
        name = d[10:31].split(b"\0")[0].decode("ascii", "replace")
        if size <= 0 or size % BLOCK or size > 15 * BLOCK:
            problems.append(f"{name}: tamanho inválido {size}")
            continue
        data, blk = bytearray(), i
        for _ in range(size // BLOCK):
            if not 1 <= blk <= 15:
                problems.append(f"{name}: encadeamento quebrado")
                break
            data += card[blk * BLOCK:(blk + 1) * BLOCK]
            nxt = int.from_bytes(card[blk * FRAME + 8:blk * FRAME + 10], "little")
            blk = -1 if nxt == 0xFFFF else nxt + 1
        if data[0:2] != b"SC":
            problems.append(f"{name}: sem cabeçalho SC")
        elif not 0x11 <= data[2] <= 0x13:
            problems.append(f"{name}: tipo de ícone 0x{data[2]:02X} inválido")
        else:
            problems += _inventario(name, bytes(data))
        files[name] = bytes(data)
    if expected_name is not None and expected_name not in files:
        problems.append(f"arquivo {expected_name} não está no cartão (há: {', '.join(files) or 'nenhum'})")
    return problems, files


def main() -> int:
    if len(sys.argv) < 2:
        print(__doc__)
        return 2
    problems, files = check(Path(sys.argv[1]).read_bytes(), sys.argv[2] if len(sys.argv) > 2 else None)
    for name, data in files.items():
        print(f"arquivo {name}: {len(data)} bytes, tipo 0x{data[2]:02X}, {data[3]} bloco(s)")
    for p in problems:
        print("PROBLEMA:", p)
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
