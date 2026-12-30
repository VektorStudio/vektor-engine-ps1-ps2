/*
 * A sombra achatada (blob) do jogador (item 5 da fila do documento mestre, 7.2a): uma mancha escura e suave no chão,
 * embaixo dos pés. É uma grade de 4x4 quadrados (32 triângulos, 96 vértices soltos) em que cada vértice fica na altura
 * do chão naquele ponto (o terreno ou o topo de uma caixa embaixo), 3 cm acima: a sombra se dobra nos degraus e nas
 * rampas. A textura é preta com o alfa caindo do meio para a borda (até SOMBRA_FORCA de 128); o GS mistura
 * Cd * (1 - As): o chão escurece até ~38% no meio. O Z é testado (some atrás das paredes) e não é gravado. Quanto mais
 * alto o jogador, menor a sombra.
 */
#ifndef PS2_SOMBRA_H
#define PS2_SOMBRA_H

#include <tamtypes.h>
#include <math3d.h>

#define SOMBRA_VERTS 96
#define SOMBRA_FORCA 80   /* o alfa do meio (de 128): o quanto escurece */
#define SOMBRA_TEX_LADO 16
#define SOMBRA_ACIMA 0.03f /* acima do chão (para não brigar com o Z do chão) */

/* A textura (16x16, RGBA de 32 bits: preto, o alfa cai do meio para a borda até 0). */
const u32 *Sombra_Textura(void);
/* A grade da sombra com o meio em (cx, cz) e o raio dado: pos (x, chão + SOMBRA_ACIMA, z, 1) e st (S, T de 0 a 1). O chão
 * de cada vértice vem de chao(x, z, contexto). Devolve SOMBRA_VERTS. mn/mx (ou NULL) recebem a caixa. */
int Sombra_Montar(VECTOR *pos, VECTOR *st, float cx, float cz, float raio, float (*chao)(float x, float z, const void *ctx), const void *ctx,
                  float *mn, float *mx);
/* O raio pela altura do jogador sobre o chão: raio_base no chão, caindo até 40% a 4 m de altura. */
float Sombra_Raio(float raio_base, float altura);

/* A sombra planar (item 28c do Anexo C): a matriz que achata um modelo no plano y = h ao longo da direção da luz (dx, dy,
 * dz: para onde a luz vai, dy < 0). Na convenção do math3d (o vetor em linha, p' = p * S), entre a local_world e a
 * world_view. Uma luz quase deitada (dy normalizado acima de -0,2) é levantada até -0,2, para a sombra não esticar até o
 * infinito; sem direção (0, 0, 0), a luz cai reta. */
#define SOMBRA_PLANAR_ALFA 0x40 /* o alfa do preto da sombra planar: escurece 50% (Cd * (1 - 64/128)) */
void Sombra_MatrizPlanar(MATRIX s, float dx, float dy, float dz, float h);

#endif
