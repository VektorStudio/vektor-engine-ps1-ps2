#include "clima.h"
#include "camada2d.h"
#include "som.h"

#include <math.h>
#include <stdio.h>

#define CAIXA_MEIA 6.0f  /* a meia largura da caixa em volta da câmera (x e z) */
#define CAIXA_BAIXO 4.0f /* abaixo da câmera */
#define CAIXA_ALTO 6.0f  /* acima dela */
#define DT (1.0f / 60.0f)

typedef struct {
    float p[3];
    float fase;
} Gota;

typedef struct {
    float p[3], raio;
    int viva;
} Poca;

typedef struct {
    float p[3], t; /* t: o tempo de vida que sobra (s) */
} Respingo;

static int s_tipo;
static float s_int, s_vento[2];
static Gota s_g[CLIMA_GOTAS];
static int s_iniciado;
static Poca s_poca[CLIMA_POCAS];
static Respingo s_resp[CLIMA_RESPINGOS];
static int s_resp_prox;
static float s_cam[3], s_yaw, s_chao;
static int s_clarao;              /* quadros que faltam do clarão */
static float s_trovao_t = -1.0f;  /* segundos para o trovão (< 0: nenhum) */
static int s_trovao_som = -1, s_trovao_vol = 100;
static float s_auto_min, s_auto_max, s_auto_t;
static int s_auto_som = -1, s_auto_vol = 100;
static u32 s_sorteio = 12345u;
static int s_trovoes_tocados;     /* para o teste */
static int s_brilho;              /* o clarão deste quadro (0 a 128) */
static int s_respingos_total;     /* os respingos criados (para o teste) */

static float Sorteio(void)
{
    s_sorteio = s_sorteio * 1103515245u + 12345u;
    return (float)((s_sorteio >> 8) & 0xFFFFu) / 65535.0f;
}

static void Espalhar(void)
{
    for (int i = 0; i < CLIMA_GOTAS; i++) {
        s_g[i].p[0] = s_cam[0] + (Sorteio() * 2.0f - 1.0f) * CAIXA_MEIA;
        s_g[i].p[1] = s_cam[1] - CAIXA_BAIXO + Sorteio() * (CAIXA_BAIXO + CAIXA_ALTO);
        s_g[i].p[2] = s_cam[2] + (Sorteio() * 2.0f - 1.0f) * CAIXA_MEIA;
        s_g[i].fase = Sorteio() * 6.2831853f;
    }
    s_iniciado = 1;
}

void Clima_Tipo(int tipo, float intensidade, float vento_x, float vento_z)
{
    s_tipo = tipo == CLIMA_CHUVA || tipo == CLIMA_NEVE ? tipo : CLIMA_NADA;
    s_int = intensidade < 0.0f ? 0.0f : (intensidade > 1.0f ? 1.0f : intensidade);
    s_vento[0] = vento_x;
    s_vento[1] = vento_z;
    if (!s_iniciado) Espalhar();
}

int Clima_TipoAtual(void) { return s_tipo; }

float Clima_Intensidade(void) { return s_tipo == CLIMA_NADA ? 0.0f : s_int; }

void Clima_Vento(float *x, float *z)
{
    *x = s_vento[0];
    *z = s_vento[1];
}

void Clima_Relampago(float atraso, int som_trovao, int volume)
{
    s_clarao = 10;
    s_trovao_t = atraso < 0.0f ? 0.0f : atraso;
    s_trovao_som = som_trovao;
    s_trovao_vol = volume;
}

void Clima_RelampagoAuto(float min, float max, int som_trovao, int volume)
{
    s_auto_min = min > 0.0f ? min : 0.0f;
    s_auto_max = max > s_auto_min ? max : s_auto_min;
    s_auto_som = som_trovao;
    s_auto_vol = volume;
    s_auto_t = s_auto_min + Sorteio() * (s_auto_max - s_auto_min);
}

int Clima_Poca(float x, float y, float z, float raio)
{
    for (int i = 0; i < CLIMA_POCAS; i++)
        if (!s_poca[i].viva) {
            s_poca[i].p[0] = x;
            s_poca[i].p[1] = y;
            s_poca[i].p[2] = z;
            s_poca[i].raio = raio;
            s_poca[i].viva = 1;
            return i;
        }
    return -1;
}

void Clima_PocasLimpar(void)
{
    for (int i = 0; i < CLIMA_POCAS; i++) s_poca[i].viva = 0;
    for (int i = 0; i < CLIMA_RESPINGOS; i++) s_resp[i].t = 0.0f;
}

static int Ativas(void) { return s_tipo == CLIMA_NADA ? 0 : (int)(CLIMA_GOTAS * s_int + 0.5f); }

static void Respingar(float x, float y, float z)
{
    Respingo *r = &s_resp[s_resp_prox];
    s_resp_prox = (s_resp_prox + 1) % CLIMA_RESPINGOS;
    r->p[0] = x;
    r->p[1] = y + 0.01f;
    r->p[2] = z;
    r->t = 0.3f;
    s_respingos_total++;
}

void Clima_Quadro(float cx, float cy, float cz, float yaw, float chao_y)
{
    s_cam[0] = cx;
    s_cam[1] = cy;
    s_cam[2] = cz;
    s_yaw = yaw;
    s_chao = chao_y;
    if (!s_iniciado) Espalhar();
    int n = Ativas();
    float vy = s_tipo == CLIMA_CHUVA ? -9.0f : -1.2f;
    for (int i = 0; i < n; i++) {
        Gota *g = &s_g[i];
        float vx = s_vento[0], vz = s_vento[1];
        if (s_tipo == CLIMA_NEVE) {
            g->fase += DT * 2.0f;
            vx += 0.4f * sinf(g->fase);
            vz += 0.4f * cosf(g->fase * 0.7f);
        }
        g->p[0] += vx * DT;
        g->p[1] += vy * DT;
        g->p[2] += vz * DT;
        /* a volta da caixa em torno da câmera */
        float base = cy - CAIXA_BAIXO, topo = cy + CAIXA_ALTO;
        if (g->p[1] < chao_y || g->p[1] < base) {
            /* a chuva bate numa poça: o respingo */
            if (s_tipo == CLIMA_CHUVA)
                for (int k = 0; k < CLIMA_POCAS; k++) {
                    const Poca *pc = &s_poca[k];
                    float dx = g->p[0] - pc->p[0], dz = g->p[2] - pc->p[2];
                    if (pc->viva && dx * dx + dz * dz < pc->raio * pc->raio) {
                        Respingar(g->p[0], pc->p[1], g->p[2]);
                        break;
                    }
                }
            g->p[1] += topo - (g->p[1] < chao_y ? chao_y : base);
        } else if (g->p[1] > topo) g->p[1] -= topo - base;
        for (int e = 0; e < 3; e += 2) {
            float c = e == 0 ? cx : cz;
            if (g->p[e] < c - CAIXA_MEIA) g->p[e] += 2.0f * CAIXA_MEIA;
            else if (g->p[e] > c + CAIXA_MEIA) g->p[e] -= 2.0f * CAIXA_MEIA;
        }
    }
    for (int i = 0; i < CLIMA_RESPINGOS; i++)
        if (s_resp[i].t > 0.0f) s_resp[i].t -= DT;
    /* o relâmpago automático */
    if (s_auto_max > 0.0f) {
        s_auto_t -= DT;
        if (s_auto_t <= 0.0f) {
            Clima_Relampago(0.5f + Sorteio() * 2.5f, s_auto_som, s_auto_vol);
            s_auto_t = s_auto_min + Sorteio() * (s_auto_max - s_auto_min);
        }
    }
    /* o clarão: forte, apaga, volta mais fraco (o piscar de um raio), no item mais de cima da camada 2D */
    s_brilho = 0;
    if (s_clarao > 0) {
        static const int brilho[10] = { 0, 30, 60, 90, 0, 0, 70, 110, 120, 110 };
        s_clarao--;
        s_brilho = brilho[s_clarao];
        if (s_brilho > 0) C2d_Retangulo(C2D_MAX - 1, 0, 0, 640, 448, 220, 225, 255, s_brilho);
        else C2d_Apagar(C2D_MAX - 1);
    }
    if (s_trovao_t >= 0.0f) {
        s_trovao_t -= DT;
        if (s_trovao_t < 0.0f) {
            if (s_trovao_som >= 0) Som_Tocar(s_trovao_som, s_trovao_vol);
            s_trovoes_tocados++;
        }
    }
}

int Clima_Clarao(void) { return s_brilho; }

static int s_nv;

static void Vertice(VECTOR *pos, VECTOR *st, u32 (*cor_i)[4], VECTOR *cor, float x, float y, float z, float s, float t,
                    const float *rgb, float alfa)
{
    int i = s_nv++;
    pos[i][0] = x;
    pos[i][1] = y;
    pos[i][2] = z;
    pos[i][3] = 1.0f;
    st[i][0] = s;
    st[i][1] = t;
    st[i][2] = 1.0f;
    st[i][3] = 0.0f;
    for (int e = 0; e < 3; e++) {
        cor[i][e] = rgb[e];
        cor_i[i][e] = (u32)(rgb[e] * 128.0f + 0.5f);
    }
    cor[i][3] = alfa;
    cor_i[i][3] = (u32)(alfa * 128.0f + 0.5f);
}

/* um quadrado de 4 cantos (a, b, c, d em volta) com a textura dada pelos cantos (s0..s1) */
static void Quad(VECTOR *pos, VECTOR *st, u32 (*cor_i)[4], VECTOR *cor, const float p[4][3], float s0, float s1, const float *rgb, float alfa)
{
    static const int ordem[6] = { 0, 1, 2, 0, 2, 3 };
    static const float us[4] = { 0, 1, 1, 0 }, vs[4] = { 0, 0, 1, 1 };
    for (int k = 0; k < 6; k++) {
        int v = ordem[k];
        float s = s0 + (s1 - s0) * us[v], t = s0 + (s1 - s0) * vs[v];
        Vertice(pos, st, cor_i, cor, p[v][0], p[v][1], p[v][2], s, t, rgb, alfa);
    }
}

int Clima_Montar(VECTOR *pos, VECTOR *st, u32 (*cor_i)[4], VECTOR *cor, float *mn, float *mx)
{
    s_nv = 0;
    /* o lado para a câmera (a perpendicular a para onde ela olha, no chão) */
    float lx = cosf(s_yaw), lz = -sinf(s_yaw);
    int n = Ativas();
    if (s_tipo == CLIMA_CHUVA) {
        static const float rgb[3] = { 0.60f, 0.68f, 0.80f };
        float largura = 0.0028f;
        for (int i = 0; i < n; i++) {
            const float *g = s_g[i].p;
            float dx = g[0] - s_cam[0], dz = g[2] - s_cam[2];
            float d2 = dx * dx + dz * dz;
            float perto = d2 < 1.0f ? 0.25f : (d2 < 2.25f ? 0.25f + 0.75f * ((d2 - 1.0f) / 1.25f) : 1.0f);
            float var = 0.82f + 0.36f * (0.5f + 0.5f * sinf(s_g[i].fase * 3.1f));
            float comp = 0.27f * var;
            float alfa = 0.14f * perto * (0.75f + 0.25f * var);
            /* o risco vai da gota para cima (fino, suave e discreto na iluminação noturna) */
            float tx = -s_vento[0] * 0.032f * var, ty = comp, tz = -s_vento[1] * 0.032f * var;
            float lw = largura * (0.75f + 0.25f * var);
            float p[4][3] = {
                { g[0] - lx * lw, g[1], g[2] - lz * lw },
                { g[0] + lx * lw, g[1], g[2] + lz * lw },
                { g[0] + lx * lw + tx, g[1] + ty, g[2] + lz * lw + tz },
                { g[0] - lx * lw + tx, g[1] + ty, g[2] - lz * lw + tz },
            };
            Quad(pos, st, cor_i, cor, p, 0.45f, 0.55f, rgb, alfa);
        }
    } else if (s_tipo == CLIMA_NEVE) {
        static const float rgb[3] = { 0.95f, 0.95f, 1.0f };
        float h = 0.03f;
        for (int i = 0; i < n; i++) {
            const float *g = s_g[i].p;
            float p[4][3] = {
                { g[0] - lx * h, g[1] - h, g[2] - lz * h },
                { g[0] + lx * h, g[1] - h, g[2] + lz * h },
                { g[0] + lx * h, g[1] + h, g[2] + lz * h },
                { g[0] - lx * h, g[1] + h, g[2] - lz * h },
            };
            Quad(pos, st, cor_i, cor, p, 0.0f, 1.0f, rgb, 0.8f);
        }
    }
    /* as poças: a mancha escura no chão (a textura redonda inteira) */
    for (int k = 0; k < CLIMA_POCAS; k++) {
        const Poca *pc = &s_poca[k];
        if (!pc->viva) continue;
        static const float rgb[3] = { 0.04f, 0.05f, 0.07f };
        float y = pc->p[1] + 0.01f, r = pc->raio;
        float p[4][3] = { { pc->p[0] - r, y, pc->p[2] - r }, { pc->p[0] + r, y, pc->p[2] - r }, { pc->p[0] + r, y, pc->p[2] + r }, { pc->p[0] - r, y, pc->p[2] + r } };
        Quad(pos, st, cor_i, cor, p, 0.0f, 1.0f, rgb, 0.6f);
    }
    /* os respingos: crescem e somem em 0,3 s */
    for (int i = 0; i < CLIMA_RESPINGOS; i++) {
        const Respingo *rs = &s_resp[i];
        if (rs->t <= 0.0f) continue;
        static const float rgb[3] = { 0.85f, 0.9f, 1.0f };
        float vida = rs->t / 0.3f, r = 0.03f + 0.12f * (1.0f - vida);
        float y = rs->p[1] + 0.005f;
        float p[4][3] = { { rs->p[0] - r, y, rs->p[2] - r }, { rs->p[0] + r, y, rs->p[2] - r }, { rs->p[0] + r, y, rs->p[2] + r }, { rs->p[0] - r, y, rs->p[2] + r } };
        Quad(pos, st, cor_i, cor, p, 0.0f, 1.0f, rgb, 0.7f * vida);
    }
    if (s_nv > 0 && mn && mx) {
        for (int e = 0; e < 3; e++) mn[e] = mx[e] = pos[0][e];
        for (int i = 1; i < s_nv; i++)
            for (int e = 0; e < 3; e++) {
                if (pos[i][e] < mn[e]) mn[e] = pos[i][e];
                if (pos[i][e] > mx[e]) mx[e] = pos[i][e];
            }
    }
    return s_nv;
}

int Clima_Teste(char *msg, int max)
{
    static VECTOR pos[CLIMA_VERTS] __attribute__((aligned(16))), st[CLIMA_VERTS] __attribute__((aligned(16)));
    static VECTOR cor[CLIMA_VERTS] __attribute__((aligned(16)));
    static u32 cor_i[CLIMA_VERTS][4] __attribute__((aligned(16)));
    int ok = 1;
    const char *falhou = "";
    float mn[3], mx[3];
    Clima_PocasLimpar();
    /* desligado: nada */
    Clima_Tipo(CLIMA_NADA, 1.0f, 0.0f, 0.0f);
    Clima_Quadro(0.0f, 1.5f, 0.0f, 0.0f, 0.0f);
    if (Clima_Montar(pos, st, cor_i, cor, mn, mx) != 0) ok = 0, falhou = "desligado desenhou";
    /* chuva pela metade: 80 gotas; 300 quadros andando a câmera: nenhuma gota fora da caixa */
    Clima_Tipo(CLIMA_CHUVA, 0.5f, 1.0f, 0.0f);
    float cx = 0.0f;
    for (int q = 0; q < 300; q++) {
        cx += 0.05f;
        Clima_Quadro(cx, 1.5f, 0.0f, 0.0f, -100.0f);
    }
    int n = Clima_Montar(pos, st, cor_i, cor, mn, mx);
    if (ok && n != (CLIMA_GOTAS / 2) * 6) ok = 0, falhou = "quantidade";
    for (int i = 0; ok && i < CLIMA_GOTAS / 2; i++) {
        const float *g = s_g[i].p;
        if (g[0] < cx - CAIXA_MEIA - 0.01f || g[0] > cx + CAIXA_MEIA + 0.01f || g[1] < 1.5f - CAIXA_BAIXO - 0.2f || g[1] > 1.5f + CAIXA_ALTO + 0.2f)
            ok = 0, falhou = "gota fora da caixa";
    }
    /* o risco de lado para a câmera (yaw 0: olha para +Z, o lado é o X): os 2 cantos de baixo só diferem em X */
    if (ok && (fabsf(pos[0][2] - pos[1][2]) > 1e-4f || fabsf(pos[0][0] - pos[1][0]) < 0.003f)) ok = 0, falhou = "risco virado";
    /* a poça: no chão, com respingos depois de chover em cima dela */
    Clima_Poca(cx, 0.0f, 0.0f, 3.0f);
    Clima_Tipo(CLIMA_CHUVA, 1.0f, 0.0f, 0.0f);
    /* (o respingo nasce com 0,3 s e o mesmo quadro já desconta 1/60: conta os criados, não o tempo que sobra) */
    int antes_resp = s_respingos_total;
    for (int q = 0; q < 120; q++) Clima_Quadro(cx, 1.5f, 0.0f, 0.0f, 0.0f);
    int respingos = s_respingos_total - antes_resp;
    if (ok && respingos == 0) ok = 0, falhou = "sem respingos na poca";
    /* o relâmpago: o clarão já no 1º quadro e o trovão (sem som) depois de 1 s = no 61º quadro */
    int antes = s_trovoes_tocados, quadro_trovao = -1, clarao = 0;
    Clima_Relampago(1.0f, -1, 0);
    for (int q = 1; q <= 80; q++) {
        Clima_Quadro(cx, 1.5f, 0.0f, 0.0f, 0.0f);
        if (Clima_Clarao() > 0) clarao++;
        if (quadro_trovao < 0 && s_trovoes_tocados > antes) quadro_trovao = q;
    }
    if (ok && (clarao == 0 || quadro_trovao < 60 || quadro_trovao > 62)) ok = 0, falhou = "relampago";
    if (msg) snprintf(msg, (size_t)max, "%d gotas na caixa, %d respingos, clarao %d quadros, trovao no quadro %d%s%s", CLIMA_GOTAS / 2,
                      respingos, clarao, quadro_trovao, ok ? "" : " falhou: ", falhou);
    Clima_Tipo(CLIMA_NADA, 0.0f, 0.0f, 0.0f);
    Clima_PocasLimpar();
    C2d_Apagar(C2D_MAX - 1);
    return ok;
}
