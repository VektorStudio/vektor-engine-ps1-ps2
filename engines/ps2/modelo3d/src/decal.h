/*
 * Os decals (item 28d do Anexo C, blueprint D): marcas coladas no chão e nas paredes (o buraco do tiro, o sangue, a
 * sujeira). Cada um é um quadrado de 2 triângulos no ponto dado, virado para a normal da superfície e DECAL_ACIMA à
 * frente dela (para não brigar com o Z), com a textura da mancha (branca, o alfa caindo na borda) multiplicada pela cor
 * do decal. Ficam num anel de DECAL_MAX: o 65º apaga o mais antigo. Somem na troca de sala. O desenho mistura
 * Cs * As + Cd * (1 - As), testa o Z e não grava (mundo.c).
 */
#ifndef PS2_DECAL_H
#define PS2_DECAL_H

#include <tamtypes.h>
#include <math3d.h>

#define DECAL_MAX 64
#define DECAL_VERTS (DECAL_MAX * 6)
#define DECAL_TEX_LADO 16
#define DECAL_ATLAS_LADO 32 /* 2x2 tiles de 16x16 em uma unica textura/draw call */
#define DECAL_ACIMA 0.01f /* à frente da superfície */

enum {
    DECAL_TIPO_MANCHA = 0,
    DECAL_TIPO_TIRO = 1,
    DECAL_TIPO_SANGUE = 2,
    DECAL_TIPO_PEGADA = 3,
    DECAL_TIPO_CHAMUSCADO = 0 /* alias para compatibilidade */
};

/* A textura (16x16, RGBA de 32 bits: o branco 0x80 (1,0 na modulação do GS), o alfa 0x80 no meio caindo até 0 na borda). */
const u32 *Decal_Textura(void);
/* Atlas 2x2 (32x32 RGBA): mancha/chamuscado (0,0), tiro (1,0), sangue (0,1), pegada (1,1). */
const u32 *Decal_AtlasTextura(void);
/* Põe um decal no ponto (x, y, z) da superfície com a normal (nx, ny, nz), de lado tam (metros), na cor r, g, b (0 a 1)
 * e girado em volta da normal. Devolve o número dele no anel (0..DECAL_MAX-1). */
int Decal_Por(float x, float y, float z, float nx, float ny, float nz, float tam, float r, float g, float b, float giro);
/* Põe um decal escolhendo um tile do atlas 2x2 (DECAL_TIPO_*). */
int Decal_PorTipo(int tipo, float x, float y, float z, float nx, float ny, float nz, float tam, float r, float g, float b, float giro);
void Decal_Limpar(void);
/* Os quadrados de todos os decals: pos (x, y, z, 1), st (S, T de 0 a 1), as cores em inteiros (128 = 1,0, para a VU1) e
 * em float (para o recorte do EE). Devolve os vértices (6 por decal); mn/mx recebem a caixa (0 vértices: não mexe). */
int Decal_Montar(VECTOR *pos, VECTOR *st, u32 (*cor_i)[4], VECTOR *cor, float *mn, float *mx);
/* Monta com coordenadas ST mapeadas para o atlas 2x2 (1 draw call para todos os tipos). */
int Decal_MontarAtlas(VECTOR *pos, VECTOR *st, u32 (*cor_i)[4], VECTOR *cor, float *mn, float *mx);
/* DECALTEST: o quadrado no chão e na parede (os cantos no plano da superfície, a distância DECAL_ACIMA, o lado certo),
 * o giro, e o anel (70 decals: ficam 64, o 1º foi apagado). 1 = certo. */
int Decal_Teste(char *msg, int max);
/* DECALATLASTEST: verifica os 4 quadrantes UV do atlas 2x2 e ring-buffer fixo sem alocacao. */
int Decal_AtlasTeste(char *msg, int max);

#endif
