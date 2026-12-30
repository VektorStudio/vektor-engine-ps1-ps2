#ifndef PS1_SPAD_MAP_H
#define PS1_SPAD_MAP_H

/*
 * P20 (13/11/2026): o mapa do scratchpad do PS1 (1 KB em 0x1F800000, sem wait state). Um lugar só para cada uso, com
 * o deslocamento de cada um, conferido na compilação. Quem for usar o scratchpad tira o endereço daqui.
 *
 *   0x000..0x2A3  VÍDEO   a tabela VLC do MDEC (VLC_TableV2, 676 B; DecDCTvlcCopyTableV2 no fmv.c)
 *   0x2A4..0x3FF  JOGO    livre para o render 3D (348 B)
 *   0x000..0x267  JOGO    a pilha da subdivisão (P01), revezando com a tabela VLC pela fase (ver abaixo)
 *
 * Escolha: a área do jogo fica depois da tabela do vídeo, e não por cima dela com uma variável de fase. Assim o vídeo e
 * o render nunca se pisam, mesmo que um quadro do jogo rode com o vídeo aberto (ex.: um vídeo dentro da sala).
 *
 * A seção .scratchpad do linker (os atributos do ps1_opt.h) começa em 0x000, em cima da tabela VLC: não use. O
 * ps1_custom.ld reprova a montagem se alguma coisa cair nela.
 */

#include <stdint.h>

#define SPAD_BASE          0x1F800000u
#define SPAD_TAMANHO       1024u

/* fase VÍDEO */
#define SPAD_VLC_INICIO    0x000u
#define SPAD_VLC_TAM       676u                                 /* sizeof(VLC_TableV2), conferido no fmv.c */
#define SPAD_FIM_VIDEO     (SPAD_VLC_INICIO + SPAD_VLC_TAM)     /* 0x2A4 */

/* fase JOGO (render 3D), depois do vídeo */
#define SPAD_JOGO_INICIO   SPAD_FIM_VIDEO
#define SPAD_JOGO_TAM      (SPAD_TAMANHO - SPAD_JOGO_INICIO)    /* 348 B */
#define SPAD_FIM_JOGO      (SPAD_JOGO_INICIO + SPAD_JOGO_TAM)

/*
 * P01 (13/11/2026): a pilha de trabalho da subdivisão de triângulos (room_render.c, sem recursão) não cabe nos 348 B de
 * cima (14 itens de 44 B). Ela usa o começo do scratchpad, a mesma área da tabela VLC, revezando por fase: o vídeo toca
 * no laço próprio do fmv.c (que nunca desenha a sala) e copia a tabela de novo a cada vídeo (DecDCTvlcCopyTableV2). O
 * fmv.c marca a fase VÍDEO enquanto toca e a subdivisão confere: na fase do vídeo, não escreve (conta o pedaço perdido).
 */
#define SPAD_SUBDIV_INICIO 0x000u
#define SPAD_SUBDIV_TAM    SPAD_VLC_TAM                         /* até 676 B, dentro da área do vídeo */

enum { SPAD_FASE_JOGO = 0, SPAD_FASE_VIDEO = 1 };
extern volatile uint8_t g_spad_fase; /* em room_render.c */

#define SPAD_PTR(desloc)   ((void *)(SPAD_BASE + (desloc)))

_Static_assert(SPAD_FIM_VIDEO <= SPAD_TAMANHO, "a tabela VLC passa do scratchpad");
_Static_assert((SPAD_JOGO_INICIO & 3u) == 0, "a area do jogo no scratchpad tem de estar alinhada a 4");
_Static_assert(SPAD_FIM_JOGO <= SPAD_TAMANHO, "a area do jogo passa do scratchpad");

#endif /* PS1_SPAD_MAP_H */
