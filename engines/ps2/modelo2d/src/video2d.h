/* DT-451 parte B (03/12/2026): o vídeo da marca da engine na abertura do jogo 2D do PS2 (video2d.c). */
#ifndef PS2_VIDEO2D_H
#define PS2_VIDEO2D_H

#include "tela_video.h"

/* Toca o vídeo da engine (dentro do ELF) na tela do 2D, depois do T2_Iniciar e do T2_Sons; Start ou X pulam. Escreve
 * PS2ENGINE:MARCA no log. Devolve os quadros mostrados (0 sem vídeo). */
int Video2d_Abertura(TelaVideoBotoes botoes, void (*log)(const char *fmt, ...));

/* a tela e o zbuffer do GS do 2D (tela2d_ps2.c), onde o vídeo desenha */
void T2_Tela(framebuffer_t **frame, zbuffer_t **z);

#endif
