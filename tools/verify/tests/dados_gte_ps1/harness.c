/*
 * AU2 (16/11/2026): o teste da matemática fixa e da GTE do PS1 no PC.
 *
 * O test_gte_ps1.py compila este arquivo com o gcc -m32 junto com o math_fix.h e o ps1_libgte.c de verdade (no PC, o
 * ps1_libgte.c usa a imitação da GTE em C) e o psxgte_isin.c do SDK. Confere contra a conta em double do PC:
 *   - o isin/icos do SDK (o seno da engine): o erro máximo medido em 16/11 é de 12 unidades de Q12 (0,3%); os pontos
 *     exatos (0, 90, 180, 270 graus) e a simetria;
 *   - o math_fix.h: o Fix12_Lerp nas pontas da faixa (PS1-A02-ERR-004), o Fix12_Abs/Fix16_Abs no menor valor
 *     (PS1-A02-ERR-005), o Fix16_Mul/Div, o Fix12_InvSqrt e o Dist3_Octagonal nos limites que o comentário promete;
 *   - o CompMatrix (o produto de matrizes que os personagens e as salas usam) contra a conta exata;
 *   - o NormalClip e o GTE_SafeDivideSZ da imitação (PS1-A02-ERR-003 e ERR-006).
 * Cada falha sai numa linha "FALHA ..."; o código de saída é o número de falhas (até 255).
 */
#include <math.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "ps1_libgte.h"
#include "math_fix.h"

static int falhas = 0;
static int conferidos = 0;

static void confere(int ok, const char *fmt, long a, long b)
{
    conferidos++;
    if (!ok) {
        falhas++;
        printf("FALHA ");
        printf(fmt, a, b);
        printf("\n");
    }
}

static long arred(double v) { return (long)lround(v); }

static void testa_seno(void)
{
    int a, maior = 0;
    for (a = -8192; a < 8192; a++) {
        long certo = arred(sin(a * 2.0 * M_PI / 4096.0) * 4096.0);
        long e = labs((long)isin(a) - certo);
        if (e > maior) maior = (int)e;
        long ec = labs((long)icos(a) - arred(cos(a * 2.0 * M_PI / 4096.0) * 4096.0));
        if (ec > maior) maior = (int)ec;
        /* a simetria: sin(-a) = -sin(a) */
        if (isin(-a) != -isin(a)) confere(0, "isin(-%ld) != -isin(%ld)", a, a);
    }
    confere(maior <= 12, "isin/icos: erro maximo %ld (o medido em 16/11 e 12; limite %ld)", maior, 12);
    confere(isin(0) == 0 && isin(1024) == 4096 && isin(2048) == 0 && isin(3072) == -4096,
        "isin nos pontos exatos (%ld, %ld)", isin(1024), isin(3072));
    confere(icos(0) == 4096 && icos(2048) == -4096, "icos nos pontos exatos (%ld, %ld)", icos(0), icos(2048));
    /* o Fix12_Sin/Cos dão a volta em 4096 */
    confere(Fix12_Sin(4096 + 1024) == 4096 && Fix12_Cos(8192) == 4096, "Fix12_Sin/Cos na volta (%ld, %ld)",
        Fix12_Sin(4096 + 1024), Fix12_Cos(8192));
}

static void testa_math_fix(void)
{
    /* PS1-A02-ERR-004: o Fix12_Lerp com a distância (b - a) maior que o int16 */
    static const int16_t pares[][2] = { { -30000, 30000 }, { 30000, -30000 }, { -32768, 32767 }, { 100, 200 }, { 0, 0 } };
    static const int16_t ts[] = { 0, 1024, 2048, 3072, 4096 };
    size_t i, j;
    for (i = 0; i < sizeof(pares) / sizeof(pares[0]); i++) {
        for (j = 0; j < sizeof(ts) / sizeof(ts[0]); j++) {
            int16_t a = pares[i][0], b = pares[i][1];
            double certo = a + (double)(b - a) * ts[j] / 4096.0;
            long r = Fix12_Lerp(a, b, ts[j]);
            confere(fabs(r - certo) <= 1.0, "Fix12_Lerp: saiu %ld, o certo e %ld", r, arred(certo));
        }
    }
    /* PS1-A02-ERR-005: o valor absoluto do menor número não cabe; satura no maior */
    confere(Fix12_Abs(-32768) == 32767, "Fix12_Abs(-32768) = %ld (o certo e %ld)", Fix12_Abs(-32768), 32767);
    confere(Fix16_Abs(INT32_MIN) == INT32_MAX, "Fix16_Abs(INT32_MIN) = %ld (o certo e %ld)", Fix16_Abs(INT32_MIN), INT32_MAX);
    confere(Fix12_Abs(-5) == 5 && Fix16_Abs(-70000) == 70000, "Fix_Abs simples (%ld, %ld)", Fix12_Abs(-5), Fix16_Abs(-70000));

    /* o Fix16_Mul/Div contra o double, nas duas faixas do Div (a < 2^15 e a maior) */
    static const int32_t vs[] = { 1, -1, 65536, -65536, 32767, 32768, 100000, -100000, 3 << 20, -(5 << 20) };
    for (i = 0; i < sizeof(vs) / sizeof(vs[0]); i++) {
        for (j = 0; j < sizeof(vs) / sizeof(vs[0]); j++) {
            double m = (double)vs[i] * vs[j] / 65536.0;
            if (fabs(m) < 2147483647.0) {
                long r = Fix16_Mul(vs[i], vs[j]);
                confere(fabs(r - floor(m)) <= 1.0, "Fix16_Mul: saiu %ld, o certo e %ld", r, (long)floor(m));
            }
            double d = (double)vs[i] * 65536.0 / vs[j];
            if (fabs(d) < 2147483647.0) {
                long r = Fix16_Div(vs[i], vs[j]);
                confere(fabs(r - trunc(d)) <= 1.0, "Fix16_Div: saiu %ld, o certo e %ld", r, (long)trunc(d));
            }
        }
    }
    confere(Fix16_Div(5, 0) == 0, "Fix16_Div por zero = %ld (%ld)", Fix16_Div(5, 0), 0);

    /* o Fix12_InvSqrt: até 1 unidade de Q12 de erro em toda a faixa que o comentário promete (65 a 2^24) */
    {
        uint32_t x;
        long pior = 0;
        for (x = 65; x < (1u << 24); x += (x < 70000 ? 1 : x / 997)) {
            double certo = 4096.0 / sqrt(x / 4096.0);
            if (certo > 32767.0) certo = 32767.0;
            long e = labs((long)Fix12_InvSqrt(x) - arred(certo));
            if (e > pior) pior = e;
        }
        confere(pior <= 1, "Fix12_InvSqrt: erro maximo %ld unidades de Q12 (limite %ld)", pior, 1);
        confere(Fix12_InvSqrt(4096) == 4096 && Fix12_InvSqrt(10) == 32767, "Fix12_InvSqrt(4096) = %ld, (10) = %ld",
            Fix12_InvSqrt(4096), Fix12_InvSqrt(10));
    }

    /* o Dist3_Octagonal: o erro até 8,7% que o comentário promete */
    {
        double pior = 0;
        int x, y, z;
        for (x = -1000; x <= 1000; x += 37)
            for (y = -1000; y <= 1000; y += 41)
                for (z = -1000; z <= 1000; z += 43) {
                    double certo = sqrt((double)x * x + (double)y * y + (double)z * z);
                    if (certo < 50) continue;
                    double e = fabs(Dist3_Octagonal(x, y, z) - certo) / certo;
                    if (e > pior) pior = e;
                }
        confere(pior <= 0.087, "Dist3_Octagonal: erro %ld por mil (limite %ld)", arred(pior * 1000), 87);
    }

    /* o Dot e o Cross em Q12 (até 3 unidades de arredondamento, como o comentário diz) */
    {
        Vec3Q12 a = { 4096, 0, 0, 0 }, b = { 0, 4096, 0, 0 }, c = { 2896, 2896, 0, 0 };
        Vec3Q12 r = Vec3Q12_Cross(&a, &b);
        confere(r.x == 0 && r.y == 0 && r.z == 4096, "Cross(x, y).z = %ld (o certo e %ld)", r.z, 4096);
        long d = Vec3Q12_Dot(&a, &c);
        confere(labs(d - 2896) <= 3, "Dot = %ld (o certo e %ld)", d, 2896);
    }
}

/* a rotação de referência: RotMatrix do SDK é X·Y·Z (psxgte_matrix.c) */
static void rot_ref(double ax, double ay, double az, double m[3][3])
{
    double sx = sin(ax), cx = cos(ax), sy = sin(ay), cy = cos(ay), sz = sin(az), cz = cos(az);
    double X[3][3] = { { 1, 0, 0 }, { 0, cx, -sx }, { 0, sx, cx } };
    double Y[3][3] = { { cy, 0, sy }, { 0, 1, 0 }, { -sy, 0, cy } };
    double Z[3][3] = { { cz, -sz, 0 }, { sz, cz, 0 }, { 0, 0, 1 } };
    double t[3][3];
    int i, j, k;
    for (i = 0; i < 3; i++)
        for (j = 0; j < 3; j++) {
            t[i][j] = 0;
            for (k = 0; k < 3; k++) t[i][j] += X[i][k] * Y[k][j];
        }
    for (i = 0; i < 3; i++)
        for (j = 0; j < 3; j++) {
            m[i][j] = 0;
            for (k = 0; k < 3; k++) m[i][j] += t[i][k] * Z[k][j];
        }
}

static void testa_compmatrix(void)
{
    /* duas rotações quaisquer (em Q12) com translação; o CompMatrix contra a conta exata em double */
    static const int ang[][3] = { { 0, 0, 0 }, { 300, 1200, -700 }, { 2048, 1024, 512 }, { -1500, 333, 4000 } };
    size_t p, q;
    for (p = 0; p < sizeof(ang) / sizeof(ang[0]); p++) {
        for (q = 0; q < sizeof(ang) / sizeof(ang[0]); q++) {
            double ra[3][3], rb[3][3];
            MATRIX a, b, c;
            int i, j, k;
            rot_ref(ang[p][0] * 2 * M_PI / 4096, ang[p][1] * 2 * M_PI / 4096, ang[p][2] * 2 * M_PI / 4096, ra);
            rot_ref(ang[q][0] * 2 * M_PI / 4096, ang[q][1] * 2 * M_PI / 4096, ang[q][2] * 2 * M_PI / 4096, rb);
            for (i = 0; i < 3; i++)
                for (j = 0; j < 3; j++) {
                    a.m[i][j] = (int16_t)arred(ra[i][j] * 4096);
                    b.m[i][j] = (int16_t)arred(rb[i][j] * 4096);
                }
            a.t[0] = 1000; a.t[1] = -2000; a.t[2] = 30000;
            b.t[0] = -500; b.t[1] = 700; b.t[2] = 12345;
            CompMatrix(&a, &b, &c);
            for (i = 0; i < 3; i++) {
                for (j = 0; j < 3; j++) {
                    double certo = 0;
                    for (k = 0; k < 3; k++) certo += (double)a.m[i][k] * b.m[k][j] / 4096.0;
                    confere(fabs(c.m[i][j] - certo) <= 3.0, "CompMatrix m: saiu %ld, o certo e %ld", c.m[i][j], arred(certo));
                }
                double t = a.t[i];
                for (k = 0; k < 3; k++) t += (double)a.m[i][k] * b.t[k] / 4096.0;
                confere(fabs(c.t[i] - t) <= 1.0, "CompMatrix t: saiu %ld, o certo e %ld", c.t[i], arred(t));
            }
        }
    }
}

static void testa_imitacao(void)
{
    /* o NormalClip: o sinal do produto vetorial 2D dos pontos que recebe */
    long a = (0 << 16) | 0, b = (0 << 16) | 10, c = (10 << 16) | 0; /* (0,0), (10,0), (0,10) */
    long n1 = NormalClip(a, b, c), n2 = NormalClip(a, c, b);
    confere(n1 == 100 && n2 == -100, "NormalClip: %ld e %ld (o certo e 100 e -100)", n1, n2);

    /* PS1-A02-ERR-006: a GTE marca o estouro da divisão quando H >= 2·SZ3, no bit 17 do FLAG (e o 31, o resumo) */
    long flag = 0;
    long sz = GTE_SafeDivideSZ(160, 320, &flag); /* H = 2·SZ: estoura */
    confere(flag == (long)(GTE_FLAG_DIV_OVERFLOW | GTE_FLAG_ERROR) && sz == 160, "SafeDivideSZ(160, 320): flag %lx, sz %ld",
        flag, sz);
    flag = 0;
    GTE_SafeDivideSZ(161, 320, &flag);
    confere(flag == 0, "SafeDivideSZ(161, 320): flag %lx (o certo e %ld)", flag, 0);
    confere(GTE_FLAG_DIV_OVERFLOW == (1u << 17), "GTE_FLAG_DIV_OVERFLOW = %lx (o bit 17 = %lx)",
        (long)GTE_FLAG_DIV_OVERFLOW, (long)(1u << 17));
}

int main(void)
{
    testa_seno();
    testa_math_fix();
    testa_compmatrix();
    testa_imitacao();
    printf("CONFERIDOS %d FALHAS %d\n", conferidos, falhas);
    return falhas > 255 ? 255 : falhas;
}
