#include "fantasma.h"

#include <stdio.h>

#define PI2 6.2831853f

void Fantasma_Limpar(FantasmaFita *f, FantasmaChave *chaves, unsigned max)
{
    f->k = chaves;
    f->max = max;
    f->n = 0;
}

int Fantasma_Gravar(FantasmaFita *f, unsigned quadro, float x, float y, float z, float giro)
{
    if (quadro % FANTASMA_PASSO) return 1;
    if (f->n >= f->max) return 0;
    FantasmaChave *k = &f->k[f->n++];
    k->x = x;
    k->y = y;
    k->z = z;
    k->giro = giro;
    return 1;
}

int Fantasma_Posicao(const FantasmaFita *f, unsigned quadro, float *x, float *y, float *z, float *giro)
{
    if (f->n == 0) return 0;
    unsigned i = quadro / FANTASMA_PASSO;
    float t = (float)(quadro % FANTASMA_PASSO) / (float)FANTASMA_PASSO;
    int ok = 1;
    if (i + 1 >= f->n) {
        i = f->n - 1;
        ok = quadro <= i * FANTASMA_PASSO;
        t = 0.0f;
    }
    const FantasmaChave *a = &f->k[i], *b = t > 0.0f ? &f->k[i + 1] : a;
    *x = a->x + (b->x - a->x) * t;
    *y = a->y + (b->y - a->y) * t;
    *z = a->z + (b->z - a->z) * t;
    float d = b->giro - a->giro; /* o caminho mais curto */
    while (d > PI2 * 0.5f) d -= PI2;
    while (d < -PI2 * 0.5f) d += PI2;
    *giro = a->giro + d * t;
    return ok;
}

static float Abs(float v) { return v < 0.0f ? -v : v; }

int Fantasma_Teste(char *msg, int max)
{
    FantasmaChave chaves[16];
    FantasmaFita f;
    Fantasma_Limpar(&f, chaves, 16);
    /* 100 quadros: anda 0,05 m por quadro em x, sobe em y, z parado; o giro de 3,0 rad passando o pi (de 3,0 a 3,4) */
    for (unsigned q = 0; q < 100; q++) {
        float g = 3.0f + 0.004f * (float)q;
        if (g > PI2 * 0.5f) g -= PI2;
        Fantasma_Gravar(&f, q, 0.05f * (float)q, 0.01f * (float)q, 2.0f, g);
    }
    float x, y, z, g;
    int erros = 0;
    for (unsigned q = 0; q <= 96; q++) {
        int ok = Fantasma_Posicao(&f, q, &x, &y, &z, &g);
        float ge = 3.0f + 0.004f * (float)q, dg = g - ge;
        while (dg > PI2 * 0.5f) dg -= PI2;
        while (dg < -PI2 * 0.5f) dg += PI2;
        if (!ok || Abs(x - 0.05f * (float)q) > 0.001f || Abs(y - 0.01f * (float)q) > 0.001f || Abs(z - 2.0f) > 0.001f ||
            Abs(dg) > 0.001f)
            erros++;
    }
    int fim = Fantasma_Posicao(&f, 500, &x, &y, &z, &g);
    int parado = !fim && Abs(x - 4.8f) < 0.001f;
    snprintf(msg, (size_t)max, "%u chaves de 100 quadros, %d posicoes erradas em 97 (o giro passando o pi); depois do fim parado em x=%.3f %s",
             f.n, erros, (double)x, parado ? "sim" : "NAO");
    return f.n == 13 && erros == 0 && parado;
}

float Fantasma_TvFov(float distancia)
{
    if (distancia <= TV_PERTO) return 75.0f;
    if (distancia >= TV_LONGE) return 25.0f;
    return 75.0f - 50.0f * (distancia - TV_PERTO) / (TV_LONGE - TV_PERTO);
}

int Fantasma_TvEscolher(const float (*cams)[3], int n, const float *alvo, float *dist)
{
    int melhor = -1;
    float d2m = 0.0f;
    for (int i = 0; i < n; i++) {
        float d2 = 0.0f;
        for (int e = 0; e < 3; e++) d2 += (cams[i][e] - alvo[e]) * (cams[i][e] - alvo[e]);
        if (melhor < 0 || d2 < d2m) {
            melhor = i;
            d2m = d2;
        }
    }
    if (dist) {
        /* a raiz pelo Newton (sem a libm no teste do PC): 8 passos bastam de 1 a 1000 m */
        float r = d2m > 1.0f ? d2m * 0.5f : 1.0f;
        for (int k = 0; k < 16 && d2m > 0.0f; k++) r = 0.5f * (r + d2m / r);
        *dist = d2m > 0.0f ? r : 0.0f;
    }
    return melhor;
}

int Fantasma_TesteTv(char *msg, int max)
{
    /* duas câmeras: a 0 em (0, 3, 0) e a 1 em (40, 3, 0); o alvo a 2 m da 0 (perto: 75 graus) e depois a 13,5 m da 1
     * (o meio do caminho entre 3 e 24 m: 50 graus) */
    static const float cams[2][3] = { { 0.0f, 3.0f, 0.0f }, { 40.0f, 3.0f, 0.0f } };
    const float a1[3] = { 0.0f, 3.0f, 2.0f }, a2[3] = { 26.5f, 3.0f, 0.0f };
    float d1 = 0.0f, d2 = 0.0f;
    int c1 = Fantasma_TvEscolher(cams, 2, a1, &d1), c2 = Fantasma_TvEscolher(cams, 2, a2, &d2);
    float f1 = Fantasma_TvFov(d1), f2 = Fantasma_TvFov(d2), f3 = Fantasma_TvFov(30.0f);
    snprintf(msg, (size_t)max, "a 2 m: camera %d, %.1f graus (75); a 13,5 m: camera %d, %.1f graus (50); a 30 m: %.1f (25)", c1, (double)f1, c2,
             (double)f2, (double)f3);
    return c1 == 0 && c2 == 1 && Abs(d1 - 2.0f) < 0.01f && Abs(d2 - 13.5f) < 0.01f && Abs(f1 - 75.0f) < 0.01f && Abs(f2 - 50.0f) < 0.05f &&
           Abs(f3 - 25.0f) < 0.01f;
}
