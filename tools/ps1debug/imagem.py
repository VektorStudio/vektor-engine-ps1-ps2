"""Os pixels de 16 bits da VRAM (1-5-5-5: o bit 15 é a máscara, depois azul, verde e vermelho) num PNG, só com a
biblioteca padrão do Python."""
from __future__ import annotations

import struct
import zlib


def rgb(p: int) -> tuple[int, int, int]:
    r, g, b = p & 31, (p >> 5) & 31, (p >> 10) & 31
    return (r << 3) | (r >> 2), (g << 3) | (g >> 2), (b << 3) | (b >> 2)


def png(pixels: list[int], w: int, h: int, escala: int = 1) -> bytes:
    linhas = bytearray()
    for y in range(h):
        linha = bytearray()
        for x in range(w):
            linha += bytes(rgb(pixels[y * w + x])) * escala
        for _ in range(escala):
            linhas += b"\0" + linha

    def bloco(tipo: bytes, dados: bytes) -> bytes:
        return struct.pack(">I", len(dados)) + tipo + dados + struct.pack(">I", zlib.crc32(tipo + dados) & 0xFFFFFFFF)

    cab = struct.pack(">IIBBBBB", w * escala, h * escala, 8, 2, 0, 0, 0)
    return b"\x89PNG\r\n\x1a\n" + bloco(b"IHDR", cab) + bloco(b"IDAT", zlib.compress(bytes(linhas), 9)) + bloco(b"IEND", b"")


def resumo(pixels: list[int]) -> dict:
    """Quantas cores, quantos pixels pretos e com o bit de máscara: para saber se a área tem algo desenhado."""
    cores = len(set(p & 0x7FFF for p in pixels))
    pretos = sum(1 for p in pixels if p & 0x7FFF == 0)
    mascara = sum(1 for p in pixels if p & 0x8000)
    return {"pixels": len(pixels), "cores_distintas": cores, "pretos": pretos, "com_bit_de_mascara": mascara}
