#include "simd.h"

#include <stdio.h>
#include <math3d.h>

/* As 8 pontas da caixa (mn, mx) vezes a matriz m (o vetor em linha do libmath3d) em h (8 x 4 floats). */
static void Simd_Pontas(const float *m, const float *mn, const float *mx, float h[8][4])
{
    /* a conta é linear: h(ponta) = M*mn + bx*dX + by*dY + bz*dZ, com dX = (mx.x - mn.x) * linha0 etc. Na VU0: a 1ª ponta
     * (4 instruções) e os 3 passos (3), depois as 7 outras só com somas, tudo nos registradores */
    static float e[2][4] __attribute__((aligned(16)));
    e[0][0] = mn[0], e[0][1] = mn[1], e[0][2] = mn[2], e[0][3] = 1.0f;
    e[1][0] = mx[0] - mn[0], e[1][1] = mx[1] - mn[1], e[1][2] = mx[2] - mn[2], e[1][3] = 0.0f;
    __asm__ __volatile__(
        "lqc2 $vf1, 0x00(%0)\n"
        "lqc2 $vf2, 0x10(%0)\n"
        "lqc2 $vf3, 0x20(%0)\n"
        "lqc2 $vf4, 0x30(%0)\n"
        "lqc2 $vf5, 0x00(%1)\n"          /* mn */
        "lqc2 $vf6, 0x10(%1)\n"          /* mx - mn */
        "vmulax.xyzw $ACC, $vf1, $vf5x\n"
        "vmadday.xyzw $ACC, $vf2, $vf5y\n"
        "vmaddaz.xyzw $ACC, $vf3, $vf5z\n"
        "vmaddw.xyzw $vf7, $vf4, $vf5w\n"  /* h0 = a ponta 0 */
        "vmulx.xyzw $vf8, $vf1, $vf6x\n"   /* dX */
        "vmuly.xyzw $vf9, $vf2, $vf6y\n"   /* dY */
        "vmulz.xyzw $vf10, $vf3, $vf6z\n"  /* dZ */
        "vadd.xyzw $vf11, $vf7, $vf8\n"    /* 1: x */
        "vadd.xyzw $vf12, $vf7, $vf9\n"    /* 2: y */
        "vadd.xyzw $vf13, $vf11, $vf9\n"   /* 3: x y */
        "vadd.xyzw $vf14, $vf7, $vf10\n"   /* 4: z */
        "vadd.xyzw $vf15, $vf11, $vf10\n"  /* 5: x z */
        "vadd.xyzw $vf16, $vf12, $vf10\n"  /* 6: y z */
        "vadd.xyzw $vf17, $vf13, $vf10\n"  /* 7: x y z */
        "sqc2 $vf7, 0x00(%2)\n"
        "sqc2 $vf11, 0x10(%2)\n"
        "sqc2 $vf12, 0x20(%2)\n"
        "sqc2 $vf13, 0x30(%2)\n"
        "sqc2 $vf14, 0x40(%2)\n"
        "sqc2 $vf15, 0x50(%2)\n"
        "sqc2 $vf16, 0x60(%2)\n"
        "sqc2 $vf17, 0x70(%2)\n"
        : : "r"(m), "r"(e), "r"(h) : "memory");
}

int Simd_CaixaFora(const float *m, const float *mn, const float *mx)
{
    float h[8][4] __attribute__((aligned(16)));
    Simd_Pontas(m, mn, mx, h);
    int todos = 0x1F;
    for (int c = 0; c < 8; c++) {
        int k = (h[c][3] <= 0.0f ? 1 : 0) | (h[c][0] > h[c][3] ? 2 : 0) | (h[c][0] < -h[c][3] ? 4 : 0) | (h[c][1] > h[c][3] ? 8 : 0) |
                (h[c][1] < -h[c][3] ? 16 : 0);
        todos &= k;
    }
    return todos != 0;
}

int Simd_CaixaDentro(const float *m, const float *mn, const float *mx, float limite)
{
    float h[8][4] __attribute__((aligned(16)));
    Simd_Pontas(m, mn, mx, h);
    for (int c = 0; c < 8; c++) {
        float w = h[c][3] * limite;
        if (h[c][3] <= 0.0f || h[c][0] > w || h[c][0] < -w || h[c][1] > w || h[c][1] < -w || h[c][2] > w || h[c][2] < -w) return 0;
    }
    return 1;
}

void Simd_SomarSat16(short *dst, const short *src, int n)
{
    int i = 0;
    /* 8 amostras por volta: lq/lq/paddsh/sq (os registradores de 128 bits do R5900) */
    for (; i + 8 <= n; i += 8) {
        __asm__ __volatile__(
            "lq $8, 0(%0)\n"
            "lq $9, 0(%1)\n"
            "paddsh $8, $8, $9\n"
            "sq $8, 0(%0)\n"
            : : "r"(dst + i), "r"(src + i) : "$8", "$9", "memory");
    }
    for (; i < n; i++) {
        int s = dst[i] + src[i];
        dst[i] = (short)(s > 32767 ? 32767 : (s < -32768 ? -32768 : s));
    }
}

/* ------------------------------------------------------------------ o teste */
static u32 Ciclos(void)
{
    u32 c;
    __asm__ __volatile__("mfc0 %0, $9" : "=r"(c));
    return c;
}

static u32 s_semente = 12345;
static float Aleatorio(float a, float b)
{
    s_semente = s_semente * 1103515245u + 12345u;
    return a + (b - a) * (float)((s_semente >> 8) & 0xFFFF) / 65535.0f;
}

/* a conta de referência: a do mundo.c, ponto a ponto pelo vector_apply */
static int ForaRef(MATRIX m, const float *mn, const float *mx)
{
    int todos = 0x1F;
    for (int c = 0; c < 8; c++) {
        VECTOR v = { (c & 1) ? mx[0] : mn[0], (c & 2) ? mx[1] : mn[1], (c & 4) ? mx[2] : mn[2], 1.0f }, h;
        vector_apply(h, v, m);
        int k = (h[3] <= 0.0f ? 1 : 0) | (h[0] > h[3] ? 2 : 0) | (h[0] < -h[3] ? 4 : 0) | (h[1] > h[3] ? 8 : 0) | (h[1] < -h[3] ? 16 : 0);
        todos &= k;
    }
    return todos != 0;
}

static int DentroRef(MATRIX m, const float *mn, const float *mx, float limite)
{
    for (int c = 0; c < 8; c++) {
        VECTOR v = { (c & 1) ? mx[0] : mn[0], (c & 2) ? mx[1] : mn[1], (c & 4) ? mx[2] : mn[2], 1.0f }, h;
        vector_apply(h, v, m);
        float w = h[3] * limite;
        if (h[3] <= 0.0f || h[0] > w || h[0] < -w || h[1] > w || h[1] < -w || h[2] > w || h[2] < -w) return 0;
    }
    return 1;
}

int Simd_Teste(char *msg, int max)
{
    /* uma câmera de verdade: a 10 m da origem, a projeção de 640x448 do jogo */
    MATRIX wv, vs, ls, lw;
    VECTOR cam = { 0, 2, -10, 1 }, rot = { 0.1f, 0.3f, 0, 1 }, zero = { 0, 0, 0, 1 };
    create_world_view(wv, cam, rot);
    create_view_screen(vs, 512.0f / 448.0f, -3.0f, 3.0f, -3.0f * 448.0f / 640.0f, 3.0f * 448.0f / 640.0f, 1.0f, 2000.0f);
    create_local_world(lw, zero, zero);
    create_local_screen(ls, lw, wv, vs);
    static float mns[2000][3], mxs[2000][3];
    for (int k = 0; k < 2000; k++)
        for (int e = 0; e < 3; e++) {
            float c = Aleatorio(-40.0f, 40.0f), r = Aleatorio(0.1f, 4.0f);
            mns[k][e] = c - r;
            mxs[k][e] = c + r;
        }
    int dif = 0, fora = 0, dentro = 0;
    int ref_f[2000], ref_d[2000];
    u32 t0 = Ciclos();
    for (int k = 0; k < 2000; k++) {
        ref_f[k] = ForaRef(ls, mns[k], mxs[k]);
        ref_d[k] = DentroRef(ls, mns[k], mxs[k], 0.99f);
    }
    u32 t1 = Ciclos();
    for (int k = 0; k < 2000; k++) {
        int f = Simd_CaixaFora(ls, mns[k], mxs[k]), d = Simd_CaixaDentro(ls, mns[k], mxs[k], 0.99f);
        dif += (f != ref_f[k]) + (d != ref_d[k]);
        fora += f;
        dentro += d;
    }
    u32 t2 = Ciclos();
    /* a soma de PCM: valores perto das pontas para a saturação aparecer nas duas */
    static short a[1000] __attribute__((aligned(16))), b[1000] __attribute__((aligned(16))), ref[1000];
    for (int i = 0; i < 1000; i++) {
        a[i] = (short)Aleatorio(-32768.0f, 32767.0f);
        b[i] = (short)Aleatorio(-32768.0f, 32767.0f);
        int s = a[i] + b[i];
        ref[i] = (short)(s > 32767 ? 32767 : (s < -32768 ? -32768 : s));
    }
    int sat_cima = 0, sat_baixo = 0;
    for (int i = 0; i < 1000; i++) {
        sat_cima += ref[i] == 32767;
        sat_baixo += ref[i] == -32768;
    }
    static short c[1000] __attribute__((aligned(16)));
    for (int i = 0; i < 1000; i++) c[i] = a[i];
    u32 tc0 = Ciclos();
    for (int i = 0; i < 1000; i++) {
        int s = c[i] + b[i];
        c[i] = (short)(s > 32767 ? 32767 : (s < -32768 ? -32768 : s));
    }
    u32 tc1 = Ciclos();
    u32 t3 = Ciclos();
    Simd_SomarSat16(a, b, 1000);
    u32 t4 = Ciclos();
    int dif_pcm = 0;
    for (int i = 0; i < 1000; i++) dif_pcm += a[i] != ref[i];
    int ok = dif == 0 && fora > 0 && dentro > 0 && fora + dentro < 2000 && dif_pcm == 0 && sat_cima > 0 && sat_baixo > 0;
    snprintf(msg, (size_t)max, "2000 caixas: %d fora, %d dentro, %d diferencas; %u ciclos pelo libmath3d e %u pela VU0 em bloco; PCM: 1000 somas pela MMI, %d diferencas (%d e %d saturadas), %u ciclos (em C %u)",
             fora, dentro, dif, (unsigned)(t1 - t0), (unsigned)(t2 - t1), dif_pcm, sat_cima, sat_baixo, (unsigned)(t4 - t3), (unsigned)(tc1 - tc0));
    return ok;
}
