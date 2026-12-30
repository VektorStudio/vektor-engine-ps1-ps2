/*
 * O anel de texturas na VRAM (item 17 da fila do documento mestre: o Módulo 4, 2.5, e o 8.1).
 * Quando as texturas dos objetos não cabem todas na VRAM, as que sobram ficam na RAM e sobem para um dos espaços do
 * anel logo antes do objeto ser desenhado, no mesmo quadro, pela cadeia da VIF1 (PATH2): um FLUSH (espera a VU1 acabar
 * o lote anterior e o GIF entregar o que ele mandou), a transferência pelo DIRECTHL (BITBLTBUF, TRXPOS, TRXREG,
 * TRXDIR e a imagem, que o PATH3 não interrompe) e o TEXFLUSH (o GS esquece o que guardou da textura antiga). Os
 * espaços vão em roda: o objeto n do quadro usa o espaço n % espaços; como tudo vai em ordem pela mesma cadeia, a
 * textura nova só cai no espaço depois que o objeto anterior dele foi desenhado.
 * Só no desenho pela VU1 (no "ee" e no ps2gl a textura que não coube fica de fora, como antes).
 * O MSKPATH3 do 8.1 não é usado: a engine não manda nada pelo PATH3 enquanto a VU1 desenha (o quadro inteiro, com o
 * texto e o vídeo, vai pela cadeia da VIF1); mascarar sem PATH3 em paralelo não muda nada.
 */
#ifndef PS2_ANEL_H
#define PS2_ANEL_H

#include <tamtypes.h>
#include <draw.h>

#define ANEL_MAX_ESPACOS 8

typedef struct {
    int espacos;                        /* 0 = sem anel */
    int lado_max;                       /* o maior lado de textura que cabe num espaço */
    int tex_end[ANEL_MAX_ESPACOS];      /* o endereço (palavras) da textura de cada espaço, numa página */
    int clut_end[ANEL_MAX_ESPACOS];     /* e o da paleta */
    int proximo;                        /* (antes do F5: o espaço do próximo objeto) */
    int subidas;                        /* quantas texturas subiram neste quadro */
    /* F5 (28/11/2026): o cache com LRU. Cada espaço lembra a textura que está nele (os ponteiros da imagem e da paleta
     * na RAM) e quando foi usado; a textura que já está num espaço não sobe de novo (nem no quadro seguinte), e a nova
     * cai no espaço vazio ou no usado há mais tempo. Seguro dentro do quadro porque tudo vai em ordem pela cadeia da VIF1
     * (o FLUSH antes de cada subida espera o objeto anterior). */
    const void *dono_tex[ANEL_MAX_ESPACOS], *dono_clut[ANEL_MAX_ESPACOS];
    unsigned int uso[ANEL_MAX_ESPACOS], relogio;
    int acertos;                        /* quantas vezes neste quadro a textura já estava no espaço */
} Anel;

/* uma textura que mora na RAM e sobe pelo anel */
typedef struct {
    const void *tex, *clut;
    int lado, bits, arrumada;
} AnelTex;

/* Reserva os espaços na VRAM (cada um para uma textura de 8 bits de até lado_max, numa página, e a paleta 16x16).
 * nome = como aparece no inspetor. 1 = coube. */
int Anel_Iniciar(Anel *a, int espacos, int lado_max, const char *nome);
/* Prepara uma textura do anel; 0 = não serve (lado maior que o espaço ou os dados fora do alinhamento de 16 bytes). */
int Anel_Preparar(const Anel *a, AnelTex *t, const void *tex, const void *clut, int lado, int bits, int arrumada);
/* No começo dos lotes do quadro. */
void Anel_Comecar(Anel *a);
/* Põe a subida da textura na cadeia da VIF1 do quadro (antes do objeto), se ela já não estiver num espaço (F5), e
 * preenche tb/cb com o espaço dela, para o draw_texturebuffer do TEX0. 1 = pronta no espaço (subiu agora ou já estava;
 * o a->subidas conta as subidas). Só no desenho pela VU1. */
int Anel_Usar(Anel *a, const AnelTex *t, texbuffer_t *tb, clutbuffer_t *cb);

#endif
