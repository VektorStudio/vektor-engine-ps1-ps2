/*
 * O baixo nível do EE (item 30 do Anexo C, blueprint F):
 * - a VU0 em modo macro (as instruções da VU0 no fluxo do EE, sem microprograma): as 8 pontas de uma caixa vezes a matriz
 *   num bloco só, com a matriz carregada uma vez nos registradores vf1..vf4 (o vector_apply do libmath3d carrega a
 *   matriz a cada ponto). A decisão de "fora da tela" e "dentro da tela" é a mesma do mundo.c, feita sobre os 8
 *   resultados;
 * - as MMI do R5900 (as instruções de 128 bits nos registradores inteiros): a soma de PCM de 16 bits com saturação,
 *   8 amostras por instrução (PADDSH), usada para pôr a voz em fluxo por cima da música.
 */
#ifndef PS2_SIMD_H
#define PS2_SIMD_H

#include <tamtypes.h>

/* As 8 pontas da caixa (mn, mx) vezes a matriz m (o vetor em linha do libmath3d) em h (8 x 4 floats). */
void Simd_Pontas(const float *m, const float *mn, const float *mx, float h[8][4]);
/* A caixa inteira fora da tela (todas as pontas do mesmo lado de fora ou atrás) e inteira dentro (dentro de limite * w). */
int Simd_CaixaFora(const float *m, const float *mn, const float *mx);
int Simd_CaixaDentro(const float *m, const float *mn, const float *mx, float limite);
/* dst[i] = dst[i] + src[i] com saturação em 16 bits; n qualquer (as partes de 8 pelas MMI; dst e src alinhados a 16). */
void Simd_SomarSat16(short *dst, const short *src, int n);
/* SIMDTEST: 2000 caixas aleatórias pelas duas contas (a do libmath3d ponto a ponto e a da VU0 em bloco), os mesmos
 * resultados e os ciclos de cada uma; 1000 somas de PCM pela MMI iguais à conta em C, com a saturação nas duas
 * pontas, e os ciclos. 1 = certo. */
int Simd_Teste(char *msg, int max);

#endif
