/*
 * PS1 ENGINE - COMPRESSAO DE ANIMACAO POR QUATERNIOS 16-BIT (Q15) + KEYFRAMES ADAPTATIVOS
 *
 * 100% inteiro (zero float/double, zero malloc). 32767 = 1.0 em Q15.
 */
#ifndef PS1_ANIM_Q15_H
#define PS1_ANIM_Q15_H

#include <stdint.h>

typedef struct {
    int16_t x, y, z, w; /* Q15: 32767 = 1.0 */
} Ps1QuatQ15;

typedef struct {
    uint16_t frame;
    Ps1QuatQ15 q;
} Ps1KeyQuatQ15;

Ps1QuatQ15 Ps1AnimQ15_Pack(int32_t x_q15, int32_t y_q15, int32_t z_q15, int32_t w_q15);
/* Interpola a..b com t_q12 in [0..4096], garantindo caminho mais curto (dot >= 0). */
Ps1QuatQ15 Ps1AnimQ15_Nlerp(Ps1QuatQ15 a, Ps1QuatQ15 b, int32_t t_q12);
/* Keyframe thinning adaptativo: erro_max_dot_q15 (ex. 32750 ~ 1.8 graus). */
int Ps1AnimQ15_Compress(const Ps1QuatQ15 *in_q, int n, int32_t erro_max_dot_q15,
                        Ps1KeyQuatQ15 *out, int max_out);
Ps1QuatQ15 Ps1AnimQ15_Eval(const Ps1KeyQuatQ15 *keys, int n_keys, int32_t frame_q12);
int Ps1AnimQ15_SelfTest(char *msg, int max);

#endif /* PS1_ANIM_Q15_H */
