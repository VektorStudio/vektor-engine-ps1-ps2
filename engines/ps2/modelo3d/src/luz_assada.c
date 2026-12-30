#include "luz_assada.h"

#include <math.h>
#include <stdio.h>
#include <string.h>

typedef struct {
    float p[3], cor[3], alcance;
    int sombra;
} Lampada;

static Lampada s_l[LUZ_ASSADAS];
static int s_n, s_versao;
static float s_amb[3] = { LUZ_ASSADA_AMBIENTE_PADRAO, LUZ_ASSADA_AMBIENTE_PADRAO, LUZ_ASSADA_AMBIENTE_PADRAO };

int LuzAssada_Por(float x, float y, float z, float r, float g, float b, float alcance, int sombra)
{
    if (s_n >= LUZ_ASSADAS || !(alcance > 0.0f)) return -1;
    Lampada *l = &s_l[s_n];
    l->p[0] = x;
    l->p[1] = y;
    l->p[2] = z;
    l->cor[0] = r;
    l->cor[1] = g;
    l->cor[2] = b;
    l->alcance = alcance;
    l->sombra = sombra ? 1 : 0;
    s_versao++;
    return s_n++;
}

void LuzAssada_Ambiente(float r, float g, float b)
{
    s_amb[0] = r;
    s_amb[1] = g;
    s_amb[2] = b;
    s_versao++;
}

void LuzAssada_Limpar(void)
{
    if (s_n == 0 && s_amb[0] == LUZ_ASSADA_AMBIENTE_PADRAO && s_amb[1] == LUZ_ASSADA_AMBIENTE_PADRAO && s_amb[2] == LUZ_ASSADA_AMBIENTE_PADRAO) return;
    s_n = 0;
    s_amb[0] = s_amb[1] = s_amb[2] = LUZ_ASSADA_AMBIENTE_PADRAO;
    s_versao++;
}

static unsigned int Mistura(unsigned int h, int x) { return (h ^ (unsigned int)x) * 16777619u; }
static int Q(float v) { return (int)floorf(v * 1024.0f + 0.5f); }

unsigned int LuzAssada_Chave(const Caixa *paredes, int n_paredes, int n_caixas)
{
    unsigned int h = Mistura(2166136261u, s_n);
    for (int k = 0; k < s_n; k++) {
        const Lampada *l = &s_l[k];
        for (int e = 0; e < 3; e++) h = Mistura(h, Q(l->p[e]));
        for (int e = 0; e < 3; e++) h = Mistura(h, Q(l->cor[e]));
        h = Mistura(Mistura(h, Q(l->alcance)), l->sombra);
    }
    for (int e = 0; e < 3; e++) h = Mistura(h, Q(s_amb[e]));
    h = Mistura(Mistura(h, n_caixas), n_paredes);
    for (int k = 0; k < n_paredes; k++)
        for (int e = 0; e < 3; e++) h = Mistura(Mistura(h, Q(paredes[k].min[e])), Q(paredes[k].max[e]));
    return h;
}

int LuzAssada_Quantas(void) { return s_n; }
int LuzAssada_Versao(void) { return s_versao; }

/* o segmento de a até b cruza a caixa? (o teste das faixas, só o pedaço entre 0 e 1) */
static int Cruza(const float *a, const float *b, const Caixa *c)
{
    float t0 = 0.0f, t1 = 1.0f;
    for (int e = 0; e < 3; e++) {
        float d = b[e] - a[e];
        if (fabsf(d) < 1e-9f) {
            if (a[e] < c->min[e] || a[e] > c->max[e]) return 0;
            continue;
        }
        float u = (c->min[e] - a[e]) / d, v = (c->max[e] - a[e]) / d;
        if (u > v) {
            float t = u;
            u = v;
            v = t;
        }
        if (u > t0) t0 = u;
        if (v < t1) t1 = v;
        if (t0 > t1) return 0;
    }
    return 1;
}

int LuzAssada_Pintar(VECTOR *cor, const VECTOR *pos, const VECTOR *nrm, int n, const Caixa *caixas, int n_caixas, int propria)
{
    if (s_n == 0) return 0;
    int sombra = 0;
    for (int i = 0; i < n; i++) {
        float luz[3] = { s_amb[0], s_amb[1], s_amb[2] };
        /* o ponto sai um pouco da superfície (para a sombra não começar dentro da própria caixa) */
        float p[3] = { pos[i][0] + nrm[i][0] * 0.02f, pos[i][1] + nrm[i][1] * 0.02f, pos[i][2] + nrm[i][2] * 0.02f };
        int na_sombra = 0;
        for (int k = 0; k < s_n; k++) {
            const Lampada *l = &s_l[k];
            float d3[3] = { l->p[0] - pos[i][0], l->p[1] - pos[i][1], l->p[2] - pos[i][2] };
            float d = sqrtf(d3[0] * d3[0] + d3[1] * d3[1] + d3[2] * d3[2]);
            if (d >= l->alcance) continue;
            float nl = d > 1e-6f ? (nrm[i][0] * d3[0] + nrm[i][1] * d3[1] + nrm[i][2] * d3[2]) / d : 1.0f;
            if (nl <= 0.0f) continue;
            if (l->sombra) {
                int tapa = 0;
                for (int c = 0; c < n_caixas && !tapa; c++)
                    if (c != propria) tapa = Cruza(p, l->p, &caixas[c]);
                if (tapa) {
                    na_sombra = 1;
                    continue;
                }
            }
            float a = 1.0f - d / l->alcance, f = a * a * nl;
            for (int e = 0; e < 3; e++) luz[e] += l->cor[e] * f;
        }
        sombra += na_sombra;
        for (int e = 0; e < 3; e++) {
            float v = cor[i][e] * luz[e];
            cor[i][e] = v > LUZ_ASSADA_TETO ? LUZ_ASSADA_TETO : v;
        }
    }
    return sombra;
}

int LuzAssada_Teste(char *msg, int max)
{
    /* guarda as lâmpadas do jogo e volta com elas no fim */
    Lampada guardadas[LUZ_ASSADAS];
    int gn = s_n, gv = s_versao;
    float ga[3] = { s_amb[0], s_amb[1], s_amb[2] };
    memcpy(guardadas, s_l, sizeof guardadas);
    s_n = 0;
    int erros = 0;
    /* sem lâmpada: nada muda */
    VECTOR cor[5] __attribute__((aligned(16))), pos[5] __attribute__((aligned(16))), nrm[5] __attribute__((aligned(16)));
    for (int i = 0; i < 5; i++)
        for (int e = 0; e < 4; e++) cor[i][e] = 1.0f;
    memset(pos, 0, sizeof pos);
    memset(nrm, 0, sizeof nrm);
    LuzAssada_Pintar(cor, pos, nrm, 5, 0, 0, -1);
    erros += cor[0][0] != 1.0f;
    /* a lâmpada branca em (0, 2, 0), alcance 4, com sombra; a ambiente 0,25 */
    LuzAssada_Ambiente(0.25f, 0.25f, 0.25f);
    LuzAssada_Por(0, 2, 0, 1, 1, 1, 4, 1);
    /* 0: no chão embaixo dela, virado para cima: d = 2, a = 0,5, f = 0,25 → 0,5 */
    pos[0][0] = 0; pos[0][1] = 0; pos[0][2] = 0; nrm[0][1] = 1;
    /* 1: o mesmo ponto virado para baixo (de costas): só a ambiente, 0,25 */
    pos[1][0] = 0; pos[1][1] = 0; pos[1][2] = 0; nrm[1][1] = -1;
    /* 2: em (3, 0, 0) virado para cima, atrás de uma caixa entre ele e a lâmpada: na sombra, 0,25 */
    pos[2][0] = 3; pos[2][1] = 0; pos[2][2] = 0; nrm[2][1] = 1;
    /* 3: longe (10, 0, 0): fora do alcance, 0,25 */
    pos[3][0] = 10; pos[3][1] = 0; pos[3][2] = 0; nrm[3][1] = 1;
    /* 4: colado na lâmpada (0, 1,9, 0) virado para cima com a cor 2,0: 2,0 x 1,2 passa do teto, fica 2,0 */
    pos[4][0] = 0; pos[4][1] = 1.9f; pos[4][2] = 0; nrm[4][1] = 1;
    for (int e = 0; e < 3; e++) cor[4][e] = 2.0f;
    for (int i = 0; i < 4; i++)
        for (int e = 0; e < 3; e++) cor[i][e] = 1.0f;
    Caixa parede = { { 1.4f, 0.5f, -1.0f }, { 1.6f, 1.5f, 1.0f }, 0 };
    int sombra = LuzAssada_Pintar(cor, pos, nrm, 5, &parede, 1, -1);
    float esperado[5] = { 0.5f, 0.25f, 0.25f, 0.25f, 2.0f };
    for (int i = 0; i < 5; i++) erros += fabsf(cor[i][0] - esperado[i]) > 0.0005f || fabsf(cor[i][2] - esperado[i]) > 0.0005f;
    erros += sombra != 1;
    float r0 = cor[0][0], r1 = cor[1][0], r2 = cor[2][0], r3 = cor[3][0], r4 = cor[4][0];
    /* a mesma conta sem a sombra: o 2 recebe a luz (d = sqrt(13), a = 1 - d/4) */
    s_l[0].sombra = 0;
    for (int e = 0; e < 3; e++) cor[2][e] = 1.0f;
    LuzAssada_Pintar(cor + 2, pos + 2, nrm + 2, 1, &parede, 1, -1);
    float d = sqrtf(13.0f), a = 1.0f - d / 4.0f, e2 = 0.25f + a * a * (2.0f / d);
    erros += fabsf(cor[2][0] - e2) > 0.0005f;
    /* as recusas e o limpar */
    erros += LuzAssada_Por(0, 0, 0, 1, 1, 1, 0, 0) >= 0;
    float sem_sombra = cor[2][0];
    memcpy(s_l, guardadas, sizeof guardadas);
    s_n = gn;
    s_amb[0] = ga[0];
    s_amb[1] = ga[1];
    s_amb[2] = ga[2];
    s_versao = gv;
    snprintf(msg, (size_t)max, "embaixo da lampada %.3f (0,5), de costas %.3f, atras da parede %.3f e longe %.3f (a ambiente 0,25), sem a sombra %.3f (%.3f), o teto %.2f (2,0); %d vertice(s) na sombra",
             (double)r0, (double)r1, (double)r2, (double)r3, (double)sem_sombra, (double)e2, (double)r4, sombra);
    return erros == 0;
}

/* ---- F55: as sondas de luz ---- */
static float s_sonda[LUZ_SONDAS_EIXO * LUZ_SONDAS_ALTURA * LUZ_SONDAS_EIXO][3];
static float s_so[3], s_sp[3];
static int s_sn[3], s_sondas;

/* a luz das lâmpadas que chega no ponto q, de todos os lados (sem a ambiente: ela já está na luz da entidade) */
static void Sonda(const float q[3], const Caixa *caixas, int n_caixas, float cor[3])
{
    cor[0] = cor[1] = cor[2] = 0.0f;
    for (int k = 0; k < s_n; k++) {
        const Lampada *l = &s_l[k];
        float d3[3] = { l->p[0] - q[0], l->p[1] - q[1], l->p[2] - q[2] };
        float d = sqrtf(d3[0] * d3[0] + d3[1] * d3[1] + d3[2] * d3[2]);
        if (d >= l->alcance) continue;
        int tapa = 0;
        if (l->sombra)
            for (int c = 0; c < n_caixas && !tapa; c++) tapa = Cruza(q, l->p, &caixas[c]);
        if (tapa) continue;
        float a = 1.0f - d / l->alcance;
        for (int e = 0; e < 3; e++) cor[e] += l->cor[e] * a * a;
    }
}

int LuzAssada_Sondas(const Caixa *caixas, int n_caixas)
{
    s_sondas = 0;
    if (s_n == 0) return 0;
    float mn[3], mx[3];
    for (int e = 0; e < 3; e++) {
        mn[e] = s_l[0].p[e] - s_l[0].alcance;
        mx[e] = s_l[0].p[e] + s_l[0].alcance;
    }
    for (int k = 1; k < s_n; k++)
        for (int e = 0; e < 3; e++) {
            float a = s_l[k].p[e] - s_l[k].alcance, b = s_l[k].p[e] + s_l[k].alcance;
            if (a < mn[e]) mn[e] = a;
            if (b > mx[e]) mx[e] = b;
        }
    const int teto[3] = { LUZ_SONDAS_EIXO, LUZ_SONDAS_ALTURA, LUZ_SONDAS_EIXO };
    for (int e = 0; e < 3; e++) {
        float ext = mx[e] - mn[e];
        int n = (int)ceilf(ext / LUZ_SONDA_PASSO) + 1;
        s_sp[e] = LUZ_SONDA_PASSO;
        if (n > teto[e]) {
            n = teto[e];
            s_sp[e] = ext / (float)(n - 1);
        }
        s_sn[e] = n < 2 ? 2 : n;
        s_so[e] = mn[e];
    }
    for (int z = 0; z < s_sn[2]; z++)
        for (int y = 0; y < s_sn[1]; y++)
            for (int x = 0; x < s_sn[0]; x++) {
                float q[3] = { s_so[0] + x * s_sp[0], s_so[1] + y * s_sp[1], s_so[2] + z * s_sp[2] };
                Sonda(q, caixas, n_caixas, s_sonda[(z * s_sn[1] + y) * s_sn[0] + x]);
            }
    s_sondas = s_sn[0] * s_sn[1] * s_sn[2];
    return s_sondas;
}

void LuzAssada_SondaCor(const float p[3], float cor[3])
{
    cor[0] = cor[1] = cor[2] = 0.0f;
    if (s_sondas == 0 || s_n == 0) return; /* sem lâmpada (o limpar da troca de sala): nenhuma luz */
    int i[3];
    float t[3];
    for (int e = 0; e < 3; e++) {
        float f = (p[e] - s_so[e]) / s_sp[e];
        if (!(f >= 0.0f) || f > (float)(s_sn[e] - 1)) return; /* fora da grade: longe de todas as lâmpadas */
        int k = (int)f;
        if (k > s_sn[e] - 2) k = s_sn[e] - 2;
        i[e] = k;
        t[e] = f - (float)k;
    }
    for (int c = 0; c < 8; c++) {
        int dx = c & 1, dy = (c >> 1) & 1, dz = c >> 2;
        float w = (dx ? t[0] : 1.0f - t[0]) * (dy ? t[1] : 1.0f - t[1]) * (dz ? t[2] : 1.0f - t[2]);
        const float *s = s_sonda[((i[2] + dz) * s_sn[1] + i[1] + dy) * s_sn[0] + i[0] + dx];
        for (int e = 0; e < 3; e++) cor[e] += s[e] * w;
    }
}

int LuzAssada_TesteSondas(char *msg, int max)
{
    /* guarda as lâmpadas e a grade do jogo e volta com elas no fim */
    Lampada guardadas[LUZ_ASSADAS];
    int gn = s_n, gv = s_versao;
    memcpy(guardadas, s_l, sizeof guardadas);
    s_n = 0;
    int erros = 0;
    /* sem lâmpada: nenhuma sonda, cor 0 */
    float cor[3], p[3] = { 0.0f, 1.0f, 0.0f };
    erros += LuzAssada_Sondas(0, 0) != 0;
    LuzAssada_SondaCor(p, cor);
    erros += cor[0] != 0.0f;
    /* a lâmpada vermelha em (0, 2,5, 0), alcance 5, com sombra; uma parede em x = -3 tapa o lado esquerdo */
    LuzAssada_Por(0.0f, 2.5f, 0.0f, 1.0f, 0.0f, 0.0f, 5.0f, 1);
    Caixa parede = { { -3.2f, 0.0f, -4.0f }, { -2.8f, 5.0f, 4.0f }, 0 };
    int n = LuzAssada_Sondas(&parede, 1);
    erros += n != 6 * LUZ_SONDAS_ALTURA * 6; /* x e z: -5 a 5 a cada 2 m; y: 10 m em 4 sondas */
    /* o boneco anda de x = -6 a 6 (z = 0, o peito a 1 m) de meio em meio metro: a cor sobe até embaixo da lâmpada e desce */
    float pico = 0.0f, x_pico = -99.0f, verde = 0.0f, r_esq = -1.0f, r_dir = -1.0f;
    int desce_errado = 0;
    float ant = 0.0f;
    for (int k = 0; k <= 24; k++) {
        float x = -6.0f + 0.5f * (float)k;
        p[0] = x;
        LuzAssada_SondaCor(p, cor);
        verde += cor[1] + cor[2];
        if (cor[0] > pico) {
            pico = cor[0];
            x_pico = x;
        }
        if (x > 1.0f && cor[0] > ant + 1e-5f) desce_errado++;
        ant = cor[0];
        if (k == 4) r_esq = cor[0]; /* x = -4: atrás da parede */
        if (k == 20) r_dir = cor[0]; /* x = 4: o mesmo alcance, sem parede */
    }
    erros += verde != 0.0f || fabsf(x_pico) > 1.01f || !(pico > 0.2f) || desce_errado;
    erros += r_esq != 0.0f || !(r_dir > 0.0f);
    /* numa sonda a cor é a conta exata; no meio de duas, a média */
    float y1 = s_so[1] + s_sp[1]; /* a 2ª fileira de sondas */
    float q0[3] = { -1.0f, y1, -1.0f }, q1[3] = { 1.0f, y1, -1.0f }, qm[3] = { 0.0f, y1, -1.0f }, c0[3], c1[3], cm[3], exata[3];
    LuzAssada_SondaCor(q0, c0);
    LuzAssada_SondaCor(q1, c1);
    LuzAssada_SondaCor(qm, cm);
    Sonda(q0, &parede, 1, exata);
    erros += fabsf(c0[0] - exata[0]) > 1e-4f || fabsf(cm[0] - 0.5f * (c0[0] + c1[0])) > 1e-4f;
    memcpy(s_l, guardadas, sizeof guardadas);
    s_n = gn;
    s_versao = gv;
    s_sondas = 0; /* a grade do jogo volta na próxima montagem da sala */
    s_versao++;
    snprintf(msg, (size_t)max, "%d sondas; o pico %.3f em x = %.1f (embaixo da lampada), atras da parede %.3f (0), do outro lado %.3f, verde+azul %.3f (0); na sonda %.4f (%.4f), no meio %.4f",
             n, (double)pico, (double)x_pico, (double)r_esq, (double)r_dir, (double)verde, (double)c0[0], (double)exata[0], (double)cm[0]);
    return erros == 0;
}
