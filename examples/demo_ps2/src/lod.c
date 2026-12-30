#include "lod.h"

#include <malloc.h>
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

typedef struct {
    int x, y, z, v; /* a célula e o vértice */
} Celula;

static int CompararCelula(const void *a, const void *b)
{
    const Celula *p = (const Celula *)a, *q = (const Celula *)b;
    if (p->x != q->x) return p->x < q->x ? -1 : 1;
    if (p->y != q->y) return p->y < q->y ? -1 : 1;
    if (p->z != q->z) return p->z < q->z ? -1 : 1;
    return p->v < q->v ? -1 : (p->v > q->v);
}

int Lod_Reduzir(const VECTOR *pos, int n, float celula, VECTOR *pos_saida, int *origem, int max)
{
    n = n / 3 * 3;
    if (n <= 0) return 0;
    if (celula <= 0.0f) celula = 1e-6f;
    float mn[3] = { pos[0][0], pos[0][1], pos[0][2] }, mx[3] = { pos[0][0], pos[0][1], pos[0][2] };
    for (int i = 1; i < n; i++)
        for (int e = 0; e < 3; e++) {
            if (pos[i][e] < mn[e]) mn[e] = pos[i][e];
            if (pos[i][e] > mx[e]) mx[e] = pos[i][e];
        }
    const float centro[3] = { 0.5f * (mn[0] + mx[0]), 0.5f * (mn[1] + mx[1]), 0.5f * (mn[2] + mx[2]) };
    Celula *c = (Celula *)malloc((size_t)n * sizeof(Celula));
    int *grupo = (int *)malloc((size_t)n * sizeof(int));
    float(*media)[3] = (float(*)[3])malloc((size_t)n * sizeof *media);
    int total = -1;
    if (!c || !grupo || !media) goto fim;
    for (int i = 0; i < n; i++) {
        c[i].x = (int)floorf((pos[i][0] - mn[0]) / celula);
        c[i].y = (int)floorf((pos[i][1] - mn[1]) / celula);
        c[i].z = (int)floorf((pos[i][2] - mn[2]) / celula);
        c[i].v = i;
    }
    qsort(c, (size_t)n, sizeof(Celula), CompararCelula);
    /* cada célula com vértices vira um grupo, no vértice dela mais longe do centro do objeto (a média puxaria a borda
     * para dentro e o objeto encolheria de longe; o mais longe é um vértice de verdade e segura a silhueta) */
    int g = -1;
    for (int k = 0; k < n; k++) {
        if (k == 0 || c[k].x != c[k - 1].x || c[k].y != c[k - 1].y || c[k].z != c[k - 1].z) {
            g++;
            int fim_k = k;
            float melhor = -1.0f;
            while (fim_k < n && c[fim_k].x == c[k].x && c[fim_k].y == c[k].y && c[fim_k].z == c[k].z) {
                const float *v = pos[c[fim_k].v];
                float d = 0.0f;
                for (int e = 0; e < 3; e++) d += (v[e] - centro[e]) * (v[e] - centro[e]);
                if (d > melhor) {
                    melhor = d;
                    for (int e = 0; e < 3; e++) media[g][e] = v[e];
                }
                fim_k++;
            }
        }
        grupo[c[k].v] = g;
    }
    total = 0;
    for (int t = 0; t < n; t += 3) {
        int a = grupo[t], b = grupo[t + 1], d = grupo[t + 2];
        if (a == b || b == d || a == d) continue; /* o triângulo sumiu na célula */
        if (total + 3 > max) {
            total = -1;
            goto fim;
        }
        for (int k = 0; k < 3; k++) {
            int v = t + k, gr = grupo[v];
            for (int e = 0; e < 3; e++) pos_saida[total][e] = media[gr][e];
            pos_saida[total][3] = 1.0f;
            origem[total] = v;
            total++;
        }
    }
fim:
    free(c);
    free(grupo);
    free(media);
    return total;
}

int Lod_Nivel(float raio_px)
{
    if (raio_px >= LOD_PX_0) return 0;
    if (raio_px >= LOD_PX_1) return 1;
    return 2;
}

int Lod_Teste(char *msg, int max)
{
    /* a grade de 32x32 quadrados de 0,1 m, com a altura ondulada (a soma de 2 senos) */
    enum { L = 32, N = L * L * 6 };
    VECTOR *pos = (VECTOR *)memalign(16, N * sizeof(VECTOR)), *saida = (VECTOR *)memalign(16, N * sizeof(VECTOR));
    int *origem = (int *)malloc(N * sizeof(int));
    if (!pos || !saida || !origem) {
        free(pos);
        free(saida);
        free(origem);
        snprintf(msg, (size_t)max, "sem memoria");
        return 0;
    }
    int n = 0;
    for (int j = 0; j < L; j++)
        for (int i = 0; i < L; i++) {
            const int q[6][2] = { { 0, 0 }, { 1, 0 }, { 1, 1 }, { 0, 0 }, { 1, 1 }, { 0, 1 } };
            for (int k = 0; k < 6; k++, n++) {
                float x = 0.1f * (float)(i + q[k][0]), z = 0.1f * (float)(j + q[k][1]);
                pos[n][0] = x;
                pos[n][1] = 0.3f * sinf(x * 2.0f) + 0.2f * sinf(z * 3.0f);
                pos[n][2] = z;
                pos[n][3] = 1.0f;
            }
        }
    const float lado = 3.2f;
    int tri[3] = { N / 3, 0, 0 }, erros = 0;
    float desvio[3] = { 0, 0, 0 };
    for (int nivel = 1; nivel < LOD_NIVEIS; nivel++) {
        float cel = lado * (nivel == 1 ? LOD_CELULA_1 : LOD_CELULA_2);
        int m = Lod_Reduzir(pos, N, cel, saida, origem, N);
        if (m <= 0) {
            erros++;
            continue;
        }
        tri[nivel] = m / 3;
        /* nenhum degenerado (os 3 cantos em lugares diferentes) e cada canto a até 1 célula (na diagonal) do original */
        for (int t = 0; t < m; t += 3) {
            for (int k = 0; k < 3; k++) {
                const float *a = saida[t + k], *b = saida[t + (k + 1) % 3];
                if (a[0] == b[0] && a[1] == b[1] && a[2] == b[2]) erros++;
                const float *o = pos[origem[t + k]];
                float d = sqrtf((a[0] - o[0]) * (a[0] - o[0]) + (a[1] - o[1]) * (a[1] - o[1]) + (a[2] - o[2]) * (a[2] - o[2]));
                if (d > desvio[nivel]) desvio[nivel] = d;
            }
        }
        if (desvio[nivel] > cel * 1.7321f + 1e-4f) erros++;
    }
    if (!(tri[1] < tri[0] * 3 / 4 && tri[2] < tri[1] * 3 / 4)) erros++;
    if (Lod_Nivel(100.0f) != 0 || Lod_Nivel(LOD_PX_0) != 0 || Lod_Nivel(20.0f) != 1 || Lod_Nivel(5.0f) != 2) erros++;
    free(pos);
    free(saida);
    free(origem);
    snprintf(msg, (size_t)max, "grade de %d triangulos: nivel 1 com %d (desvio %.3f m), nivel 2 com %d (desvio %.3f m); nivel por raio 100/20/5 px = %d/%d/%d",
             tri[0], tri[1], (double)desvio[1], tri[2], (double)desvio[2], Lod_Nivel(100.0f), Lod_Nivel(20.0f), Lod_Nivel(5.0f));
    return erros == 0;
}
