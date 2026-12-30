#include "octree.h"

#include <tamtypes.h>
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

static int Toca(const float *amn, const float *amx, const float *bmn, const float *bmx)
{
    for (int e = 0; e < 3; e++)
        if (amn[e] > bmx[e] || amx[e] < bmn[e]) return 0;
    return 1;
}

/* monta o nó k com as caixas idx[0..n-1]; 0 = não coube */
/* P39: pilha: Montar repete no máximo 7 vezes (prof de 0 a OCT_PROF = 6, octree.h: no OCT_PROF vira folha) */
static int Montar(Octree *o, const Caixa *c, int k, const int *idx, int n, int prof)
{
    OctNo *no = &o->nos[k];
    /* (15/11) sem lugar para os 8 filhos, o nó vira folha (a consulta testa as caixas dele): antes a montagem inteira
     * falhava e a sala ficava sem colisão (o mundo de teste com 45 modelos sobrepostos estourou os 1024 nós) */
    if (n <= OCT_FOLHA || prof >= OCT_PROF || o->n_nos + 8 > OCT_MAX_NOS) {
        if (o->n_refs + n > OCT_MAX_REFS) return 0;
        no->filho = -1;
        no->ref_ini = o->n_refs;
        no->ref_n = n;
        memcpy(o->refs + o->n_refs, idx, (size_t)n * sizeof(int));
        o->n_refs += n;
        return 1;
    }
    int f = o->n_nos;
    o->n_nos += 8;
    no->filho = f;
    no->ref_ini = no->ref_n = 0;
    float meio[3];
    for (int e = 0; e < 3; e++) meio[e] = 0.5f * (no->min[e] + no->max[e]);
    int *sub = (int *)malloc((size_t)(n > 0 ? n : 1) * sizeof(int));
    if (!sub) return 0;
    int ok = 1;
    for (int q = 0; q < 8 && ok; q++) {
        OctNo *fi = &o->nos[f + q];
        for (int e = 0; e < 3; e++) {
            int alto = (q >> e) & 1;
            fi->min[e] = alto ? meio[e] : no->min[e];
            fi->max[e] = alto ? no->max[e] : meio[e];
        }
        int m = 0;
        for (int i = 0; i < n; i++)
            if (Toca(c[idx[i]].min, c[idx[i]].max, fi->min, fi->max)) sub[m++] = idx[i];
        /* (15/11, o Ponto Morto) o filho com todas as caixas do pai: dividir de novo não separa nada (as caixas se cobrem
         * ali) e cada nível só multiplica os nós por 8, até estourar o OCT_MAX_NOS com 7 caixas sobrepostas e a sala ficar
         * sem colisão; ele vira folha (a consulta testa as caixas dele, como na força bruta) */
        ok = Montar(o, c, f + q, sub, m, m == n ? OCT_PROF : prof + 1);
    }
    free(sub);
    return ok;
}

int Octree_Montar(Octree *o, const Caixa *c, int n)
{
    o->n_nos = o->n_refs = 0;
    o->pronta = 0;
    o->n_caixas = n;
    o->caixas = c;
    o->carimbo = 0;
    memset(o->marca, 0, sizeof o->marca);
    if (n <= 0 || n > OCT_MAX_CAIXAS) return 0;
    OctNo *r = &o->nos[0];
    for (int e = 0; e < 3; e++) {
        r->min[e] = c[0].min[e];
        r->max[e] = c[0].max[e];
    }
    for (int i = 1; i < n; i++)
        for (int e = 0; e < 3; e++) {
            if (c[i].min[e] < r->min[e]) r->min[e] = c[i].min[e];
            if (c[i].max[e] > r->max[e]) r->max[e] = c[i].max[e];
        }
    o->n_nos = 1;
    int *idx = (int *)malloc((size_t)n * sizeof(int));
    if (!idx) return 0;
    for (int i = 0; i < n; i++) idx[i] = i;
    o->pronta = Montar(o, c, 0, idx, n, 0);
    free(idx);
    return o->pronta;
}

int Octree_Consultar(Octree *o, const float *mn, const float *mx, int *saida, int max)
{
    if (!o->pronta) return 0;
    if (++o->carimbo == 0x7FFFFFFF) {
        memset(o->marca, 0, sizeof o->marca);
        o->carimbo = 1;
    }
    int pilha[OCT_PROF * 8 + 8], np = 0, n = 0;
    pilha[np++] = 0;
    while (np > 0) {
        const OctNo *no = &o->nos[pilha[--np]];
        if (!Toca(mn, mx, no->min, no->max)) continue;
        if (no->filho >= 0) {
            for (int q = 0; q < 8; q++) pilha[np++] = no->filho + q;
            continue;
        }
        for (int r = 0; r < no->ref_n; r++) {
            int i = o->refs[no->ref_ini + r];
            if (o->marca[i] == o->carimbo) continue;
            o->marca[i] = o->carimbo;
            if (!Toca(o->caixas[i].min, o->caixas[i].max, mn, mx)) continue; /* a folha toca; a caixa, não */
            if (n < max) saida[n++] = i;
        }
    }
    /* na ordem do vetor original (poucas: inserção) */
    for (int a = 1; a < n; a++) {
        int v = saida[a], b = a - 1;
        while (b >= 0 && saida[b] > v) {
            saida[b + 1] = saida[b];
            b--;
        }
        saida[b + 1] = v;
    }
    return n;
}

void Octree_PassoJogador(Octree *o, Jogador *j, const Caixa *todas, int n, float dx, float dz, int pular)
{
    if (!o->pronta || o->n_caixas != n) {
        Jogador_Passo(j, todas, n, dx, dz, pular);
        return;
    }
    /* a região que o passo alcança: o corpo, o passo em X e Z (com folga) e tudo embaixo (o chão pode ser o topo de
     * qualquer caixa abaixo dos pés) até acima da cabeça com a subida do pulo */
    float alcance = JOG_RAIO + g_JogadorVelocidade * JOG_DT + 0.05f; /* (a velocidade do jogo: até a de correr, DT-193) */
    float sobe = fabsf(j->vy) * JOG_DT + g_JogadorPulo * JOG_DT + 0.05f;
    float mn[3] = { j->x - alcance, -1e30f, j->z - alcance }, mx[3] = { j->x + alcance, j->y + JOG_ALTURA + sobe, j->z + alcance };
    static int idx[OCT_MAX_CAIXAS];
    static Caixa ram[OCT_MAX_CAIXAS];
    int k = Octree_Consultar(o, mn, mx, idx, OCT_MAX_CAIXAS);
    /* as candidatas no scratchpad (memória rápida do EE); muitas: na RAM */
    Caixa *cand = (unsigned)k <= SPR_COLISAO_MAX ? (Caixa *)(SPR_BASE + SPR_COLISAO_OFS) : ram;
    for (int i = 0; i < k; i++) cand[i] = todas[idx[i]];
    Jogador_Passo(j, cand, k, dx, dz, pular);
}

/* ------------------------------------------------------------------ o teste */

static unsigned s_sorte;
static float Sorteio(void)
{
    s_sorte = s_sorte * 1664525u + 1013904223u;
    return (float)(s_sorte >> 8) * (1.0f / 16777216.0f);
}

int Octree_Teste(char *msg, int max)
{
    static Octree o;
    static Caixa c[300];
    static int a[300], b[300];
    s_sorte = 777u;
    for (int i = 0; i < 300; i++) {
        float x = Sorteio() * 100.0f - 50.0f, z = Sorteio() * 100.0f - 50.0f, y = Sorteio() * 4.0f - 1.0f;
        float lx = 0.2f + Sorteio() * 3.0f, ly = 0.2f + Sorteio() * 2.0f, lz = 0.2f + Sorteio() * 3.0f;
        c[i] = (Caixa){ { x, y, z }, { x + lx, y + ly, z + lz }, 0 };
    }
    int erros = 0, montou = Octree_Montar(&o, c, 300), soma = 0;
    for (int q = 0; q < 200 && montou; q++) {
        float x = Sorteio() * 110.0f - 55.0f, z = Sorteio() * 110.0f - 55.0f, l = 2.0f + Sorteio() * 14.0f;
        float mn[3] = { x, -2.0f, z }, mx[3] = { x + l, 6.0f, z + l }; /* toda a altura das caixas: uma média de várias */
        int na = Octree_Consultar(&o, mn, mx, a, 300), nb = 0;
        for (int i = 0; i < 300; i++)
            if (Toca(c[i].min, c[i].max, mn, mx)) b[nb++] = i;
        if (na != nb || memcmp(a, b, (size_t)na * sizeof(int)) != 0) erros++;
        soma += na;
    }
    /* o scratchpad: grava um padrão na área da colisão e lê de volta */
    volatile u32 *spr = (volatile u32 *)(SPR_BASE + SPR_COLISAO_OFS);
    int spr_ok = 1;
    for (int i = 0; i < 256; i++) spr[i] = 0xA5000000u ^ (u32)(i * 2654435761u);
    for (int i = 0; i < 256; i++)
        if (spr[i] != (0xA5000000u ^ (u32)(i * 2654435761u))) spr_ok = 0;
    /* o jogador andando em zigue-zague pelo campo de caixas, pulando de vez em quando: com todas x com a octree */
    Jogador j1, j2;
    Jogador_Iniciar(&j1, 0.0f, 0.0f, 0.0f);
    Jogador_Iniciar(&j2, 0.0f, 0.0f, 0.0f);
    int iguais = 1;
    float (*chao)(float, float) = g_JogadorChao;
    g_JogadorChao = 0;
    for (int p = 0; p < 600 && montou; p++) {
        float dx = sinf((float)p * 0.013f), dz = cosf((float)p * 0.021f);
        int pular = (p % 97) == 10;
        Jogador_Passo(&j1, c, 300, dx, dz, pular);
        Octree_PassoJogador(&o, &j2, c, 300, dx, dz, pular);
        if (memcmp(&j1, &j2, sizeof j1) != 0) iguais = 0;
    }
    g_JogadorChao = chao;
    int nos300 = o.n_nos, refs300 = o.n_refs;
    /* (15/11) 12 caixas que se cobrem no mesmo lugar (os prédios de 8 m da fila do mundo de teste, a 0,55 m um do outro):
     * a octree monta (antes estourava os 1024 nós e a sala ficava sem colisão) e a consulta é a da força bruta */
    /* (40 caixas, a fila de 45 modelos grandes do mundo de teste do Ponto Morto: o orçamento de nós acaba e as folhas
     * ficam maiores, sem falhar) */
    static Caixa s12[40];
    for (int i = 0; i < 40; i++) s12[i] = (Caixa){ { -4.0f + 0.15f * (float)i, 0.0f, -4.0f }, { 4.0f + 0.15f * (float)i, 7.0f, 4.0f }, 0 };
    int m12 = Octree_Montar(&o, s12, 40), e12 = 0;
    for (int q = 0; q < 50 && m12; q++) {
        float x = Sorteio() * 20.0f - 8.0f, z = Sorteio() * 12.0f - 6.0f;
        float mn[3] = { x, 0.5f, z }, mx[3] = { x + 0.6f, 2.0f, z + 0.6f };
        int na = Octree_Consultar(&o, mn, mx, a, 300), nb = 0;
        for (int i = 0; i < 40; i++)
            if (Toca(s12[i].min, s12[i].max, mn, mx)) b[nb++] = i;
        if (na != nb || memcmp(a, b, (size_t)na * sizeof(int)) != 0) e12++;
    }
    snprintf(msg, (size_t)max, "%d nos e %d referencias para 300 caixas; 200 consultas iguais a forca bruta (%d erros, media %.1f caixas); scratchpad %s; 600 passos %s (%.2f, %.2f, %.2f); 40 sobrepostas: %s em %d nos, %d erros",
             nos300, refs300, erros, (double)((float)soma / 200.0f), spr_ok ? "ok" : "ERRADO", iguais ? "iguais" : "DIFERENTES", (double)j2.x, (double)j2.y, (double)j2.z,
             m12 ? "montou" : "NAO MONTOU", o.n_nos, e12);
    return montou && erros == 0 && soma >= 2 * 200 && spr_ok && iguais && m12 && e12 == 0;
}
