/**
 * ==============================================================================
 * SONY PLAYSTATION 1 - BASIC GEOMETRY LIBRARY (libgte.lib)
 * ==============================================================================
 * Conformidade Canónica com o Manual Sony Run-Time Library 4.6 (LIBREF46)
 * Páginas 8-5 a 8-160+: Geometry Transformation Engine (COP2 / GTE).
 *
 * Silício Target: MIPS R3000A Coprocessador 2 (GTE), Registradores Cop2D / Cop2C.
 * Regras Invioláveis: Ponto Fixo Q12/Q16, Zero Float, Zero Double, Zero Malloc,
 * Estruturas alinhadas a 4 bytes (__attribute__((aligned(4)))).
 * ==============================================================================
 */

#ifndef PS1_LIBGTE_H
#define PS1_LIBGTE_H

#include <stdint.h>
#include <stddef.h>
#include <stdbool.h>

#ifndef _PSXGTE_NO_INLINE_NORMALCLIP
#define _PSXGTE_NO_INLINE_NORMALCLIP 1
#endif
#include "psxgte.h"

#ifdef __cplusplus
extern "C" {
#endif

#ifndef _U_TYPES_DEFINED
#define _U_TYPES_DEFINED
typedef unsigned char  u_char;
typedef unsigned short u_short;
typedef unsigned long  u_long;
#endif

/* ========================================================================= */
/* 1. MAPEAMENTO DE REGISTRADORES DO COPROCESSADOR 2 (COP2)                   */
/* ========================================================================= */

/* Registradores de Dados (Cop2D 0..31) */
#define GTE_REG_VXY0  0
#define GTE_REG_VZ0   1
#define GTE_REG_VXY1  2
#define GTE_REG_VZ1   3
#define GTE_REG_VXY2  4
#define GTE_REG_VZ2   5
#define GTE_REG_RGBC  6
#define GTE_REG_OTZ   7
#define GTE_REG_IR0   8
#define GTE_REG_IR1   9
#define GTE_REG_IR2   10
#define GTE_REG_IR3   11
#define GTE_REG_SXY0  12
#define GTE_REG_SXY1  13
#define GTE_REG_SXY2  14
#define GTE_REG_SXYP  15
#define GTE_REG_SZ0   16
#define GTE_REG_SZ1   17
#define GTE_REG_SZ2   18
#define GTE_REG_SZ3   19
#define GTE_REG_RGB0  20
#define GTE_REG_RGB1  21
#define GTE_REG_RGB2  22
#define GTE_REG_RES1  23
#define GTE_REG_MAC0  24
#define GTE_REG_MAC1  25
#define GTE_REG_MAC2  26
#define GTE_REG_MAC3  27
#define GTE_REG_IRGB  28
#define GTE_REG_ORGB  29
#define GTE_REG_LZCS  30
#define GTE_REG_LZCR  31

/* Registradores de Controlo (Cop2C 0..31) */
#define GTE_REG_R11R12 0
#define GTE_REG_R13R21 1
#define GTE_REG_R22R23 2
#define GTE_REG_R31R32 3
#define GTE_REG_R33    4
#define GTE_REG_TRX    5
#define GTE_REG_TRY    6
#define GTE_REG_TRZ    7
#define GTE_REG_L11L12 8
#define GTE_REG_L13L21 9
#define GTE_REG_L22L23 10
#define GTE_REG_L31L32 11
#define GTE_REG_L33    12
#define GTE_REG_RBK    13
#define GTE_REG_GBK    14
#define GTE_REG_BBK    15
#define GTE_REG_LR1LR2 16
#define GTE_REG_LR3LG1 17
#define GTE_REG_LG2LG3 18
#define GTE_REG_LB1LB2 19
#define GTE_REG_LB3    20
#define GTE_REG_RFC    21
#define GTE_REG_GFC    22
#define GTE_REG_BFC    23
#define GTE_REG_OFX    24
#define GTE_REG_OFY    25
#define GTE_REG_H      26
#define GTE_REG_DQA    27
#define GTE_REG_DQB    28
#define GTE_REG_ZSF3   29
#define GTE_REG_ZSF4   30
#define GTE_REG_FLAG   31

/* Sinalizadores de Overflow e Erro do Silício (Registrador FLAG) */
/* AU2 (16/11/2026, PS1-A02-ERR-006): o estouro da divisão do RTPS/RTPT é o bit 17 do FLAG; o 31 é o resumo dos erros
 * (o OU dos bits 30 a 23 e 18 a 13), que a GTE liga junto. Antes o estouro estava no 31. */
#define GTE_FLAG_ERROR          (1u << 31)
#define GTE_FLAG_DIV_OVERFLOW   (1u << 17)
#define GTE_FLAG_MAC1_OVERFLOW  (1u << 30)
#define GTE_FLAG_MAC2_OVERFLOW  (1u << 29)
#define GTE_FLAG_MAC3_OVERFLOW  (1u << 28)
#define GTE_FLAG_SZ3_OVERFLOW   (1u << 18)

/* ========================================================================= */
/* 2. ESTRUTURA DE DEPTH CUEING E NEBLINA ANALÍTICA                          */
/* ========================================================================= */

/* Neblina (depth cueing): feita pela GTE de verdade em atmosphere.h/.c (SetFogNearFar da Sony, DQA 1.7.8,
 * DQB com 24 bits de fração, DPCS). A imitação em CPU que existia aqui (modelo linear em Z, mistura invertida e
 * DQB no formato errado, sem nenhum uso) foi removida (DT-61). */

/* ========================================================================= */
/* 3. PROJEÇÃO DE PERSPETIVA E PROCESSAMENTO EM LOTE (PÁGINAS 8-21 A 8-50)   */
/* ========================================================================= */

long RotTransPers(const SVECTOR *v0, long *sxy, long *p, long *flag);
long RotTransPers3(
    const SVECTOR *v0, const SVECTOR *v1, const SVECTOR *v2,
    long *sxy0, long *sxy1, long *sxy2,
    long *p, long *flag
);
#if !defined(__mips__) /* AU2 (PS1-A02-ERR-007): só a imitação no PC; no console use a GTE (gte_rt) */
void RotTrans(const SVECTOR *v, VECTOR *out, long *flag);
#endif

/* ========================================================================= */
/* 4. DESCARTE DE FACES TRASEIRAS E MÉDIA DE PROFUNDIDADE (PÁGINAS 8-51+)     */
/* ========================================================================= */

#ifdef NormalClip
#undef NormalClip
#endif
long NormalClip(long sxy0, long sxy1, long sxy2);
long AverageZ3(long sz0, long sz1, long sz2);
long AverageZ4(long sz0, long sz1, long sz2, long sz3);

/* ========================================================================= */
/* 5. ILUMINAÇÃO GOURAUD E DEPTH CUEING ANALÍTICO (PÁGINAS 8-70 A 8-110)      */
/* ========================================================================= */

#if !defined(__mips__) /* AU2 (PS1-A02-ERR-007): só a imitação no PC; no console use a GTE (gte_ncs, gte_nct) */
void NormalColor(const SVECTOR *n0, CVECTOR *v0);
void NormalColor3(
    const SVECTOR *n0, const SVECTOR *n1, const SVECTOR *n2,
    CVECTOR *v0, CVECTOR *v1, CVECTOR *v2
);
#endif

/* ========================================================================= */
/* 6. ÁLGEBRA LINEAR E CÂMARA LOOKAT (PÁGINAS 8-115 A 8-160+)                */
/* ========================================================================= */

MATRIX *CompMatrix(MATRIX *m0, MATRIX *m1, MATRIX *m2);
MATRIX *MulMatrix0(MATRIX *m0, MATRIX *m1, MATRIX *m2);
MATRIX *RotMatrix(SVECTOR *r, MATRIX *m);
void GTE_SetLookAtMatrix(const VECTOR *eye, const VECTOR *target, long roll_q12, MATRIX *out_view);

/* ========================================================================= */
/* 7. DEFESA DE SILÍCIO CONTRA BUGS E OVERFLOW                               */
/* ========================================================================= */

bool GTE_ValidateMvmvaVector(int cv);
long GTE_SafeDivideSZ(long sz, long h, long *flag);

#ifdef __cplusplus
}
#endif

#endif /* PS1_LIBGTE_H */
