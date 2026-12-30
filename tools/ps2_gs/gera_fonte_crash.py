"""Gera engines/ps2/modelo3d/src/crash_fonte.c: a fonte de 1 bit (8x8, ASCII 32..126) da tela de crash do PS2.

As letras vêm da Press Start 2P (tools/fonts/pressstart2p, licença SIL OFL 1.1), que é desenhada numa grade de 8x8
pixels: no tamanho 8 cada letra cai exata nos 64 pixels. Cada letra vira 8 bytes (uma linha por byte, o bit 7 é o pixel
da esquerda). Uso: python tools/ps2_gs/gera_fonte_crash.py  (precisa do Pillow).
"""
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

RAIZ = Path(__file__).resolve().parents[2]
FONTE = RAIZ / "tools" / "fonts" / "pressstart2p" / "PressStart2P-Regular.ttf"
SAIDA = RAIZ / "engines" / "ps2" / "modelo3d" / "src" / "crash_fonte.c"


def letra(f: ImageFont.FreeTypeFont, c: str) -> list[int]:
    img = Image.new("L", (8, 8), 0)
    ImageDraw.Draw(img).text((0, 0), c, font=f, fill=255)
    linhas = []
    for y in range(8):
        b = 0
        for x in range(8):
            if img.getpixel((x, y)) >= 128:
                b |= 0x80 >> x
        linhas.append(b)
    return linhas


def main() -> None:
    f = ImageFont.truetype(str(FONTE), 8)
    corpo = []
    for cod in range(32, 127):
        ls = letra(f, chr(cod))
        rot = chr(cod) if chr(cod) not in "\\*/" else " "
        corpo.append("    { " + ", ".join(f"0x{b:02X}" for b in ls) + f" }}, /* '{rot}' */")
    texto = (
        "/* AUTO-GERADO por tools/ps2_gs/gera_fonte_crash.py: a fonte de 1 bit (8x8, ASCII 32..126) da tela de crash. As letras\n"
        " * vêm da Press Start 2P (Copyright 2012 The Press Start 2P Project Authors, SIL Open Font License 1.1; o texto da\n"
        " * licença em tools/fonts/pressstart2p/OFL.txt). Uma linha por byte, o bit 7 é o pixel da esquerda. Não edite. */\n"
        "const unsigned char g_CrashFonte[95][8] = {\n" + "\n".join(corpo) + "\n};\n"
    )
    SAIDA.write_text(texto, encoding="utf-8", newline="\n")
    print(f"{SAIDA} ({95} letras)")


if __name__ == "__main__":
    main()
