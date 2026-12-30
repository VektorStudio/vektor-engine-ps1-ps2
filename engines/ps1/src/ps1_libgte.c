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

#include "ps1_libgte.h"

/* Registradores Emulados de COP2 para Simulação Host C99 / Fallback */
static MATRIX s_gte_reg_rt = {
    { { 4096, 0, 0 }, { 0, 4096, 0 }, { 0, 0, 4096 } },
    { 0, 0, 0 }
};
#if !defined(__mips__)
static MATRIX s_gte_reg_llm = {
    { { 4096, 0, 0 }, { 0, 4096, 0 }, { 0, 0, 4096 } },
    { 0, 0, 0 }
};
static int32_t s_gte_reg_ofx = 160;
static int32_t s_gte_reg_ofy = 120;
static int32_t s_gte_reg_h   = 320;
static uint8_t s_gte_reg_bk[3] = { 40, 40, 40 };
#endif

#if defined(__mips__)
extern void gte_rtps_asm(void);
extern void gte_rtpt_asm(void);
extern long gte_nclip_asm(void);
extern void gte_nct_asm(void);
extern void gte_dpct_asm(void);
extern long gte_lzcs_asm(long val);
#endif

/* ========================================================================= */
/* 1. DEFESA DE SILÍCIO CONTRA BUGS E OVERFLOW                               */
/* ========================================================================= */

bool GTE_ValidateMvmvaVector(int cv) {
    /* Bug de silício Sony: selecionar cv = 2 corrompe o registrador Far Color */
    if (cv == 2) {
        return false;
    }
    return true;
}

long GTE_SafeDivideSZ(long sz, long h, long *flag) {
    /* AU2 (PS1-A02-ERR-006): a GTE satura a divisão H/SZ3 quando H >= 2·SZ3 (o resultado passaria de 1FFFFh) e liga
     * o bit 17 e o 31 do FLAG; antes a conta era sz < h/2 (deixava de fora o sz = h/2) e ligava só o 31 */
    long min_sz = h >> 1;
    if (min_sz <= 0) {
        min_sz = 1;
    }
    if (sz * 2 <= h) {
        if (flag) {
            *flag |= (long)(GTE_FLAG_DIV_OVERFLOW | GTE_FLAG_ERROR);
        }
        return (sz < min_sz) ? min_sz : sz;
    }
    return sz;
}

/* ========================================================================= */
/* 2. PROJEÇÃO DE PERSPETIVA E PROCESSAMENTO EM LOTE (PÁGINAS 8-21 A 8-50)   */
/* ========================================================================= */

long RotTransPers(const SVECTOR *v0, long *sxy, long *p, long *flag) {
    if (!v0 || !sxy || !p) return 0;
    long flg = 0;
#if defined(__mips__)
    gte_ldv0(v0);
    gte_rtps_asm();
    gte_stsxy(sxy);
    gte_stszotz(p);
    gte_stflg((int*)&flg);
    if (flag) *flag = flg;
    return *p;
#else
    int64_t x_rot = ((int64_t)s_gte_reg_rt.m[0][0] * v0->vx +
                     (int64_t)s_gte_reg_rt.m[0][1] * v0->vy +
                     (int64_t)s_gte_reg_rt.m[0][2] * v0->vz) >> 12;
    int64_t y_rot = ((int64_t)s_gte_reg_rt.m[1][0] * v0->vx +
                     (int64_t)s_gte_reg_rt.m[1][1] * v0->vy +
                     (int64_t)s_gte_reg_rt.m[1][2] * v0->vz) >> 12;
    int64_t z_rot = ((int64_t)s_gte_reg_rt.m[2][0] * v0->vx +
                     (int64_t)s_gte_reg_rt.m[2][1] * v0->vy +
                     (int64_t)s_gte_reg_rt.m[2][2] * v0->vz) >> 12;

    int32_t x = (int32_t)(x_rot + s_gte_reg_rt.t[0]);
    int32_t y = (int32_t)(y_rot + s_gte_reg_rt.t[1]);
    int32_t z = (int32_t)(z_rot + s_gte_reg_rt.t[2]);

    long safe_z = GTE_SafeDivideSZ(z, s_gte_reg_h, &flg);
    int32_t sx = s_gte_reg_ofx + (int32_t)(((int64_t)x * s_gte_reg_h) / safe_z);
    int32_t sy = s_gte_reg_ofy + (int32_t)(((int64_t)y * s_gte_reg_h) / safe_z);

    *sxy = ((sy & 0xFFFF) << 16) | (sx & 0xFFFF);
    *p = safe_z;
    if (flag) *flag = flg;
    return safe_z;
#endif
}

long RotTransPers3(
    const SVECTOR *v0, const SVECTOR *v1, const SVECTOR *v2,
    long *sxy0, long *sxy1, long *sxy2,
    long *p, long *flag
) {
    if (!v0 || !v1 || !v2) return 0;
#if defined(__mips__)
    long flg = 0, otz = 0; /* FR7: o p pode ser nulo, como no RotTransPers */
    gte_ldv3(v0, v1, v2);
    gte_rtpt_asm();
    gte_stsxy3(sxy0, sxy1, sxy2);
    gte_avsz3();
    gte_stotz(&otz);
    gte_stflg((int*)&flg);
    if (flag) *flag = flg;
    if (p) *p = otz;
    return otz;
#else
    long p0 = 0, p1 = 0, p2 = 0;
    long f0 = 0, f1 = 0, f2 = 0;
    RotTransPers(v0, sxy0, &p0, &f0);
    RotTransPers(v1, sxy1, &p1, &f1);
    RotTransPers(v2, sxy2, &p2, &f2);
    long avg_z = (p0 + p1 + p2) / 3;
    if (p) *p = avg_z;
    if (flag) *flag = (f0 | f1 | f2);
    return avg_z;
#endif
}

/* AU2 (PS1-A02-ERR-007): o RotTrans e o NormalColor/NormalColor3 são só a imitação da GTE em C (a matriz e a luz
 * guardadas nas variáveis daqui, que no console ninguém acerta: a rotação ficava a identidade e a luz um cinza fixo).
 * No console eles não existem mais (o cabeçalho também os esconde): quem precisar chama a GTE pelo psxgte.h
 * (gte_rt, gte_ncs, gte_nct), e o compilador recusa o uso por engano. */
#if !defined(__mips__)
void RotTrans(const SVECTOR *v, VECTOR *out, long *flag) {
    if (!v || !out) return;
    int64_t x_rot = ((int64_t)s_gte_reg_rt.m[0][0] * v->vx +
                     (int64_t)s_gte_reg_rt.m[0][1] * v->vy +
                     (int64_t)s_gte_reg_rt.m[0][2] * v->vz) >> 12;
    int64_t y_rot = ((int64_t)s_gte_reg_rt.m[1][0] * v->vx +
                     (int64_t)s_gte_reg_rt.m[1][1] * v->vy +
                     (int64_t)s_gte_reg_rt.m[1][2] * v->vz) >> 12;
    int64_t z_rot = ((int64_t)s_gte_reg_rt.m[2][0] * v->vx +
                     (int64_t)s_gte_reg_rt.m[2][1] * v->vy +
                     (int64_t)s_gte_reg_rt.m[2][2] * v->vz) >> 12;

    out->vx = (int32_t)(x_rot + s_gte_reg_rt.t[0]);
    out->vy = (int32_t)(y_rot + s_gte_reg_rt.t[1]);
    out->vz = (int32_t)(z_rot + s_gte_reg_rt.t[2]);
    if (flag) *flag = 0;
}
#endif

/* ========================================================================= */
/* 3. DESCARTE DE FACES TRASEIRAS E MÉDIA DE PROFUNDIDADE (PÁGINAS 8-51+)     */
/* ========================================================================= */

long NormalClip(long sxy0, long sxy1, long sxy2) {
#if defined(__mips__)
    /* AU2 (PS1-A02-ERR-003): o NCLIP lê os pontos do SXY0..SXY2 da GTE; antes a função ignorava os argumentos e usava
     * o que tivesse sobrado do último RTPT (outro triângulo, se o chamador passasse pontos guardados). Agora carrega
     * os três pontos que recebe, como o NormalClip da Sony. */
    long mac0;
    gte_ldsxy3(sxy0, sxy1, sxy2);
    gte_nclip();
    gte_stopz(&mac0);
    return mac0;
#else
    int16_t x0 = (int16_t)(sxy0 & 0xFFFF);
    int16_t y0 = (int16_t)((sxy0 >> 16) & 0xFFFF);
    int16_t x1 = (int16_t)(sxy1 & 0xFFFF);
    int16_t y1 = (int16_t)((sxy1 >> 16) & 0xFFFF);
    int16_t x2 = (int16_t)(sxy2 & 0xFFFF);
    int16_t y2 = (int16_t)((sxy2 >> 16) & 0xFFFF);
    return (long)((x1 - x0) * (y2 - y0) - (y1 - y0) * (x2 - x0));
#endif
}

long AverageZ3(long sz0, long sz1, long sz2) {
    return (sz0 + sz1 + sz2) / 3;
}

long AverageZ4(long sz0, long sz1, long sz2, long sz3) {
    return (sz0 + sz1 + sz2 + sz3) / 4;
}

/* ========================================================================= */
/* 4. ILUMINAÇÃO GOURAUD E DEPTH CUEING ANALÍTICO (PÁGINAS 8-70 A 8-110)      */
/* ========================================================================= */

#if !defined(__mips__) /* AU2 (PS1-A02-ERR-007): só a imitação no PC */
static void CalculateLightColor(const SVECTOR *n, CVECTOR *out) {
    int32_t i0 = ((int32_t)s_gte_reg_llm.m[0][0] * n->vx +
                  (int32_t)s_gte_reg_llm.m[0][1] * n->vy +
                  (int32_t)s_gte_reg_llm.m[0][2] * n->vz) >> 12;
    int32_t i1 = ((int32_t)s_gte_reg_llm.m[1][0] * n->vx +
                  (int32_t)s_gte_reg_llm.m[1][1] * n->vy +
                  (int32_t)s_gte_reg_llm.m[1][2] * n->vz) >> 12;
    int32_t i2 = ((int32_t)s_gte_reg_llm.m[2][0] * n->vx +
                  (int32_t)s_gte_reg_llm.m[2][1] * n->vy +
                  (int32_t)s_gte_reg_llm.m[2][2] * n->vz) >> 12;

    int32_t r = s_gte_reg_bk[0] + i0;
    int32_t g = s_gte_reg_bk[1] + i1;
    int32_t b = s_gte_reg_bk[2] + i2;

    out->r = (uint8_t)(r < 0 ? 0 : (r > 255 ? 255 : r));
    out->g = (uint8_t)(g < 0 ? 0 : (g > 255 ? 255 : g));
    out->b = (uint8_t)(b < 0 ? 0 : (b > 255 ? 255 : b));
}

void NormalColor(const SVECTOR *n0, CVECTOR *v0) {
    if (!n0 || !v0) return;
    CalculateLightColor(n0, v0);
}

void NormalColor3(
    const SVECTOR *n0, const SVECTOR *n1, const SVECTOR *n2,
    CVECTOR *v0, CVECTOR *v1, CVECTOR *v2
) {
    if (n0 && v0) CalculateLightColor(n0, v0);
    if (n1 && v1) CalculateLightColor(n1, v1);
    if (n2 && v2) CalculateLightColor(n2, v2);
}
#endif

/* Neblina: ver atmosphere.c (GTE real; DT-61). */

/* ========================================================================= */
/* 5. ÁLGEBRA LINEAR E CÂMARA LOOKAT (PÁGINAS 8-115 A 8-160+)                */
/* ========================================================================= */

__attribute__((weak))
MATRIX *CompMatrix(MATRIX *m0, MATRIX *m1, MATRIX *m2) {
    if (!m0 || !m1 || !m2) return NULL;
    MATRIX temp;
    for (int i = 0; i < 3; ++i) {
        for (int j = 0; j < 3; ++j) {
            int32_t sum = 0;
            for (int k = 0; k < 3; ++k) {
                sum += ((int32_t)m0->m[i][k] * m1->m[k][j]) >> 12;
            }
            temp.m[i][j] = (int16_t)sum;
        }
    }
    for (int i = 0; i < 3; ++i) {
        int64_t t_rot = ((int64_t)m0->m[i][0] * m1->t[0] +
                         (int64_t)m0->m[i][1] * m1->t[1] +
                         (int64_t)m0->m[i][2] * m1->t[2]) >> 12;
        temp.t[i] = (int32_t)(t_rot + m0->t[i]);
    }
    *m2 = temp;
    return m2;
}

/* AU2 (16/11/2026, PS1-A02-ERR-001/002): saíram daqui o MulMatrix0 e o RotMatrix "weak" e o seno FastSinQ12. O seno
 * estava errado (FastSinQ12(1024), 90 graus, dava 1344 em vez de 4096: o polinômio descia >> 12 onde precisava de
 * >> 10; erro de até 2791 de 4096, medido no PC), o RotMatrix daqui montava Z·Y·X (o do SDK é X·Y·Z) e o MulMatrix0
 * somava a translação (o da Sony e o do SDK, só a rotação). Os três nunca entravam no binário: o psxgte_matrix.c e o
 * psxgte_matrix_ops.s do SDK, que todos os builds ligam, têm as versões fortes, que ganham das "weak". Ficavam como
 * armadilha: um build sem o SDK da matriz giraria tudo errado em silêncio. Agora, sem o SDK, o link falha. */

static int32_t IntSqrt(int64_t val) {
    if (val <= 0) return 0;
    int64_t res = 0;
    /* FR7 (21/11/2026, a revisão dos agy): a maior potência de 4 que cabe no int64 (era 1 << 30: errava a raiz a partir
     * de 2^32, como a soma dos quadrados de uma distância de uns 64 m) */
    int64_t bit = 1LL << 62;
    while (bit > val) bit >>= 2;
    while (bit != 0) {
        if (val >= res + bit) {
            val -= res + bit;
            res = (res >> 1) + bit;
        } else {
            res >>= 1;
        }
        bit >>= 2;
    }
    return (int32_t)res;
}

void GTE_SetLookAtMatrix(const VECTOR *eye, const VECTOR *target, long roll_q12, MATRIX *out_view) {
    if (!eye || !target || !out_view) return;
    (void)roll_q12;

    int32_t fx = target->vx - eye->vx;
    int32_t fy = target->vy - eye->vy;
    int32_t fz = target->vz - eye->vz;
    int64_t flen = IntSqrt((int64_t)fx * fx + (int64_t)fy * fy + (int64_t)fz * fz);
    if (flen <= 0) flen = 1;

    fx = (int32_t)(((int64_t)fx * 4096) / flen);
    fy = (int32_t)(((int64_t)fy * 4096) / flen);
    fz = (int32_t)(((int64_t)fz * 4096) / flen);

    int32_t up_x = 0, up_y = 4096, up_z = 0;
    int32_t rx = ((int32_t)up_y * fz - up_z * fy) >> 12;
    int32_t ry = ((int32_t)up_z * fx - up_x * fz) >> 12;
    int32_t rz = ((int32_t)up_x * fy - up_y * fx) >> 12;
    int64_t rlen = IntSqrt((int64_t)rx * rx + (int64_t)ry * ry + (int64_t)rz * rz);
    if (rlen <= 0) rlen = 1;
    rx = (int32_t)(((int64_t)rx * 4096) / rlen);
    ry = (int32_t)(((int64_t)ry * 4096) / rlen);
    rz = (int32_t)(((int64_t)rz * 4096) / rlen);

    int32_t ux = ((int32_t)fy * rz - fz * ry) >> 12;
    int32_t uy = ((int32_t)fz * rx - fx * rz) >> 12;
    int32_t uz = ((int32_t)fx * ry - fy * rx) >> 12;

    out_view->m[0][0] = (int16_t)rx; out_view->m[0][1] = (int16_t)ry; out_view->m[0][2] = (int16_t)rz;
    out_view->m[1][0] = (int16_t)ux; out_view->m[1][1] = (int16_t)uy; out_view->m[1][2] = (int16_t)uz;
    out_view->m[2][0] = (int16_t)fx; out_view->m[2][1] = (int16_t)fy; out_view->m[2][2] = (int16_t)fz;

    out_view->t[0] = (int32_t)(-((int64_t)rx * eye->vx + (int64_t)ry * eye->vy + (int64_t)rz * eye->vz) >> 12);
    out_view->t[1] = (int32_t)(-((int64_t)ux * eye->vx + (int64_t)uy * eye->vy + (int64_t)uz * eye->vz) >> 12);
    out_view->t[2] = (int32_t)(-((int64_t)fx * eye->vx + (int64_t)fy * eye->vy + (int64_t)fz * eye->vz) >> 12);

    s_gte_reg_rt = *out_view;
}
