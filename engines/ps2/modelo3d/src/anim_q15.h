/*
 * PS2 ENGINE - COMPRESSAO DE ANIMACAO POR QUATERNIOS 16-BIT (Q15) + KEYFRAMES ADAPTATIVOS
 *
 * Reduz cada rotacao de osso de 16 bytes (4 floats) para 8 bytes (4x int16_t Q15, [-32767..32767])
 * ou 6 bytes conceituais em fluxo, e descarta keyframes intermediarios cuja diferenca angular
 * fique abaixo de um limiar (keyframe thinning adaptativo). Zero malloc.
 */
#ifndef PS2_ANIM_Q15_H
#define PS2_ANIM_Q15_H

#include <stdint.h>

typedef struct {
    int16_t x, y, z, w; /* Q15: 32767 = 1.0 */
} QuatQ15;

typedef struct {
    uint16_t frame;
    QuatQ15 q;
} KeyQuatQ15;

QuatQ15 AnimQ15_Empacotar(float x, float y, float z, float w);
void    AnimQ15_Desempacotar(QuatQ15 q, float out[4]);

/* Interpola entre a e b com t in [0..1] via NLERP rapido garantindo caminho mais curto (dot >= 0). */
void    AnimQ15_Interpolar(QuatQ15 a, QuatQ15 b, float t, float out[4]);

/* Comprime uma sequencia densa de N quaternios (float[N][4]) em chaves adaptativas Q15.
 * erro_max_cos: ex. 0.9995f (~1.8 graus) descarta chaves redundantes preservando sempre primeiro/ultimo.
 * Devolve quantas chaves foram gravadas (<= max_out). */
int     AnimQ15_Comprimir(const float (*in_q)[4], int n, float erro_max_dot, KeyQuatQ15 *out, int max_out);

/* Avalia uma curva comprimida no frame f (pode ser fracionario). */
void    AnimQ15_Avaliar(const KeyQuatQ15 *keys, int n_keys, float frame, float out[4]);

/* Autoteste: economia de chaves/bytes + precisao angular <= 0.01 rad. */
int     AnimQ15_Teste(char *msg, int max);

#endif
