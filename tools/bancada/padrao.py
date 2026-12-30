"""O disco de teste da bancada (P81, a parte que a bancada do PS1 já usa): o PADRAO.BIN.

Cada setor de 2048 bytes: "PADR", o índice do setor dentro do arquivo (32 bits, little-endian), 2036 bytes
pseudoaleatórios (xorshift32 semeado pelo índice) e o CRC32 (o do zlib) dos 2044 primeiros bytes. A bancada lê setores
espalhados do arquivo e confere os três: um setor trocado (índice errado) ou com dado errado (CRC) é "dado errado" de
verdade, coisa que um disco qualquer não permite afirmar.

    python tools/bancada/padrao.py --setores 20000 --saida PADRAO.BIN
"""
from __future__ import annotations

import argparse
import struct
import zlib
from pathlib import Path


def setor(indice: int) -> bytes:
    x = (indice * 2654435761 + 0x9E3779B9) & 0xFFFFFFFF or 1
    dados = bytearray()
    for _ in range(2036 // 4):
        x ^= (x << 13) & 0xFFFFFFFF
        x ^= x >> 17
        x ^= (x << 5) & 0xFFFFFFFF
        dados += struct.pack("<I", x)
    corpo = b"PADR" + struct.pack("<I", indice) + bytes(dados)
    assert len(corpo) == 2044
    return corpo + struct.pack("<I", zlib.crc32(corpo) & 0xFFFFFFFF)


def gerar(setores: int, saida: Path) -> None:
    with open(saida, "wb") as f:
        for i in range(setores):
            f.write(setor(i))


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--setores", type=int, default=20000)
    ap.add_argument("--saida", type=Path, required=True)
    a = ap.parse_args()
    gerar(a.setores, a.saida)
    print(f"{a.saida}: {a.setores} setores ({a.setores * 2048 // 1024} KB)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
