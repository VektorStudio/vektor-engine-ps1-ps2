/*
 * Texto na tela do PS2: uma fonte bitmap (o atlas que o Studio gera de um TTF/OTF livre, em src/fonte_ps2.c) na VRAM, em
 * 8 bits com paleta; cada letra é um retângulo com textura (sprite do GS), o fundo da letra é descartado pelo teste de
 * alfa e o texto fica por cima do 3D. A cor do texto multiplica a da fonte (128 = a cor do atlas, branco).
 */
#ifndef PS2_TEXTO_H
#define PS2_TEXTO_H

#include <packet.h>

typedef struct {
    int code;                 /* o caractere (Unicode: ASCII e os acentos do português) */
    short u, v, w, h;         /* onde a letra está no atlas */
    short xoff, yoff, avanco; /* deslocamento a partir da linha de base e quanto a caneta anda */
} Ps2Letra;

extern const int g_FonteLargura, g_FonteAltura; /* do atlas (potências de 2) */
extern const int g_FonteAscent, g_FonteLinha;    /* da linha de base ao topo, e a altura de uma linha */
extern const unsigned char g_FonteTex[];         /* índices de 8 bits; 0 = transparente, 15 = a cor cheia */
extern const unsigned int g_FonteClut[256];      /* paleta na ordem CSM1; alfa 0 no índice 0 */
extern const Ps2Letra g_FonteLetras[];           /* em ordem de código */
extern const int g_FonteLetrasCount;
extern const char g_TextoTeste[];                /* o texto do TEXTOTEST */
extern const int g_TextoTestePixels;             /* pixels de cor cheia (índice 15) que ele acende */

#define TEXTO_MAX_LETRAS 512 /* por quadro */
#define TEXTO_QWORDS(n) ((n) * 4 + 16)

/* Manda o atlas e a paleta da fonte para a VRAM (depois das texturas); a tela tem largura x altura (o centro dela é o
 * ponto 2048,2048 do GS). 1 = pronto; bytes = VRAM usada. */
int Texto_Iniciar(int largura_tela, int altura_tela, int *bytes);
/* Largura em pixels de uma linha de texto (UTF-8). */
int Texto_Largura(const char *s);
/* Acrescenta ao pacote o texto (UTF-8, pode ter \n) com o canto de cima à esquerda em (x, y) da tela, na cor r,g,b
 * (128 = a cor do atlas; 255 = o dobro). Devolve o ponteiro novo do pacote. */
qword_t *Texto_Desenhar(qword_t *q, int x, int y, const char *s, int r, int g, int b);
/* Desenho seguro para 480i/CRT: snap de Y em scanline par + sombra leve para eliminar flicker em TVs de tubo. */
qword_t *Texto_DesenharCrt(qword_t *q, int x, int y, const char *s, int r, int g, int b);

#endif
