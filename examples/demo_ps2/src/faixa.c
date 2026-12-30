#include "faixa.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

/* ------------------------------------------------------------------ os vértices iguais (a mesma chave) */

static const float *s_chave;
static int s_passo;

static int CompararChave(const void *a, const void *b)
{
    return memcmp(s_chave + *(const int *)a * s_passo, s_chave + *(const int *)b * s_passo, (size_t)s_passo * sizeof(float));
}

/* id[i] = o número do vértice i entre os diferentes (os iguais têm o mesmo); rep[id] = um vértice solto com esse id.
 * Devolve quantos diferentes (-1 = sem memória). */
static int Juntar(const float *chave, int passo, int n, int *id, int *rep)
{
    int *ord = (int *)malloc((size_t)n * sizeof(int));
    if (!ord) return -1;
    for (int i = 0; i < n; i++) ord[i] = i;
    s_chave = chave;
    s_passo = passo;
    qsort(ord, (size_t)n, sizeof(int), CompararChave);
    int u = -1;
    for (int k = 0; k < n; k++) {
        if (k == 0 || CompararChave(&ord[k - 1], &ord[k]) != 0) {
            u++;
            if (rep) rep[u] = ord[k];
        }
        id[ord[k]] = u;
    }
    free(ord);
    return u + 1;
}

/* ------------------------------------------------------------------ as arestas (para achar o vizinho) */

typedef struct {
    int a, b, tri; /* a < b */
} Aresta;

static int CompararAresta(const void *x, const void *y)
{
    const Aresta *p = (const Aresta *)x, *q = (const Aresta *)y;
    if (p->a != q->a) return p->a < q->a ? -1 : 1;
    if (p->b != q->b) return p->b < q->b ? -1 : 1;
    return p->tri < q->tri ? -1 : (p->tri > q->tri);
}

/* um triângulo ainda não usado com a aresta (u, v); -1 = nenhum */
static int Vizinho(const Aresta *ar, int na, const unsigned char *usado, int u, int v)
{
    Aresta k = { u < v ? u : v, u < v ? v : u, -1 };
    int lo = 0, hi = na;
    while (lo < hi) { /* a 1ª aresta >= (a, b, -1) */
        int m = (lo + hi) / 2;
        if (CompararAresta(&ar[m], &k) < 0) lo = m + 1;
        else hi = m;
    }
    for (int i = lo; i < na && ar[i].a == k.a && ar[i].b == k.b; i++)
        if (!usado[ar[i].tri]) return ar[i].tri;
    return -1;
}

static int Degenerado(const int *t) { return t[0] == t[1] || t[1] == t[2] || t[0] == t[2]; }

int Faixa_Montar(const float *chave, int passo, int n, int *saida, int max)
{
    n = n / 3 * 3;
    int nt = n / 3;
    if (nt == 0) return 0;
    int *id = (int *)malloc((size_t)n * sizeof(int)), *rep = (int *)malloc((size_t)n * sizeof(int));
    Aresta *ar = (Aresta *)malloc((size_t)n * sizeof(Aresta));
    unsigned char *usado = (unsigned char *)calloc((size_t)nt, 1);
    int total = -1;
    if (!id || !rep || !ar || !usado || Juntar(chave, passo, n, id, rep) < 0) goto fim;
    int na = 0;
    for (int t = 0; t < nt; t++) {
        const int *v = id + t * 3;
        if (Degenerado(v)) {
            usado[t] = 1;
            continue;
        }
        for (int e = 0; e < 3; e++) {
            int a = v[e], b = v[(e + 1) % 3];
            ar[na++] = (Aresta){ a < b ? a : b, a < b ? b : a, t };
        }
    }
    qsort(ar, (size_t)na, sizeof(Aresta), CompararAresta);
    total = 0;
    for (int t0 = 0; t0 < nt; t0++) {
        if (usado[t0]) continue;
        usado[t0] = 1;
        /* começa pela volta do triângulo cuja última aresta tem um vizinho livre (a faixa continua por ela) */
        const int *v = id + t0 * 3;
        int r = 0;
        for (int k = 0; k < 3; k++)
            if (Vizinho(ar, na, usado, v[(k + 1) % 3], v[(k + 2) % 3]) >= 0) {
                r = k;
                break;
            }
        int f[3] = { v[r], v[(r + 1) % 3], v[(r + 2) % 3] };
        /* a ligação com a faixa anterior: o último vértice dela e o primeiro desta */
        if (total > 0) {
            if (total + 2 > max) goto cheio;
            saida[total] = saida[total - 1];
            saida[total + 1] = rep[f[0]];
            total += 2;
        }
        if (total + 3 > max) goto cheio;
        for (int k = 0; k < 3; k++) saida[total++] = rep[f[k]];
        int u = f[1], w = f[2];
        for (;;) {
            int t = Vizinho(ar, na, usado, u, w);
            if (t < 0) break;
            usado[t] = 1;
            const int *q = id + t * 3;
            int novo = q[0] != u && q[0] != w ? q[0] : (q[1] != u && q[1] != w ? q[1] : q[2]);
            if (total + 1 > max) goto cheio;
            saida[total++] = rep[novo];
            u = w;
            w = novo;
        }
    }
    goto fim;
cheio:
    total = -1;
fim:
    free(id);
    free(rep);
    free(ar);
    free(usado);
    return total;
}

/* ------------------------------------------------------------------ a conferência */

typedef struct {
    int v[3];
} Trio;

static int CompararTrio(const void *x, const void *y) { return memcmp(x, y, sizeof(Trio)); }

/* o trio em ordem (o sentido não importa: a engine não descarta pelo lado) */
static Trio Ordenar(int a, int b, int c)
{
    Trio t = { { a, b, c } };
    for (int i = 0; i < 2; i++)
        for (int j = 0; j < 2 - i; j++)
            if (t.v[j] > t.v[j + 1]) {
                int x = t.v[j];
                t.v[j] = t.v[j + 1];
                t.v[j + 1] = x;
            }
    return t;
}

int Faixa_Conferir(const float *chave, int passo, int n, const int *faixa, int n_faixa)
{
    n = n / 3 * 3;
    int *id = (int *)malloc((size_t)(n > 0 ? n : 1) * sizeof(int));
    Trio *a = (Trio *)malloc((size_t)(n / 3 + 1) * sizeof(Trio)), *b = (Trio *)malloc((size_t)(n_faixa + 1) * sizeof(Trio));
    int ok = 0;
    if (!id || !a || !b || (n > 0 && Juntar(chave, passo, n, id, 0) < 0)) goto fim;
    int na = 0, nb = 0;
    for (int t = 0; t < n; t += 3)
        if (!Degenerado(id + t)) a[na++] = Ordenar(id[t], id[t + 1], id[t + 2]);
    for (int i = 0; i + 2 < n_faixa; i++) {
        if (faixa[i] < 0 || faixa[i] >= n || faixa[i + 1] < 0 || faixa[i + 1] >= n || faixa[i + 2] < 0 || faixa[i + 2] >= n) goto fim;
        int t[3] = { id[faixa[i]], id[faixa[i + 1]], id[faixa[i + 2]] };
        if (!Degenerado(t)) b[nb++] = Ordenar(t[0], t[1], t[2]);
    }
    if (na != nb) goto fim;
    qsort(a, (size_t)na, sizeof(Trio), CompararTrio);
    qsort(b, (size_t)nb, sizeof(Trio), CompararTrio);
    ok = memcmp(a, b, (size_t)na * sizeof(Trio)) == 0;
fim:
    free(id);
    free(a);
    free(b);
    return ok;
}

int Faixa_Teste(char *msg, int max)
{
    /* a grade de 4x4 quadrados de 1 m (2 triângulos cada), mais um triângulo degenerado no fim (tem de sumir) */
    static float chave[99 * 3];
    int n = 0;
    for (int z = 0; z < 4; z++)
        for (int x = 0; x < 4; x++) {
            const float q[6][2] = { { 0, 0 }, { 1, 0 }, { 1, 1 }, { 0, 0 }, { 1, 1 }, { 0, 1 } };
            for (int k = 0; k < 6; k++) {
                chave[n * 3] = (float)x + q[k][0];
                chave[n * 3 + 1] = 0.0f;
                chave[n * 3 + 2] = (float)z + q[k][1];
                n++;
            }
        }
    for (int k = 0; k < 3; k++) {
        chave[n * 3] = 9.0f;
        chave[n * 3 + 1] = 0.0f;
        chave[n * 3 + 2] = k == 2 ? 1.0f : 0.0f; /* 2 vértices iguais */
        n++;
    }
    static int faixa[99 * 2];
    int nf = Faixa_Montar(chave, 3, n, faixa, (int)(sizeof faixa / sizeof faixa[0]));
    int ok = nf > 0 && Faixa_Conferir(chave, 3, n, faixa, nf);
    snprintf(msg, (size_t)max, "grade de 32 triangulos (96 vertices soltos e 1 degenerado): faixa de %d vertices, %s", nf,
             ok ? "os mesmos 32 triangulos" : "os triangulos NAO bateram");
    return ok && nf < 96;
}
