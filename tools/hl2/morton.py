"""A ordem de Morton (o "swizzle") das texturas da GPU do Xbox (NV2A).

Medido em 20/11/2026: as páginas de lightmap dos mapas (o lump 51) vêm nessa ordem; as texturas .xtf do disco vêm em
ordem linear (todos os formatos, DXT, P8 e BGRA). Os bits de x e de y são intercalados (x no bit 0) até o lado menor;
o que sobra do lado maior vai acima.
"""
from __future__ import annotations


def indice(x: int, y: int, largura: int, altura: int) -> int:
    menor = min(largura, altura)
    o = 0
    k = 0
    while (1 << k) < menor:
        o |= ((x >> k) & 1) << (2 * k) | ((y >> k) & 1) << (2 * k + 1)
        k += 1
    if largura > altura:
        o |= (x >> k) << (2 * k)
    elif altura > largura:
        o |= (y >> k) << (2 * k)
    return o


def desfazer(dados: bytes, largura: int, altura: int, bytes_por_pixel: int = 1) -> bytes:
    """Devolve os pixels em ordem linear (linha por linha) a partir da ordem de Morton."""
    bpp = bytes_por_pixel
    if len(dados) < largura * altura * bpp:
        raise ValueError("dados curtos para o tamanho pedido")
    saida = bytearray(largura * altura * bpp)
    for y in range(altura):
        for x in range(largura):
            s = indice(x, y, largura, altura) * bpp
            d = (y * largura + x) * bpp
            saida[d:d + bpp] = dados[s:s + bpp]
    return bytes(saida)


def fazer(dados: bytes, largura: int, altura: int, bytes_por_pixel: int = 1) -> bytes:
    """O caminho de volta (linear para Morton); serve aos testes."""
    bpp = bytes_por_pixel
    saida = bytearray(largura * altura * bpp)
    for y in range(altura):
        for x in range(largura):
            d = indice(x, y, largura, altura) * bpp
            s = (y * largura + x) * bpp
            saida[d:d + bpp] = dados[s:s + bpp]
    return bytes(saida)
