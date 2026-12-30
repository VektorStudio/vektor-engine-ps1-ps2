/*
 * A fonte da bancada do PS1 (BC15, 13/11/2026): a PT Sans Bold 11 (SIL OFL 1.1), um atlas de 256 x 64 em 4 bits (os dados
 * em fonte_bancada_ps1.c, gerados por tools/bancada/fonte_ps1.py). O atlas vai para a VRAM em x = 960 (a faixa das fontes,
 * que a sonda da VRAM não testa: ela cobre x de 320 a 959).
 */
#ifndef FONTE_BANCADA_PS1_H
#define FONTE_BANCADA_PS1_H

typedef struct {
    short codigo;          /* o caractere (Unicode: ASCII e os acentos do português) */
    short u, v, w, h;      /* onde a letra está no atlas */
    short xoff, yoff, avanco; /* o deslocamento a partir da linha de base e quanto a caneta anda */
} BLetra;

extern const int g_BFonteLargura, g_BFonteAltura;
extern const int g_BFonteAscent, g_BFonteLinha;
extern const unsigned char g_BFonteTex[];
extern const BLetra g_BFonteLetras[]; /* em ordem de código */
extern const int g_BFonteLetrasN;

#endif
