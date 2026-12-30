/**
 * ==============================================================================
 * PS1 ENGINE - MATEMÁTICA DE PONTO FIXO E TRIGONOMETRIA LUT 4096 (CAPÍTULO 6)
 * ==============================================================================
 * Diretrizes de Silício para o Sony PlayStation 1 (1994):
 * 1. Proibição Absoluta de FPU (Zero Float): O CP1 não existe fisicamente.
 *    Qualquer float/double aciona __mulsf3/__divsf3 via software (> 100 ciclos).
 * 2. Formato Q16.16 (fix16_t):
 *    - 16 bits inteiros com sinal e 16 bits fracionários.
 *    - Padrão universal para posições de mundo, velocidade, física e colisões.
 * 3. Formato Q1.3.12 (fix12_t):
 *    - 12 bits fracionários (4096 = 1.0).
 *    - Escala nativa do coprocessador GTE (CP2) para matrizes de rotação e normais.
 * 4. Tabela de Busca Trigonométrica (LUT) de 4096 Entradas:
 *    - Cobre uma volta completa (0 a 2*PI) em 4096 passos discretos.
 *    - Indexação bitwise ultra-rápida (angle & 0x0FFF).
 * ==============================================================================
 */

#ifndef MATH_FIX_H
#define MATH_FIX_H

#include <stdint.h>
#include <stdbool.h>

#ifdef __cplusplus
extern "C" {
#endif

/* ========================================================================== */
/* Definições de Tipos e Constantes Fundamentais                              */
/* ========================================================================== */

typedef int32_t fix16_t;
typedef int16_t fix12_t;
typedef int32_t fix20_t; /**< Formato Q12.20 para física de alta resolução (1.0 = 1048576) */

#define FIX16_SHIFT             16
#define FIX16_ONE               (1 << FIX16_SHIFT)          /**< 65536 = 1.0 */
#define FIX16_HALF              (1 << (FIX16_SHIFT - 1))    /**< 32768 = 0.5 */
#define TO_FIX16(v)             ((fix16_t)((int32_t)(v) * FIX16_ONE))
#define FIX16_TO_INT(v)         ((v) >> FIX16_SHIFT)
#define FIX16_FRAC_MASK         (FIX16_ONE - 1)

#define Q12_SHIFT               12
#define Q12_ONE                 (1 << Q12_SHIFT)            /**< 4096 = 1.0 */
#define Q12_HALF                (1 << (Q12_SHIFT - 1))      /**< 2048 = 0.5 */
#define TO_Q12(v)               ((fix12_t)((int32_t)(v) * Q12_ONE))
#define Q12_TO_INT(v)           ((v) >> Q12_SHIFT)
#define Q12_FRAC_MASK           (Q12_ONE - 1)

/* Conversões Padronizadas de Escala entre Q16.16 e Q12 sem Ponto Flutuante */
#define FIX16_TO_FIX12(val)     ((int32_t)((val) >> 4))
#define FIX12_TO_FIX16(val)     ((int32_t)((val) << 4))

#ifndef _PS1_VECTOR3_DEFINED
#define _PS1_VECTOR3_DEFINED
typedef struct {
    int32_t x;
    int32_t y;
    int32_t z;
} Ps1Vector3;
#endif

#define FIX20_SHIFT             20
#define FIX20_ONE               (1 << FIX20_SHIFT)          /**< 1048576 = 1.0 */
#define FIX20_HALF              (1 << (FIX20_SHIFT - 1))    /**< 524288 = 0.5 */
#define TO_FIX20(v)             ((fix20_t)((v) << FIX20_SHIFT))
#define FIX20_TO_INT(v)         ((v) >> FIX20_SHIFT)
#define FIX20_FRAC_MASK         (FIX20_ONE - 1)

#define PS1_TRIG_LUT_SIZE       4096
#define PS1_TRIG_LUT_MASK       (PS1_TRIG_LUT_SIZE - 1)     /**< 0x0FFF */
#define PS1_ANGLE_90_DEG        1024
#define PS1_ANGLE_180_DEG       2048
#define PS1_ANGLE_270_DEG       3072
#define PS1_ANGLE_360_DEG       4096

/* ========================================================================== */
/* Estruturas Vetoriais e Matriciais em Ponto Fixo                            */
/* ========================================================================== */

typedef struct {
    fix16_t x;
    fix16_t y;
    fix16_t z;
} Vec3Fix;

typedef struct {
    fix12_t x;
    fix12_t y;
    fix12_t z;
} Vec3Q12;

typedef struct {
    fix12_t m[3][3]; /**< Formato Q12 compatível com o coprocessador GTE (CP2) */
} Mat3Fix;

/* ========================================================================== */
/* Tabela de Seno e Cosseno em Ponto Fixo Q12 (Memória Estática do Console)   */
/* ========================================================================== */

extern const fix12_t g_Ps1SinTableQ12[PS1_TRIG_LUT_SIZE];

/* ========================================================================== */
/* Funções Aritméticas Inline em Ponto Fixo Q16.16 e Q12                      */
/* ========================================================================== */

static inline fix16_t Fix16_Mul(fix16_t a, fix16_t b) {
#if defined(__mips__) || defined(__mips)
    fix16_t result;
    int32_t hi, lo;
    __asm__ volatile (
        "mult   %3, %4        \n\t"
        "mflo   %1            \n\t"
        "mfhi   %2            \n\t"
        "srl    %1, %1, 16    \n\t"
        "sll    %2, %2, 16    \n\t"
        "or     %0, %1, %2    \n\t"
        : "=r" (result), "=&r" (lo), "=&r" (hi)
        : "r" (a), "r" (b)
    );
    return result;
#else
    return (fix16_t)(((int64_t)a * (int64_t)b) >> FIX16_SHIFT);
#endif
}

static inline fix16_t Fix16_Div(fix16_t a, fix16_t b) {
    if (b == 0) return 0;
    int64_t temp = ((int64_t)a) << FIX16_SHIFT;
    return (fix16_t)(temp / b);
}

static inline fix12_t Fix12_Mul(fix12_t a, fix12_t b) {
    int64_t prod = ((int64_t)a * (int64_t)b) >> Q12_SHIFT;
    if (prod > 32767) return 32767;
    if (prod < -32768) return -32768;
    return (fix12_t)prod;
}

static inline fix12_t Fix12_Div(fix12_t a, fix12_t b) {
    if (b == 0) return (a >= 0) ? 32767 : -32768;
    int32_t temp = ((int32_t)a) << Q12_SHIFT;
    int32_t res = temp / b;
    if (res > 32767) return 32767;
    if (res < -32768) return -32768;
    return (fix12_t)res;
}

static inline fix20_t Fix20_Mul(fix20_t a, fix20_t b) {
    return (fix20_t)(((int64_t)a * (int64_t)b) >> FIX20_SHIFT);
}

static inline fix20_t Fix20_Div(fix20_t a, fix20_t b) {
    if (b == 0) return 0;
    int64_t temp = ((int64_t)a) << FIX20_SHIFT;
    return (fix20_t)(temp / b);
}

/**
 * Projeção de perspectiva compatível com fórmulas de divisão dos registradores do CP2 (GTE)
 * @param vx, vy, vz Coordenadas do vértice em Q12
 * @param h Distância da tela / distância focal em Q12 (registrador H)
 * @param ofx, ofy Deslocamentos de centro de tela (registradores OFX, OFY)
 * @param outSx, outSy Ponteiros para as coordenadas de tela 2D resultantes
 * @return true se o vértice estiver à frente da câmera (vz > 0), false se descartado
 */
static inline bool Fix12_GtePerspectiveProject(fix12_t vx, fix12_t vy, fix12_t vz,
                                              fix12_t h, int16_t ofx, int16_t ofy,
                                              int16_t *outSx, int16_t *outSy) {
    if (vz <= 0 || h <= 0) return false;
    int32_t px = ((int32_t)vx * (int32_t)h) / (int32_t)vz + (int32_t)ofx;
    int32_t py = ((int32_t)vy * (int32_t)h) / (int32_t)vz + (int32_t)ofy;

    if (px < -1024) px = -1024;
    else if (px > 1023) px = 1023;

    if (py < -1024) py = -1024;
    else if (py > 1023) py = 1023;

    if (outSx) *outSx = (int16_t)px;
    if (outSy) *outSy = (int16_t)py;
    return true;
}

static inline fix16_t Fix16_Clamp(fix16_t val, fix16_t min_v, fix16_t max_v) {
    if (val < min_v) return min_v;
    if (val > max_v) return max_v;
    return val;
}

static inline fix16_t Fix16_Abs(fix16_t val) {
    return (val < 0) ? -val : val;
}

static inline fix16_t Fix16_Lerp(fix16_t a, fix16_t b, fix16_t t_q16) {
    return a + Fix16_Mul(b - a, t_q16);
}

static inline fix12_t Fix12_Clamp(fix12_t val, fix12_t min_v, fix12_t max_v) {
    if (val < min_v) return min_v;
    if (val > max_v) return max_v;
    return val;
}

static inline fix12_t Fix12_Abs(fix12_t val) {
    return (val < 0) ? -val : val;
}

static inline fix12_t Fix12_Lerp(fix12_t a, fix12_t b, fix12_t t_q12) {
    return a + Fix12_Mul(b - a, t_q12);
}

/* ========================================================================== */
/* Funções de Conversão Explícitas entre Ponto Fixo e Inteiro                 */
/* ========================================================================== */

static inline fix12_t Fix16_To_Q12(fix16_t v) {
    int32_t res = v >> 4;
    if (res > 32767) return 32767;
    if (res < -32768) return -32768;
    return (fix12_t)res;
}

static inline fix16_t Q12_To_Fix16(fix12_t v) {
    return ((fix16_t)v) << 4;
}

static inline fix16_t Fix20_To_Fix16(fix20_t v) {
    return (fix16_t)(v >> 4);
}

static inline fix20_t Fix16_To_Fix20(fix16_t v) {
    return (fix20_t)(v << 4);
}

static inline fix16_t Fix16_FromInt(int32_t i) {
    return (fix16_t)(i << FIX16_SHIFT);
}

static inline int32_t Fix16_ToInt(fix16_t v) {
    return (v >> FIX16_SHIFT);
}

static inline fix12_t Q12_FromInt(int16_t i) {
    return (fix12_t)(i << Q12_SHIFT);
}

static inline int16_t Q12_ToInt(fix12_t v) {
    return (int16_t)(v >> Q12_SHIFT);
}

/* ========================================================================== */
/* Funções Trigonométricas Rápidas via LUT 4096 (Zero Float)                  */
/* ========================================================================== */

static inline fix12_t Fix12_Sin(uint32_t angle) {
    return g_Ps1SinTableQ12[angle & PS1_TRIG_LUT_MASK];
}

static inline fix12_t Fix12_Cos(uint32_t angle) {
    return g_Ps1SinTableQ12[(angle + PS1_ANGLE_90_DEG) & PS1_TRIG_LUT_MASK];
}

static inline fix16_t Fix16_Sin(uint32_t angle) {
    return ((fix16_t)Fix12_Sin(angle)) << 4; /* Converte Q12 para Q16 */
}

static inline fix16_t Fix16_Cos(uint32_t angle) {
    return ((fix16_t)Fix12_Cos(angle)) << 4; /* Converte Q12 para Q16 */
}

static inline fix12_t Fix12_Tan(uint32_t angle) {
    fix12_t c = Fix12_Cos(angle);
    if (c == 0) return (Fix12_Sin(angle) >= 0) ? 32767 : -32768;
    return Fix12_Div(Fix12_Sin(angle), c);
}

/* ========================================================================== */
/* Operações Vetoriais e Matriciais sem Ponto Flutuante                       */
/* ========================================================================== */

fix16_t Fix16_Sqrt(fix16_t val);
fix12_t Fix12_Sqrt(int32_t val);
uint32_t Fix12_Atan2(fix16_t y, fix16_t x);

fix16_t Vec3Fix_Dot(const Vec3Fix* a, const Vec3Fix* b);
Vec3Fix Vec3Fix_Cross(const Vec3Fix* a, const Vec3Fix* b);
fix16_t Vec3Fix_Length(const Vec3Fix* v);
Vec3Fix Vec3Fix_Normalize(const Vec3Fix* v);

fix12_t Vec3Q12_Dot(const Vec3Q12* a, const Vec3Q12* b);
Vec3Q12 Vec3Q12_Cross(const Vec3Q12* a, const Vec3Q12* b);
fix12_t Vec3Q12_Length(const Vec3Q12* v);
Vec3Q12 Vec3Q12_Normalize(const Vec3Q12* v);

void Mat3Fix_Identity(Mat3Fix* out);
void Mat3Fix_Mul(Mat3Fix* out, const Mat3Fix* a, const Mat3Fix* b);
void Mat3Fix_RotateX(Mat3Fix* out, uint32_t angle_4096);
void Mat3Fix_RotateY(Mat3Fix* out, uint32_t angle_4096);
void Mat3Fix_RotateZ(Mat3Fix* out, uint32_t angle_4096);
void Mat3Fix_FromEuler(Mat3Fix* out, uint32_t pitch, uint32_t yaw, uint32_t roll);
void Mat3Fix_TransformVec3(const Mat3Fix* m, const Vec3Q12* in, Vec3Q12* out);

#ifdef __cplusplus
}
#endif

#endif /* MATH_FIX_H */
