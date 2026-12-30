/**
 * ==============================================================================
 * PS1 ENGINE - VÍDEO GRAVADO (FMV): .STR com MDEC e som XA
 * ==============================================================================
 * Os vídeos vêm do Studio (aba Vídeos, convertidos pelo psxavenc) e ficam no CD em \ASSETS\VIDEO\<ID>.STR, com os
 * setores de vídeo (Form 1) e de som XA (Form 2) intercalados. O jogo lê em tempo real (CdlReadS, velocidade dupla):
 * o drive toca o som XA sozinho e entrega os setores de vídeo; cada quadro é descomprimido pela CPU (DecDCTvlc, com a
 * GTE) e decodificado pelo MDEC em fatias de 16 pixels, que vão para a tela por DMA.
 *
 * Memória: os dois buffers de quadro (160 KB cada) usam as duas arenas das salas (256 KB cada), porque durante o
 * vídeo a sala não é desenhada. Depois do vídeo, quem chamou recarrega a sala (Fmv_Play devolve true quando mexeu nas
 * arenas). A música de CD para durante o vídeo.
 * ==============================================================================
 */
#ifndef FMV_H
#define FMV_H

#include <stdbool.h>
#include <stdint.h>
#include <psxgpu.h>
#include "video_data.h"

typedef struct {
    uint32_t frames;        /* quadros decodificados e mostrados */
    uint32_t dropped;       /* quadros que chegaram incompletos do CD (descartados) */
    uint32_t errors;        /* quadros que a descompressão recusou */
    bool skipped;           /* START/X pulou */
    bool timeout;           /* o CD parou de entregar setores (o vídeo terminou por tempo) */
} FmvStats;

/* Autoteste: chamado com a tela do último quadro (o jogo tira a foto dela). NULL = nada. */
extern void (*Fmv_ShotHook)(const DRAWENV *env);

/* Uma vez, depois do InitGeom e do CdInit: zera o MDEC. */
void Fmv_Init(void);

/* Toca o vídeo g_Videos[index] inteiro (bloqueia até acabar ou pular). skip_pressed: START/X apertado agora (pode
 * ser NULL). Devolve false se o vídeo não existe no CD. As arenas das salas são usadas: recarregue a sala depois. */
bool Fmv_Play(uint32_t index, bool (*skip_pressed)(void), FmvStats *stats);

#endif
