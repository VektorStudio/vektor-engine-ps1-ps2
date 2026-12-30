/*
 * IKRAMPA (item 48f): o IK dos pés (ik.c) nos terrenos difíceis, em mais de 400 casos: rampas de 0 a 60 graus para os
 * 4 lados, degraus de -40 a +40 cm e os casos degenerados (o alvo em cima do quadril, a perna reta sem plano de dobra,
 * o alvo muito longe, o alvo na linha da perna). Confere em cada caso que nenhum número vira NaN ou infinito, que os
 * ossos não esticam, que o tornozelo chega ao alvo quando ele está ao alcance e que o joelho não inverte (fica na frente).
 */
#include "ik.h"
#include "contadores.h"
#include "spr.h"

#include <kernel.h>
#include <malloc.h>
#include <stdlib.h>
#include <string.h>

#include <math.h>
#include <stdio.h>

static float Pt(const float *a, const float *b) { return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]; }
static float Comp(const float *a) { return sqrtf(Pt(a, a)); }

static int Finitos(const float *v, int n)
{
    for (int i = 0; i < n; i++)
        if (!isfinite(v[i])) return 0;
    return 1;
}

/* o tornozelo depois das 2 rotações: a canela (de k até a) girada por r2 x r1, a partir do joelho novo */
static void Tornozelo(const float *k, const float *a, const float *r1, const float *r2, const float *kn, float *an)
{
    float ka[3] = { a[0] - k[0], a[1] - k[1], a[2] - k[2] }, m[9];
    for (int i = 0; i < 3; i++)
        for (int j = 0; j < 3; j++) m[i * 3 + j] = r2[i * 3] * r1[j] + r2[i * 3 + 1] * r1[3 + j] + r2[i * 3 + 2] * r1[6 + j];
    for (int i = 0; i < 3; i++) an[i] = kn[i] + m[i * 3] * ka[0] + m[i * 3 + 1] * ka[1] + m[i * 3 + 2] * ka[2];
}

int Ik_TesteRampa(char *msg, int max)
{
    /* a perna do IKTEST: quadril a 1 m, o joelho um pouco à frente (+Z), o tornozelo no chão */
    const float h[3] = { 0, 1.0f, 0 }, k[3] = { 0, 0.5f, 0.05f }, a[3] = { 0, 0, 0 };
    const float hk0[3] = { k[0] - h[0], k[1] - h[1], k[2] - h[2] }, ka0[3] = { a[0] - k[0], a[1] - k[1], a[2] - k[2] };
    const float l1 = Comp(hk0), l2 = Comp(ka0);
    int casos = 0, nan = 0, invertido = 0, fora_alvo = 0, esticado = 0;
    float pior = 0.0f, r1[9], r2[9], kn[3], an[3];
    for (int graus = 0; graus <= 60; graus += 5)
        for (int lado = 0; lado < 4; lado++)
            for (int degrau = -40; degrau <= 40; degrau += 10) {
                /* o pé a 30 cm do quadril (para a frente, a direita, trás ou esquerda), na rampa e no degrau */
                float giro = (float)lado * 1.5707963f;
                float t[3] = { sinf(giro) * 0.3f, tanf((float)graus * 0.017453293f) * 0.3f + (float)degrau * 0.01f, cosf(giro) * 0.3f };
                Ik_DoisOssos(h, k, a, t, r1, r2, kn);
                Tornozelo(k, a, r1, r2, kn, an);
                casos++;
                if (!Finitos(r1, 9) || !Finitos(r2, 9) || !Finitos(kn, 3) || !Finitos(an, 3)) {
                    nan++;
                    continue;
                }
                float coxa[3] = { kn[0] - h[0], kn[1] - h[1], kn[2] - h[2] }, canela[3] = { an[0] - kn[0], an[1] - kn[1], an[2] - kn[2] };
                if (fabsf(Comp(coxa) - l1) > 0.001f || fabsf(Comp(canela) - l2) > 0.001f) esticado++;
                float ht[3] = { t[0] - h[0], t[1] - h[1], t[2] - h[2] }, d = Comp(ht);
                if (d < l1 + l2 - 0.01f && d > fabsf(l1 - l2) + 0.01f) {
                    float e3[3] = { an[0] - t[0], an[1] - t[1], an[2] - t[2] }, err = Comp(e3);
                    if (err > pior) pior = err;
                    if (err > 0.002f) fora_alvo++;
                }
                /* o joelho fora da linha quadril-tornozelo tem de apontar para a frente (+Z), como o de antes */
                float dir[3] = { an[0] - h[0], an[1] - h[1], an[2] - h[2] }, td = Comp(dir);
                if (td < 1e-6f) continue;
                for (int e = 0; e < 3; e++) dir[e] /= td;
                float pc = Pt(coxa, dir), fora[3], fz[3] = { -dir[2] * dir[0], -dir[2] * dir[1], 1.0f - dir[2] * dir[2] };
                for (int e = 0; e < 3; e++) fora[e] = coxa[e] - pc * dir[e];
                if (Comp(fz) > 0.05f && Comp(fora) > 0.01f && Pt(fora, fz) < 0.0f) invertido++; /* a perna quase reta (menos de 1 cm) não conta */
            }
    /* os degenerados, com a perna dobrada e com a perna reta (o joelho na linha: sem plano de dobra) */
    const float k_reto[3] = { 0, 0.5f, 0 };
    const float alvos[][3] = { { 0, 1.0f, 0 }, { 0, 0, 0 }, { 0, -5.0f, 0 }, { 0, 1.0f, 1e-7f }, { 0, 0.6f, 0 }, { 0, 1.0f, 0.0001f } };
    for (unsigned c = 0; c < sizeof alvos / sizeof alvos[0]; c++)
        for (int reto = 0; reto < 2; reto++) {
            const float *kk = reto ? k_reto : k;
            Ik_DoisOssos(h, kk, a, alvos[c], r1, r2, kn);
            Tornozelo(kk, a, r1, r2, kn, an);
            casos++;
            if (!Finitos(r1, 9) || !Finitos(r2, 9) || !Finitos(kn, 3) || !Finitos(an, 3)) nan++;
        }
    /* P05: os ossos de tamanho zero (o joelho no quadril, o joelho no tornozelo) com o alvo comum e com o alvo no
     * quadril; a perna fica como está e nada vira NaN */
    const float t_comum[3] = { 0, 0.1f, 0.2f };
    const float *joelhos[2] = { h, a };
    for (int j = 0; j < 2; j++)
        for (int c = 0; c < 2; c++) {
            Ik_DoisOssos(h, joelhos[j], a, c ? h : t_comum, r1, r2, kn);
            Tornozelo(joelhos[j], a, r1, r2, kn, an);
            casos++;
            if (!Finitos(r1, 9) || !Finitos(r2, 9) || !Finitos(kn, 3) || !Finitos(an, 3)) nan++;
            else if (fabsf(an[0] - a[0]) + fabsf(an[1] - a[1]) + fabsf(an[2] - a[2]) > 1e-5f) esticado++;
        }
    snprintf(msg, (size_t)max, "%d casos (rampas de 0 a 60 graus, degraus de -40 a +40 cm, 12 degenerados e 4 com osso zero): %d com NaN, %d com o joelho invertido, %d fora do alvo (pior %.4f m), %d com o osso esticado",
             casos, nan, invertido, fora_alvo, (double)pior, esticado);
    return nan == 0 && invertido == 0 && fora_alvo == 0 && esticado == 0;
}

/* ------------------------------------------------------------------ IKSPRTEST (I4) */

typedef struct {
    float h[3], k[3], a[3], t[3];
    float r1[9], r2[9], kn[3];
} IkCaso;

#define IK_SPR_CASOS 16
#define IK_SPR_BASE ((u32)SPR_PTR(SPR_JOGO_INICIO)) /* P39: a fase do jogo no mapa do spr.h (a área do libmpeg fora dos vídeos) */
_Static_assert(SPR_JOGO_INICIO + sizeof(IkCaso) * IK_SPR_CASOS <= SPR_JOGO_FIM, "os casos do IKSPRTEST passam da faixa do jogo no SPR");


static void IkEncher(IkCaso *c)
{
    for (int i = 0; i < IK_SPR_CASOS; i++) {
        float x = 0.4f * (float)(i % 4), z = 0.4f * (float)(i / 4), d = 0.05f * (float)(i % 5);
        float h[3] = { x, 0.90f, z }, k[3] = { x, 0.48f, z + 0.03f }, a[3] = { x, 0.06f, z }, t[3] = { x + 0.04f, 0.06f + d, z + 0.05f };
        memset(&c[i], 0, sizeof c[i]);
        memcpy(c[i].h, h, sizeof h);
        memcpy(c[i].k, k, sizeof k);
        memcpy(c[i].a, a, sizeof a);
        memcpy(c[i].t, t, sizeof t);
    }
}

static void IkRodar(IkCaso *c)
{
    for (int i = 0; i < IK_SPR_CASOS; i++) Ik_DoisOssos(c[i].h, c[i].k, c[i].a, c[i].t, c[i].r1, c[i].r2, c[i].kn);
}

/* o melhor de 8 rodadas: os ciclos (PCR0) e as perdas de cache (PCR1, o evento 6) */
static void IkMedir(IkCaso *c, u32 *ciclos, u32 *perdas)
{
    *ciclos = 0xFFFFFFFFu;
    *perdas = 0;
    for (int r = 0; r < 8; r++) {
        IkEncher(c);
        FlushCache(0); /* o cache de dados volta para a RAM e esvazia: o começo de um quadro */
        u32 c0 = 0, c1 = 0;
        Cont_Comecar(CONT_CICLOS, CONT_CACHE);
        IkRodar(c);
        Cont_Parar(&c0, &c1);
        if (c0 < *ciclos) {
            *ciclos = c0;
            *perdas = c1;
        }
    }
}

int Ik_TesteScratchpad(char *msg, int max)
{
    IkCaso *spr = (IkCaso *)IK_SPR_BASE;
    u32 ram_c, ram_p, spr_c, spr_p;
    /* o libmpeg guarda o estado dele nesta área entre um vídeo e outro (a abertura já tocou): guarda e devolve */
    /* os dados da RAM e a guarda do scratchpad vêm do heap e voltam no fim: a ISO do Farol vai para o Play! com a memória no
     * limite e cópia static de autoteste derruba o TEXGS e o texto (docs/notas_de_campo/ps2-play-texgs.md) */
    if (!Spr_Pegar(SPR_FASE_JOGO)) { /* P39: com um vídeo aberto a área é do libmpeg */
        snprintf(msg, (size_t)max, "o scratchpad esta com o video (spr.h, fase %d)", g_spr_fase);
        return 0;
    }
    IkCaso *s_ik_ram = (IkCaso *)memalign(64, 2 * sizeof(IkCaso) * IK_SPR_CASOS);
    if (!s_ik_ram) {
        Spr_Soltar(SPR_FASE_JOGO);
        snprintf(msg, (size_t)max, "sem memoria para o teste");
        return 0;
    }
    IkCaso *s_ik_guarda = s_ik_ram + IK_SPR_CASOS;
    const size_t bytes = sizeof(IkCaso) * IK_SPR_CASOS;
    memcpy(s_ik_guarda, spr, bytes);
    IkMedir(s_ik_ram, &ram_c, &ram_p);
    IkMedir(spr, &spr_c, &spr_p);
    int iguais = memcmp(s_ik_ram, spr, bytes) == 0;
    memcpy(spr, s_ik_guarda, bytes);
    free(s_ik_ram);
    Spr_Soltar(SPR_FASE_JOGO);
    if (!iguais) {
        snprintf(msg, (size_t)max, "as saidas do IK na RAM e no scratchpad sao diferentes");
        return 0;
    }
    if (ram_c == 0 && spr_c == 0) {
        snprintf(msg, (size_t)max, "16 IK iguais na RAM e no scratchpad; o aparelho nao conta os ciclos (sem medida: fica na RAM)");
        return 2;
    }
    int ganho = ram_c > 0 ? (int)(((long)ram_c - (long)spr_c) * 100 / (long)ram_c) : 0;
    snprintf(msg, (size_t)max, "16 IK iguais; RAM %u ciclos (%u perdas de cache), scratchpad %u (%u): ganho %d%% -> %s", (unsigned)ram_c,
             (unsigned)ram_p, (unsigned)spr_c, (unsigned)spr_p, ganho,
             ganho >= 10 ? "vale passar o IK do jogo para o scratchpad" : "fica na RAM (menos de 10%)");
    return 1;
}
