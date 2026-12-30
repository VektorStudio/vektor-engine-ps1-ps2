#include "fantasma.h"

#include <stddef.h>
#include <stdio.h>

void Fantasma_Limpar(FantasmaFita *f, FantasmaChave *chaves, uint32_t max) {
    f->k = chaves;
    f->max = max;
    f->n = 0;
}

int Fantasma_Gravar(FantasmaFita *f, uint32_t quadro, int32_t x, int32_t y, int32_t z, int giro) {
    if (quadro % FANTASMA_PASSO) return 1;
    if (f->n >= f->max) return 0;
    FantasmaChave *k = &f->k[f->n++];
    k->x = x;
    k->y = y;
    k->z = z;
    k->giro = (int16_t)(giro & 4095);
    k->pad = 0;
    return 1;
}

static int32_t Mistura(int32_t a, int32_t b, int32_t t) { return a + (int32_t)(((int64_t)(b - a) * t) / FANTASMA_PASSO); }

int Fantasma_Posicao(const FantasmaFita *f, uint32_t quadro, int32_t *x, int32_t *y, int32_t *z, int *giro) {
    if (f->n == 0) return 0;
    uint32_t i = quadro / FANTASMA_PASSO;
    int32_t t = (int32_t)(quadro % FANTASMA_PASSO);
    int ok = 1;
    if (i + 1 >= f->n) {
        i = f->n - 1;
        t = 0;
        ok = quadro <= i * FANTASMA_PASSO;
    }
    const FantasmaChave *a = &f->k[i], *b = t ? &f->k[i + 1] : a;
    *x = Mistura(a->x, b->x, t);
    *y = Mistura(a->y, b->y, t);
    *z = Mistura(a->z, b->z, t);
    int d = ((b->giro - a->giro + 2048) & 4095) - 2048; /* o caminho mais curto */
    *giro = (a->giro + d * t / FANTASMA_PASSO) & 4095;
    return ok;
}

static const FantasmaFita *s_toca;
static uint32_t s_toca_q;

void Fantasma_Tocar(const FantasmaFita *f) {
    s_toca = f;
    s_toca_q = 0;
}

int Fantasma_Quadro(int32_t *x, int32_t *y, int32_t *z, int *giro) {
    if (!s_toca || !s_toca->n) return 0;
    Fantasma_Posicao(s_toca, s_toca_q++, x, y, z, giro);
    return 1;
}

int Fantasma_Teste(char *msg, int max) {
    FantasmaChave chaves[16];
    FantasmaFita f;
    Fantasma_Limpar(&f, chaves, 16);
    /* 100 quadros: anda 12 por quadro em x, sobe 1 em y a cada 2, z parado; o giro de 4000 a 4000 + 2 * 99 passando o 0 */
    for (uint32_t q = 0; q < 100; q++) Fantasma_Gravar(&f, q, (int32_t)q * 12, (int32_t)q / 2, 500, (int)(4000 + 2 * q));
    int32_t x, y, z;
    int g, erros = 0;
    for (uint32_t q = 0; q <= 96; q++) {
        int ok = Fantasma_Posicao(&f, q, &x, &y, &z, &g);
        int ge = (int)((4000 + 2 * q) & 4095);
        int dg = ((g - ge + 2048) & 4095) - 2048;
        if (!ok || x != (int32_t)q * 12 || z != 500 || y < (int32_t)q / 2 - 1 || y > (int32_t)q / 2 + 1 || dg < -1 || dg > 1) erros++;
    }
    int fim = Fantasma_Posicao(&f, 500, &x, &y, &z, &g); /* depois do fim: para na última chave (o quadro 96) */
    int parado = !fim && x == 96 * 12 && z == 500;
    snprintf(msg, (size_t)max, "%u chaves de 100 quadros, %d posicoes erradas em 97; depois do fim parado em x=%d (esperado 1152) %s", (unsigned)f.n,
             erros, (int)x, parado ? "sim" : "NAO");
    return f.n == 13 && erros == 0 && parado;
}

/* 160 / tan(FOV / 2) para o FOV de 25° a 75°, de 5 em 5 graus (a tela de 320 de largura) */
static const int16_t s_foco_fov[11] = { 722, 597, 507, 440, 386, 343, 307, 277, 251, 229, 209 };

int32_t CameraTv_Foco(int32_t dist, int32_t perto, int32_t longe, int32_t *fov_dec) {
    if (longe <= perto) longe = perto + 1;
    /* t em Q8: 256 em perto (75°), 0 em longe (25°) */
    int32_t t = dist <= perto ? 256 : dist >= longe ? 0 : (longe - dist) * 256 / (longe - perto);
    int32_t fov = 250 + t * 500 / 256;
    int32_t i = (fov - 250) / 50, r = (fov - 250) % 50;
    if (i >= 10) {
        i = 10;
        r = 0;
    }
    if (fov_dec) *fov_dec = fov;
    return s_foco_fov[i] + (r ? (s_foco_fov[i + 1] - s_foco_fov[i]) * r / 50 : 0);
}

/* a raiz inteira (pelo bit) */
static uint32_t Raiz(uint32_t v) {
    uint32_t r = 0, b = 1u << 30;
    while (b > v) b >>= 2;
    while (b) {
        if (v >= r + b) {
            v -= r + b;
            r = (r >> 1) + b;
        } else
            r >>= 1;
        b >>= 2;
    }
    return r;
}

int Fantasma_TvEscolher(const int32_t (*cams)[3], int n, const int32_t *alvo, int32_t *dist) {
    int melhor = -1;
    uint32_t d2m = 0;
    for (int i = 0; i < n; i++) {
        /* em 1/16 da unidade (até 128 m por eixo sem estourar os 32 bits) */
        uint32_t d2 = 0;
        for (int e = 0; e < 3; e++) {
            int32_t d = (cams[i][e] - alvo[e]) / 16;
            d2 += (uint32_t)(d * d);
        }
        if (melhor < 0 || d2 < d2m) {
            melhor = i;
            d2m = d2;
        }
    }
    if (dist) *dist = melhor >= 0 ? (int32_t)Raiz(d2m) * 16 : 0;
    return melhor;
}

static const int32_t (*s_tv)[3];
static int s_tv_n;

void Fantasma_TvCameras(const int32_t (*cams)[3], int n) {
    s_tv = cams;
    s_tv_n = cams && n > 0 ? n : 0;
}

int Fantasma_TvQuadro(const int32_t *alvo, int32_t *olho, int *h) {
    int32_t d = 0;
    int c = s_tv_n > 0 ? Fantasma_TvEscolher(s_tv, s_tv_n, alvo, &d) : -1;
    if (c < 0) return 0;
    for (int e = 0; e < 3; e++) olho[e] = s_tv[c][e];
    *h = (int)CameraTv_Foco(d, TV_PERTO, TV_LONGE, NULL);
    return 1;
}

int Fantasma_TesteTv(char *msg, int max) {
    /* duas câmeras: a 0 em (0, -3 m, 0) e a 1 em (40 m, -3 m, 0); o alvo a 2 m da 0 (75 graus, H 209) e depois a 13,5 m
     * da 1 (o meio entre 3 e 24 m: 50 graus, H 343) */
    static const int32_t cams[2][3] = { { 0, -3072, 0 }, { 40960, -3072, 0 } };
    const int32_t a1[3] = { 0, -3072, 2048 }, a2[3] = { 27136, -3072, 0 };
    int32_t d1 = 0, d2 = 0;
    int c1 = Fantasma_TvEscolher(cams, 2, a1, &d1), c2 = Fantasma_TvEscolher(cams, 2, a2, &d2);
    int32_t f1 = 0, f2 = 0;
    int h1 = (int)CameraTv_Foco(d1, TV_PERTO, TV_LONGE, &f1), h2 = (int)CameraTv_Foco(d2, TV_PERTO, TV_LONGE, &f2),
        h3 = (int)CameraTv_Foco(30 * 1024, TV_PERTO, TV_LONGE, NULL);
    snprintf(msg, (size_t)max, "a 2 m: camera %d, %d decimos de grau, H %d (750, 209); a 13,5 m: camera %d, %d, H %d (500, 343); a 30 m: H %d (722)", c1,
             (int)f1, h1, c2, (int)f2, h2, h3);
    return c1 == 0 && c2 == 1 && d1 == 2048 && d2 == 13824 && f1 == 750 && f2 == 500 && h1 == 209 && h2 == 343 && h3 == 722;
}
