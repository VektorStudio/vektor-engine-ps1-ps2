"""Leitor independente do TIM2 (.tm2), item 51b: confere o Ps2Tim2.cs do Studio sem usar o código dele.

Escrito só pelo formato publicado pelo OpenKh (a página "TM2" da wiki, Apache-2.0): cabeçalho de 16 bytes ("TIM2",
versão, formato, número de imagens), cada imagem com o cabeçalho de 0x30 bytes, a imagem e a paleta. Os 4 bits com o
1º pixel nos 4 bits de baixo; a paleta de 256 cores na ordem CSM1 (os blocos 8..15 e 16..23 de cada 32 trocados), a
menos que o bit 0x80 do tipo da paleta diga ordem linear; o alfa na escala do GS (até 0x80) vira 0..255.

Uso: python tools/ps2_gs/tim2.py arquivo.tm2   (mostra o cabeçalho de cada imagem)
"""
import struct
import sys


def _cor16(v):
    def e(c):
        return (c << 3) | (c >> 2)
    return (e(v & 31), e((v >> 5) & 31), e((v >> 10) & 31), 255 if v & 0x8000 else 0)


def _cores(dados, bits_cor, n):
    out = []
    for i in range(n):
        if bits_cor == 16:
            out.append(_cor16(struct.unpack_from("<H", dados, i * 2)[0]))
        elif bits_cor == 24:
            out.append((dados[i * 3], dados[i * 3 + 1], dados[i * 3 + 2], 255))
        else:
            out.append(tuple(dados[i * 4:i * 4 + 4]))
    return out


def _escala_alfa(cores):
    if all(c[3] <= 0x80 for c in cores):
        return [(r, g, b, 255 if a >= 0x80 else a * 2) for r, g, b, a in cores]
    return cores


def ler(dados):
    """Lista de dicionários: largura, altura, bits, pixels (lista de (r, g, b, a))."""
    if dados[:4] != b"TIM2":
        raise ValueError("não é TIM2")
    _ver, formato, n = struct.unpack_from("<BBH", dados, 4)
    pos = 16 if formato == 0 else 128
    imagens = []
    for _ in range(n):
        total, tam_pal, tam_img, tam_cab, ncores, _fmt, mip, tipo_pal, tipo_img, w, h = \
            struct.unpack_from("<IIIHHBBBBHH", dados, pos)
        if mip > 1:
            raise ValueError("mipmaps")
        bits = {1: 16, 2: 24, 3: 32, 4: 4, 5: 8}[tipo_img]
        if bits == 24 and tam_img == w * h * 4:
            bits = 32
        linha = (w * bits + 7) // 8
        img = dados[pos + tam_cab:pos + tam_cab + tam_img]
        px = []
        if bits <= 8:
            bits_cor = {1: 16, 2: 24, 3: 32}[tipo_pal & 0x3F]
            ncores = ncores or (1 << bits)
            tam_pal = max(tam_pal, ncores * bits_cor // 8)
            cru = _cores(dados[pos + tam_cab + tam_img:pos + tam_cab + tam_img + tam_pal], bits_cor, ncores)
            if ncores == 256 and not tipo_pal & 0x80:
                pal = [None] * 256
                for i in range(256):
                    blo = i & 0x18
                    j = i + 8 if blo == 8 else i - 8 if blo == 16 else i
                    pal[i] = cru[j]
            else:
                pal = cru
            if bits_cor == 32:
                pal = _escala_alfa(pal)
            for y in range(h):
                for x in range(w):
                    if bits == 8:
                        k = img[y * linha + x]
                    else:
                        k = (img[y * linha + x // 2] >> ((x & 1) * 4)) & 15
                    px.append(pal[k])
        else:
            for y in range(h):
                for x in range(w):
                    o = y * linha + x * bits // 8
                    if bits == 16:
                        px.append(_cor16(struct.unpack_from("<H", img, o)[0]))
                    elif bits == 24:
                        px.append((img[o], img[o + 1], img[o + 2], 255))
                    else:
                        px.append(tuple(img[o:o + 4]))
            if bits == 32:
                px = _escala_alfa(px)
        imagens.append({"largura": w, "altura": h, "bits": bits, "pixels": px})
        partes = tam_cab + tam_img + (tam_pal if bits <= 8 else 0)
        pos += total if partes <= total and pos + total <= len(dados) else partes
    return imagens


def rgba(imagem):
    """Os pixels em bytes RGBA; o transparente (alfa 0) como 0,0,0,0."""
    out = bytearray()
    for r, g, b, a in imagem["pixels"]:
        out += bytes(4) if a == 0 else bytes((r, g, b, a))
    return bytes(out)


if __name__ == "__main__":
    for im in ler(open(sys.argv[1], "rb").read()):
        print(f"{im['largura']}x{im['altura']} {im['bits']} bits")
