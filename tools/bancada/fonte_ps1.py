"""A fonte da bancada do PS1 (BC15, 13/11/2026): converte o atlas que o Ps2Projeto.GerarFonte do Studio gera (PT Sans Bold
11, OFL, 8 bits por pixel com os índices 0 e 15) para o formato de textura de 4 bits do PS1 e grava
projects/MeuJogoPS1/bancada/fonte_bancada_ps1.c (só dados; os tipos ficam em fonte_bancada_ps1.h, escrito à mão).

No PS1 a textura de 4 bits guarda 2 pixels por byte, o da esquerda no nibble de baixo (psx-spx, "GPU Texture"). O atlas
de 256 x 64 pixels ocupa 64 x 64 na VRAM (em x = 960: a faixa das fontes, fora da VRAM que a sonda testa).

Uso: python tools/bancada/fonte_ps1.py <fonte_ps2.c gerado em tamanho 11>
"""
from __future__ import annotations

import re
import sys
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[2]
SAIDA = RAIZ / "projects" / "MeuJogoPS1" / "bancada" / "fonte_bancada_ps1.c"


def main(argv: list[str]) -> int:
    if len(argv) != 1:
        print(__doc__)
        return 2
    t = Path(argv[0]).read_text(encoding="utf-8")
    larg, alt = map(int, re.search(r"g_FonteLargura = (\d+), g_FonteAltura = (\d+)", t).groups())
    asc, linha = map(int, re.search(r"g_FonteAscent = (-?\d+), g_FonteLinha = (\d+)", t).groups())
    tex = [int(v) for v in re.search(r"g_FonteTex\[\][^=]*= \{([^}]*)\}", t).group(1).split(",") if v.strip()]
    if len(tex) != larg * alt:
        print(f"o atlas tem {len(tex)} pixels, esperava {larg * alt}")
        return 1
    letras = re.findall(r"\{ (\d+), (-?\d+), (-?\d+), (-?\d+), (-?\d+), (-?\d+), (-?\d+), (-?\d+) \}", t.split("g_FonteLetras[]", 1)[1])
    # 4 bits: 2 pixels por byte, o da esquerda no nibble de baixo; o índice 15 (a cor cheia) e o 0 (transparente)
    b = bytearray()
    for y in range(alt):
        for x in range(0, larg, 2):
            a, c = tex[y * larg + x] & 15, tex[y * larg + x + 1] & 15
            b.append(a | (c << 4))
    L = ["/* AUTO-GERADO por tools/bancada/fonte_ps1.py a partir do atlas do Ps2Projeto.GerarFonte (PT Sans Bold 11, SIL OFL 1.1:",
         " * tools/fonts/ptsans/OFL.txt). Não edite: gere de novo. */",
         '#include "fonte_bancada_ps1.h"', "",
         f"const int g_BFonteLargura = {larg}, g_BFonteAltura = {alt};",
         f"const int g_BFonteAscent = {asc}, g_BFonteLinha = {linha};",
         "/* 4 bits por pixel (2 por byte, o da esquerda embaixo), linha a linha */",
         "const unsigned char g_BFonteTex[] __attribute__((aligned(4))) = {"]
    for i in range(0, len(b), 32):
        L.append("    " + ",".join(str(v) for v in b[i:i + 32]) + ",")
    L.append("};")
    L.append("const BLetra g_BFonteLetras[] = {")
    for l in letras:
        L.append("    { " + ", ".join(l) + " },")
    L.append("};")
    L.append(f"const int g_BFonteLetrasN = {len(letras)};")
    SAIDA.write_text("\n".join(L) + "\n", encoding="utf-8", newline="\n")
    print(f"gerado {SAIDA.relative_to(RAIZ)}: {len(letras)} letras, atlas {larg} x {alt} em 4 bits ({len(b)} bytes)")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
