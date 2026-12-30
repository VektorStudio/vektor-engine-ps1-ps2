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

/* P06 (13/11/2026): o pad leva as duas structs a múltiplos de 4 (a diretiva: num array, o elemento seguinte começa
 * alinhado; com 6 e 18 bytes, uma leitura de 32 bits do 2º elemento dava exceção de endereço no R3000A) */
typedef struct {
    fix12_t x;
    fix12_t y;
    fix12_t z;
    fix12_t pad;
} Vec3Q12;

typedef struct {
    fix12_t m[3][3]; /**< Formato Q12 compatível com o coprocessador GTE (CP2) */
    int16_t pad;
} Mat3Fix;

_Static_assert(sizeof(Vec3Q12) == 8, "Vec3Q12: 8 bytes (P06)");
_Static_assert(sizeof(Mat3Fix) == 20, "Mat3Fix: 20 bytes (P06)");

/* ========================================================================== */
/* Seno e Cosseno em Q12: o isin/icos do PSn00bSDK (P27)                      */
/* ========================================================================== */

/* P27 (13/11/2026): a tabela g_Ps1SinTableQ12[4096] era só declarada (nenhum .c a definia: a 1ª chamada dava erro de
 * link). O seno vem do isin/icos do SDK (sdk/src/psxgte_isin.c: polinomial, 4096 = 360 graus, o mesmo PS1_ANGLE_360_DEG
 * daqui), sem os 8 KB de tabela na RAM; o jogo já usa o isin. Os mesmos protótipos do psxgte.h. */
int isin(int a);
int icos(int a);

/* ========================================================================== */
/* Funções Aritméticas Inline em Ponto Fixo Q16.16 e Q12                      */
/* ========================================================================== */

/* P04 (13/11/2026): sem asm. O asm de antes não avisava o GCC que HI e LO mudavam (um valor dele vivo em HI/LO sumia em
 * silêncio). Em C, o mipsel-gcc -O2 gera as mesmas 7 instruções (mult, mflo, mfhi, srl, sll, or), sem __muldi3, e sabe
 * que HI e LO mudaram (conferido com o objdump). */
static inline fix16_t Fix16_Mul(fix16_t a, fix16_t b) {
    return (fix16_t)(((int64_t)a * (int64_t)b) >> FIX16_SHIFT);
}

/* P04: com |a| < 2^15 o a << 16 cabe em 32 bits e basta o div do R3000A (~36 ciclos); o int64 / int32 chama o
 * __divdi3 (centenas de ciclos) e fica só para o resto. As duas divisões cortam para o zero: o resultado é o mesmo. */
static inline fix16_t Fix16_Div(fix16_t a, fix16_t b) {
    if (b == 0) return 0;
    if (a > -32768 && a < 32768) return (fix16_t)((a * FIX16_ONE) / b);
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
    if (a > -2048 && a < 2048) return (fix20_t)((a * FIX20_ONE) / b); /* P04: cabe em 32 bits (ver o Fix16_Div) */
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

/* AU2 (16/11/2026, PS1-A02-ERR-005): o valor absoluto do menor número (INT32_MIN, -32768) não cabe no tipo: o -val
 * voltava negativo. Agora satura no maior. */
static inline fix16_t Fix16_Abs(fix16_t val) {
    if (val == INT32_MIN) return INT32_MAX;
    return (val < 0) ? -val : val;
}

/* AU2 (PS1-A02-ERR-004): a diferença b - a e o produto vão em 64 bits (com a e b de sinais opostos o b - a passava do
 * int32 e a conta voltava trocada) */
static inline fix16_t Fix16_Lerp(fix16_t a, fix16_t b, fix16_t t_q16) {
    return (fix16_t)((int64_t)a + ((((int64_t)b - (int64_t)a) * (int64_t)t_q16) >> FIX16_SHIFT));
}

static inline fix12_t Fix12_Clamp(fix12_t val, fix12_t min_v, fix12_t max_v) {
    if (val < min_v) return min_v;
    if (val > max_v) return max_v;
    return val;
}

static inline fix12_t Fix12_Abs(fix12_t val) {
    if (val == -32768) return 32767; /* AU2 (PS1-A02-ERR-005) */
    return (val < 0) ? -val : val;
}

/* AU2 (PS1-A02-ERR-004): o b - a vai até 65535 e não cabe no fix12_t do Fix12_Mul: com a = -30000 e b = 30000 o meio
 * saía -31384 em vez de 0 (teste no PC). A conta agora é em 32 bits (65535 x 4096 cabe) e o resultado satura. */
static inline fix12_t Fix12_Lerp(fix12_t a, fix12_t b, fix12_t t_q12) {
    int32_t r = (int32_t)a + ((((int32_t)b - (int32_t)a) * (int32_t)t_q12) >> Q12_SHIFT);
    if (r > 32767) return 32767;
    if (r < -32768) return -32768;
    return (fix12_t)r;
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

/* P27: o isin do SDK (de -4096 a 4096: cabe no fix12_t); o ângulo dá a volta em 4096 como antes */
static inline fix12_t Fix12_Sin(uint32_t angle) {
    return (fix12_t)isin((int)(angle & PS1_TRIG_LUT_MASK));
}

static inline fix12_t Fix12_Cos(uint32_t angle) {
    return (fix12_t)icos((int)(angle & PS1_TRIG_LUT_MASK));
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

/* P27 (13/11/2026): saíram 16 declarações sem definição em lugar nenhum e sem uso (Fix16_Sqrt, Fix12_Sqrt, Fix12_Atan2,
 * Vec3Fix_Dot/Cross/Length/Normalize, Vec3Q12_Length/Normalize e os 7 Mat3Fix_*): como a tabela do seno, a 1ª
 * chamada dava erro de link. No lugar: a raiz pelo SquareRoot0/SquareRoot12 do SDK (psxgte.h), o 1/sqrt pelo
 * Fix12_InvSqrt e o Dot/Cross em Q12 abaixo, as matrizes pela GTE (RotMatrix, MulMatrix, ApplyMatrixLV). O gate
 * alinhamento compila um .c que chama cada função deste header (nada declarado sem definição). */

static inline fix12_t Fix12_Sat16(int32_t v) {
    if (v > 32767) return 32767;
    if (v < -32768) return -32768;
    return (fix12_t)v;
}

/* P04: cada produto int16 x int16 vai até 2^30, e a soma de 3 deles estouraria o int32 (3 x 2^30). Por isso cada produto
 * desce >> 12 antes da soma (cada um até 2^18, a soma cabe com folga); custa até 3 unidades de Q12 de arredondamento,
 * contra 64 bits na soma (mais instruções a cada ponto). O resultado fora do int16 satura. */
static inline fix12_t Vec3Q12_Dot(const Vec3Q12* a, const Vec3Q12* b) {
    return Fix12_Sat16((((int32_t)a->x * b->x) >> Q12_SHIFT) + (((int32_t)a->y * b->y) >> Q12_SHIFT) +
                       (((int32_t)a->z * b->z) >> Q12_SHIFT));
}

/* P04: a diferença de dois produtos também passaria de 2^31; cada um desce >> 12 antes (como no Dot) */
static inline Vec3Q12 Vec3Q12_Cross(const Vec3Q12* a, const Vec3Q12* b) {
    Vec3Q12 r;
    r.pad = 0;
    r.x = Fix12_Sat16((((int32_t)a->y * b->z) >> Q12_SHIFT) - (((int32_t)a->z * b->y) >> Q12_SHIFT));
    r.y = Fix12_Sat16((((int32_t)a->z * b->x) >> Q12_SHIFT) - (((int32_t)a->x * b->z) >> Q12_SHIFT));
    r.z = Fix12_Sat16((((int32_t)a->x * b->y) >> Q12_SHIFT) - (((int32_t)a->y * b->x) >> Q12_SHIFT));
    return r;
}

/* P04: o chute do Fix12_InvSqrt, round(2^22 / sqrt(m)) no meio de cada faixa: m = 2^e x (1 + (k + 0,5)/16), com e = 14
 * nas 16 primeiras e 15 nas 16 últimas (o Studio confere a tabela pela fórmula: MathFixTests) */
static const uint16_t g_Fix12InvSqrtChute[32] = {
    32268, 31332, 30474, 29682, 28949, 28268, 27632, 27038, 26481, 25956, 25462, 24994, 24552, 24132, 23733, 23354,
    22817, 22155, 21548, 20988, 20470, 19988, 19539, 19119, 18725, 18354, 18004, 17674, 17361, 17064, 16782, 16514
};

/**
 * P04: 1/sqrt(x) em Q12, sem divisão. x em Q12 (4096 = 1,0); o resultado em Q12 (4096 = 1,0).
 * x = M x 4^n, com M em [2^14, 2^16); R ~ 2^22/sqrt(M) sai da tabela pelo expoente e pelos 4 bits seguintes (erro do
 * chute até 1,6%) e passa por 2 passos de Newton-Raphson (R = R x (3 - M x R^2) / 2, em Q14: 0,1% depois do 1º);
 * o resultado é R >> (4 + n). A faixa: x de 65 (0,016) para cima; abaixo, satura em 32767 (8,0 não cabe no Q12 de
 * 16 bits). O erro, medido em todo x de 65 a 2^24: até 1 unidade de Q12 (o próprio arredondamento); relativo até 0,4%
 * até x = 2^22 (o resultado ainda >= 128); acima, a unidade de Q12 já pesa mais (em 2^24 o resultado é 64).
 */
static inline fix12_t Fix12_InvSqrt(uint32_t x) {
    if (x < 65) return 32767;
    uint32_t m = x;
    int32_t n = 0;
    while (m >= (1u << 16)) { m >>= 2; n++; }
    while (m < (1u << 14)) { m <<= 2; n--; }
    int32_t e = (m >= (1u << 15)) ? 15 : 14;
    uint32_t r = g_Fix12InvSqrtChute[((e & 1) << 4) | ((m >> (e - 4)) & 15)];
    for (int passo = 0; passo < 2; passo++) {
        uint32_t t = (r * r) >> 14;       /* R^2 / 2^14 (R <= 2^15: cabe) */
        uint32_t u = (m * t) >> 16;       /* M x R^2 / 2^30: perto de 2^14 (1,0 em Q14); M x t < 2^32 */
        r = (r * (3u * 16384u - u)) >> 15;
    }
    int32_t s = 4 + n;
    /* arredonda no deslocamento: o Newton chega por baixo, e o corte puro dava 4095 para x = 4096 */
    uint32_t y = (s > 0) ? ((r + (1u << (s - 1))) >> s) : (r << -s);
    return (fix12_t)(y > 32767u ? 32767u : y);
}

/**
 * P04: a distância 3D sem raiz: o maior eixo + 11/32 do médio + 1/4 do menor (os três em valor absoluto, em ordem).
 * Erro máximo medido: 8,7% (para mais ou para menos). Serve para comparar distâncias (o mais perto, o raio de um som, a
 * troca de LOD); não use em colisão precisa nem onde o erro acumula. A fórmula do pedido (o maior de x e z + 3/8 do
 * menor + y/2) erra 50% com o y dominante (0, 1000, 0 dá 500), por isso os três eixos vão em ordem.
 * Cada eixo até 2^26 (65 km com 1 m = 1024: o 11 x médio cabe em 32 bits).
 */
static inline int32_t Dist3_Octagonal(int32_t dx, int32_t dy, int32_t dz) {
    int32_t a = dx < 0 ? -dx : dx, b = dy < 0 ? -dy : dy, c = dz < 0 ? -dz : dz, t;
    if (a < b) { t = a; a = b; b = t; }
    if (b < c) { t = b; b = c; c = t; }
    if (a < b) { t = a; a = b; b = t; }
    return a + ((11 * b) >> 5) + (c >> 2);
}

#ifdef __cplusplus
}
#endif

#endif /* MATH_FIX_H */
