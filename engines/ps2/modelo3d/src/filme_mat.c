/*
 * A matemática do Filme 3D no console (item 54a). Ver filme_mat.h. As contas são as mesmas do Studio
 * (Filme3dMatematica.cs); o teste FILMEMAT roda cada uma junto da versão errada do código que o usuário colou no pedido
 * e confere que a errada reprovaria (o Ps2Filme3dTests do Studio confere que as tabelas dos dois lados são iguais).
 */
#include "filme_mat.h"

#include <math.h>
#include <stdio.h>

/* ---------------------------------------------------------------- o SLERP pelo caminho curto */

#define FILME_LIMITE_LINEAR 0.9995f /* o mesmo do tools/captura_pc/esqueleto.q_slerp e do Quaternios.LimiteLinear */

static void FilmeMat_Slerp(const float *a, const float *b, float t, float *s)
{
    float d = a[0] * b[0] + a[1] * b[1] + a[2] * b[2] + a[3] * b[3], sb = 1.0f;
    if (d < 0.0f) {
        sb = -1.0f;
        d = -d;
    }
    float wa, wb;
    if (d > FILME_LIMITE_LINEAR) {
        wa = 1.0f - t;
        wb = t;
    } else {
        float th = acosf(d), sn = sinf(th);
        wa = sinf((1.0f - t) * th) / sn;
        wb = sinf(t * th) / sn;
    }
    float n = 0.0f;
    for (int i = 0; i < 4; i++) {
        s[i] = wa * a[i] + wb * sb * b[i];
        n += s[i] * s[i];
    }
    n = sqrtf(n);
    if (n < 1e-12f) {
        s[0] = s[1] = s[2] = 0.0f;
        s[3] = 1.0f;
        return;
    }
    for (int i = 0; i < 4; i++) s[i] /= n;
}

/* ---------------------------------------------------------------- a grade de tempo */

/* o quadro da grade em que cai a amostra (para baixo) e a primeira amostra do quadro (para cima) */
static long long FilmeMat_Quadro(long long amostra, int taxa, int modo)
{
    long long num = modo == FILME_PAL ? 50 : 60000, den = modo == FILME_PAL ? 1 : 1001;
    return taxa > 0 ? amostra * num / ((long long)taxa * den) : 0;
}

static long long FilmeMat_Amostra(long long quadro, int taxa, int modo)
{
    long long num = modo == FILME_PAL ? 50 : 60000, den = modo == FILME_PAL ? 1 : 1001;
    return (quadro * (long long)taxa * den + num - 1) / num;
}

/* ---------------------------------------------------------------- o Verlet com passo fixo e limite */

static void FilmeCorrente_Iniciar(FilmeCorrente *c, const float (*repouso)[3], int n, float passo, float amortecimento, float rigidez)
{
    if (n > FILME_MAX_ELOS) n = FILME_MAX_ELOS;
    c->n = n;
    c->passo = passo;
    c->amortecimento = amortecimento;
    c->rigidez = rigidez;
    c->gravidade = -9.81f;
    c->acumulado = 0.0f;
    c->descartados = 0;
    for (int i = 0; i < n; i++)
        for (int e = 0; e < 3; e++) {
            c->repouso[i][e] = repouso[i][e] - repouso[0][e];
            c->x[i][e] = c->antes[i][e] = repouso[i][e];
        }
    for (int i = 1; i < n; i++) {
        float d[3] = { repouso[i][0] - repouso[i - 1][0], repouso[i][1] - repouso[i - 1][1], repouso[i][2] - repouso[i - 1][2] };
        c->elo[i] = sqrtf(d[0] * d[0] + d[1] * d[1] + d[2] * d[2]);
    }
}

static void Passo(FilmeCorrente *c, const float *ancora, const float *g)
{
    float h2 = c->passo * c->passo, manter = 1.0f - c->amortecimento;
    for (int e = 0; e < 3; e++) c->x[0][e] = c->antes[0][e] = ancora[e];
    for (int i = 1; i < c->n; i++) {
        const float *r = c->repouso[i];
        for (int e = 0; e < 3; e++) {
            float alvo = ancora[e] + g[e * 3] * r[0] + g[e * 3 + 1] * r[1] + g[e * 3 + 2] * r[2];
            float a = c->rigidez * (alvo - c->x[i][e]) + (e == 1 ? c->gravidade : 0.0f);
            float novo = c->x[i][e] + (c->x[i][e] - c->antes[i][e]) * manter + a * h2;
            c->antes[i][e] = c->x[i][e];
            c->x[i][e] = novo;
        }
    }
    for (int it = 0; it < 4; it++)
        for (int i = 1; i < c->n; i++) {
            float d[3] = { c->x[i][0] - c->x[i - 1][0], c->x[i][1] - c->x[i - 1][1], c->x[i][2] - c->x[i - 1][2] };
            float l = sqrtf(d[0] * d[0] + d[1] * d[1] + d[2] * d[2]);
            if (l < 1e-9f) continue;
            float k = (l - c->elo[i]) / l;
            for (int e = 0; e < 3; e++) {
                if (i == 1) c->x[i][e] -= d[e] * k;
                else {
                    c->x[i - 1][e] += d[e] * k * 0.5f;
                    c->x[i][e] -= d[e] * k * 0.5f;
                }
            }
        }
}

/* anda o tempo de um quadro com a âncora (e o giro dela, 3x3 linha a linha) deste quadro; devolve quantos passos deu */
static int FilmeCorrente_Avancar(FilmeCorrente *c, float dt, const float *ancora, const float *giro)
{
    c->acumulado += dt > 0.0f ? dt : 0.0f;
    int passos = 0;
    while (c->acumulado >= c->passo - 1e-6f && passos < FILME_MAX_PASSOS) {
        Passo(c, ancora, giro);
        c->acumulado -= c->passo;
        passos++;
    }
    if (c->acumulado >= c->passo) {
        int sobra = (int)(c->acumulado / c->passo);
        c->descartados += sobra;
        c->acumulado -= (float)sobra * c->passo;
    }
    return passos;
}

/* ---------------------------------------------------------------- o centro de massa */

/* Dempster (1955, WADC TR 55-159), como publicada por Winter, Biomechanics and Motor Control of Human Movement, 4a ed.
 * (2009), Tabela 4.1: os pontos de cima e de baixo na árvore de 32, a fração da massa e o centro a partir do de cima.
 * A mesma tabela do CentroDeMassa.Tabela do Studio (o Ps2Filme3dTests confere). */
static const struct { int de, ate; float massa, centro; } SEGMENTOS[] = {
    { 7, 9, 0.006f, 0.506f },    /* mão esquerda */
    { 6, 7, 0.016f, 0.430f },    /* antebraço esquerdo */
    { 5, 6, 0.028f, 0.436f },    /* braço esquerdo */
    { 14, 16, 0.006f, 0.506f },  /* mão direita */
    { 13, 14, 0.016f, 0.430f },  /* antebraço direito */
    { 12, 13, 0.028f, 0.436f },  /* braço direito */
    { 20, 21, 0.0145f, 0.50f },  /* pé esquerdo */
    { 19, 20, 0.0465f, 0.433f }, /* perna esquerda */
    { 18, 19, 0.100f, 0.433f },  /* coxa esquerda */
    { 24, 25, 0.0145f, 0.50f },  /* pé direito */
    { 23, 24, 0.0465f, 0.433f }, /* perna direita */
    { 22, 23, 0.100f, 0.433f },  /* coxa direita */
    { 3, 26, 0.081f, 1.000f },   /* cabeça e pescoço */
    { 0, 3, 0.497f, 0.50f },     /* tronco */
};

/* p: os 32 pontos (x, y, z); c: o centro de massa */
static void FilmeMat_CentroDeMassa(const float (*p)[3], float *c)
{
    float m = 0.0f;
    c[0] = c[1] = c[2] = 0.0f;
    for (unsigned s = 0; s < sizeof SEGMENTOS / sizeof SEGMENTOS[0]; s++) {
        for (int e = 0; e < 3; e++)
            c[e] += SEGMENTOS[s].massa * (p[SEGMENTOS[s].de][e] + (p[SEGMENTOS[s].ate][e] - p[SEGMENTOS[s].de][e]) * SEGMENTOS[s].centro);
        m += SEGMENTOS[s].massa;
    }
    for (int e = 0; e < 3; e++) c[e] /= m;
}

/* ---------------------------------------------------------------- FILMEMAT */

static float Ang(const float *a, const float *b)
{
    float d = fabsf(a[0] * b[0] + a[1] * b[1] + a[2] * b[2] + a[3] * b[3]);
    return 2.0f * acosf(d > 1.0f ? 1.0f : d);
}

/* uma pessoa de pé (Y para cima, 1 = o braço direito levantado na horizontal) */
static void Pose(float (*p)[3], int braco)
{
    for (int i = 0; i < 32; i++) p[i][0] = p[i][1] = p[i][2] = 0.0f;
    p[0][1] = 0.95f;
    p[3][1] = 1.45f;
    p[26][1] = 1.62f;
    for (int lado = 0; lado < 2; lado++) {
        float sx = lado == 0 ? 1.0f : -1.0f;
        int b = lado == 0 ? 4 : 11, h = lado == 0 ? 18 : 22;
        const float baixo[7][2] = { { 0.09f, 1.45f }, { 0.19f, 1.43f }, { 0.21f, 1.14f }, { 0.22f, 0.89f }, { 0.22f, 0.84f }, { 0.22f, 0.72f }, { 0.20f, 0.86f } };
        const float alto[7][2] = { { 0.09f, 1.45f }, { 0.19f, 1.43f }, { 0.48f, 1.43f }, { 0.73f, 1.43f }, { 0.78f, 1.43f }, { 0.92f, 1.43f }, { 0.80f, 1.43f } };
        for (int k = 0; k < 7; k++) {
            const float *v = (lado == 1 && braco) ? alto[k] : baixo[k];
            p[b + k][0] = v[0] * sx;
            p[b + k][1] = v[1];
        }
        const float perna[4][2] = { { 0.09f, 0.93f }, { 0.10f, 0.50f }, { 0.10f, 0.08f }, { 0.11f, 0.02f } };
        for (int k = 0; k < 4; k++) {
            p[h + k][0] = perna[k][0] * sx;
            p[h + k][1] = perna[k][1];
        }
    }
}

/* o Verlet errado: o passo é o tempo do quadro, sem limite */
static void VerletErrado(float (*x)[3], float (*antes)[3], const float (*rep)[3], int n, float dt, float rigidez)
{
    for (int i = 1; i < n; i++)
        for (int e = 0; e < 3; e++) {
            float a = rigidez * (rep[i][e] - x[i][e]) + (e == 1 ? -9.81f : 0.0f);
            float novo = x[i][e] + (x[i][e] - antes[i][e]) * 0.98f + a * dt * dt;
            antes[i][e] = x[i][e];
            x[i][e] = novo;
        }
}

int FilmeMat_Teste(char *msg, int max)
{
    int erros = 0;
    /* 1. o SLERP: -b é a mesma rotação que b (10 graus em Y); o meio tem de dar 5 graus, não a volta longa */
    const float h = 0.0872665f / 2.0f; /* a metade de 10 graus */
    const float id[4] = { 0, 0, 0, 1 }, menos_b[4] = { 0, -sinf(h), 0, -cosf(h) }, certo5[4] = { 0, sinf(h / 2.0f), 0, cosf(h / 2.0f) };
    float m[4];
    FilmeMat_Slerp(id, menos_b, 0.5f, m);
    float erro_slerp = Ang(m, certo5);
    if (erro_slerp > 1e-3f) erros++;
    /* a versão errada (sem trocar o sinal): o meio cai do outro lado */
    float th = acosf(id[3] * menos_b[3]), errado[4];
    for (int i = 0; i < 4; i++) errado[i] = (sinf(0.5f * th) * id[i] + sinf(0.5f * th) * menos_b[i]) / sinf(th);
    float erro_errado = Ang(errado, certo5);
    if (erro_errado < 3.0f) erros++;
    /* perto de zero: sem NaN, comprimento 1 */
    const float quase[4] = { 1e-7f, 0, 0, 1 };
    FilmeMat_Slerp(id, quase, 0.5f, m);
    if (!isfinite(m[0]) || !isfinite(m[3]) || fabsf(m[0] * m[0] + m[3] * m[3] - 1.0f) > 1e-5f) erros++;

    /* 2. a grade: 1 hora de áudio a 48.000 Hz (o Galaxy A52s) */
    long long hora = 3600LL * 48000, qn = FilmeMat_Quadro(hora, 48000, FILME_NTSC), qp = FilmeMat_Quadro(hora, 48000, FILME_PAL);
    long long q60 = hora / (48000 / 60); /* a versão errada: 60 Hz exatos */
    if (qn != 215784 || qp != 180000 || q60 - qn != 216) erros++;
    int volta = 0;
    for (long long q = 1; q <= 215784; q += 7919) {
        long long a = FilmeMat_Amostra(q, 48000, FILME_NTSC);
        if (FilmeMat_Quadro(a, 48000, FILME_NTSC) != q || FilmeMat_Quadro(a - 1, 48000, FILME_NTSC) != q - 1) volta++;
    }
    if (volta) erros++;

    /* 3. o Verlet: o mesmo resultado a 60 e a 30 quadros/s (passo fixo); um quadro de meio segundo não explode */
    float rep[5][3], ini[5][3];
    for (int i = 0; i < 5; i++) {
        rep[i][0] = 0.0f;
        rep[i][1] = -0.06f * (float)i;
        rep[i][2] = 0.0f;
        ini[i][0] = 0.06f * (float)i;
        ini[i][1] = ini[i][2] = 0.0f;
    }
    const float zero[3] = { 0, 0, 0 }, g_id[9] = { 1, 0, 0, 0, 1, 0, 0, 0, 1 };
    static FilmeCorrente a60, a30, lenta;
    /* a forma de repouso pendurada; a corrente começa parada na horizontal e cai */
    FilmeCorrente_Iniciar(&a60, (const float (*)[3])rep, 5, 1.0f / 60.0f, 0.02f, 20.0f);
    FilmeCorrente_Iniciar(&a30, (const float (*)[3])rep, 5, 1.0f / 60.0f, 0.02f, 20.0f);
    for (int i = 0; i < 5; i++)
        for (int e = 0; e < 3; e++) a60.x[i][e] = a60.antes[i][e] = a30.x[i][e] = a30.antes[i][e] = ini[i][e];
    for (int q = 0; q < 120; q++) FilmeCorrente_Avancar(&a60, 1.0f / 60.0f, zero, g_id);
    for (int q = 0; q < 60; q++) FilmeCorrente_Avancar(&a30, 1.0f / 30.0f, zero, g_id);
    float dif = 0.0f;
    for (int i = 0; i < 5; i++)
        for (int e = 0; e < 3; e++) dif = fmaxf(dif, fabsf(a60.x[i][e] - a30.x[i][e]));
    if (dif > 1e-4f) erros++;
    float e60[5][3], b60[5][3], e30[5][3], b30[5][3];
    for (int i = 0; i < 5; i++)
        for (int e = 0; e < 3; e++) e60[i][e] = b60[i][e] = e30[i][e] = b30[i][e] = ini[i][e];
    for (int q = 0; q < 120; q++) VerletErrado(e60, b60, (const float (*)[3])rep, 5, 1.0f / 60.0f, 20.0f);
    for (int q = 0; q < 60; q++) VerletErrado(e30, b30, (const float (*)[3])rep, 5, 1.0f / 30.0f, 20.0f);
    float dif_errado = 0.0f;
    for (int i = 0; i < 5; i++)
        for (int e = 0; e < 3; e++) dif_errado = fmaxf(dif_errado, fabsf(e60[i][e] - e30[i][e]));
    if (dif_errado < 1e-3f) erros++;
    FilmeCorrente_Iniciar(&lenta, (const float (*)[3])rep, 5, 1.0f / 60.0f, 0.02f, 400.0f);
    float el[5][3], bl[5][3];
    for (int i = 0; i < 5; i++)
        for (int e = 0; e < 3; e++) el[i][e] = bl[i][e] = ini[i][e];
    int passos_max = 0;
    for (int q = 0; q < 91; q++) {
        float dt = q == 30 ? 0.5f : 1.0f / 60.0f, anc[3] = { sinf((float)q * 0.1f) * 0.3f, 0, 0 };
        int p = FilmeCorrente_Avancar(&lenta, dt, anc, g_id);
        if (p > passos_max) passos_max = p;
        VerletErrado(el, bl, (const float (*)[3])rep, 5, dt, 400.0f);
    }
    float pior_elo = 0.0f, longe = 0.0f;
    for (int i = 1; i < 5; i++) {
        float d[3] = { lenta.x[i][0] - lenta.x[i - 1][0], lenta.x[i][1] - lenta.x[i - 1][1], lenta.x[i][2] - lenta.x[i - 1][2] };
        pior_elo = fmaxf(pior_elo, fabsf(sqrtf(d[0] * d[0] + d[1] * d[1] + d[2] * d[2]) - lenta.elo[i]) / lenta.elo[i]);
        float r = sqrtf(el[i][0] * el[i][0] + el[i][1] * el[i][1] + el[i][2] * el[i][2]);
        longe = isfinite(r) ? fmaxf(longe, r) : 1e9f;
    }
    if (!isfinite(pior_elo) || pior_elo > 0.03f || passos_max > FILME_MAX_PASSOS || lenta.descartados <= 0) erros++;
    if (longe < 10.0f) erros++; /* a versão errada tinha de explodir */

    /* 4. o centro de massa: a soma das massas, a pose simétrica e o braço levantado (contra a média dos 32 pontos) */
    float soma = 0.0f;
    for (unsigned s = 0; s < sizeof SEGMENTOS / sizeof SEGMENTOS[0]; s++) soma += SEGMENTOS[s].massa;
    static float pe[32][3], pb[32][3];
    Pose(pe, 0);
    Pose(pb, 1);
    float c0[3], c1[3], me0 = 0.0f, me1 = 0.0f;
    FilmeMat_CentroDeMassa((const float (*)[3])pe, c0);
    FilmeMat_CentroDeMassa((const float (*)[3])pb, c1);
    for (int i = 0; i < 32; i++) {
        me0 += pe[i][1] / 32.0f;
        me1 += pb[i][1] / 32.0f;
    }
    float sobe = c1[1] - c0[1], sobe_media = me1 - me0;
    if (fabsf(soma - 1.0f) > 1e-4f || fabsf(c0[0]) > 1e-5f || sobe < 0.01f || sobe > 0.05f || fabsf(sobe_media - sobe) < 0.01f) erros++;

    snprintf(msg, (size_t)max,
             "slerp %.4f rad (errado %.2f); grade 1h a 48kHz %d NTSC %d PAL (+%d a 60Hz); verlet 60x30fps %.5f m (errado %.3f), "
             "0,5s: %d passos %d fora, elos %.3f (errado %.0f m); CM soma %.3f sobe %.4f (media %.4f)",
             (double)erro_slerp, (double)erro_errado, (int)qn, (int)qp, (int)(q60 - qn), (double)dif, (double)dif_errado, passos_max, lenta.descartados,
             (double)pior_elo, (double)(longe > 1e8f ? 1e9f : longe), (double)soma, (double)sobe, (double)sobe_media);
    return erros == 0;
}
