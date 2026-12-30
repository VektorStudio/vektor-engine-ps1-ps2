#include "luz_viva.h"

#include <math.h>
#include <stdio.h>
#include <string.h>

#define COS_DENTRO 0.9781f /* 12 graus: o miolo do facho */
#define COS_FORA 0.8829f   /* 28 graus: onde o facho acaba */
#define SEN_FORA 0.4695f

typedef struct {
    float p[3], cor[3], alcance, inv_r2, hz, fundo, forca;
} Pontual;

static Pontual s_l[LUZ_VIVAS_SETOR];
static struct {
    int ligada, acesa; /* pedida pelo jogo; a lanterna do jogador acesa neste quadro */
    float p[3], dir[3], cor[3], alcance, alcance2, inv_alcance2;
} s_lan;
static int s_versao;

int LuzViva_Versao(void) { return s_versao; }

void LuzViva_Limpar(void)
{
    memset(s_l, 0, sizeof s_l);
    memset(&s_lan, 0, sizeof s_lan);
    s_versao++;
}

int LuzViva_Por(int i, float x, float y, float z, float r, float g, float b, float alcance, float pisca_hz, float fundo)
{
    if (i < 0 || i >= LUZ_VIVAS_SETOR) return 0;
    Pontual *l = &s_l[i];
    s_versao++;
    if (!(alcance > 0.0f)) {
        memset(l, 0, sizeof *l);
        return 1;
    }
    l->p[0] = x;
    l->p[1] = y;
    l->p[2] = z;
    l->cor[0] = r;
    l->cor[1] = g;
    l->cor[2] = b;
    l->alcance = alcance;
    l->inv_r2 = 1.0f / (alcance * alcance);
    l->hz = pisca_hz > 0.0f ? pisca_hz : 0.0f;
    l->fundo = fundo < 0.0f ? 0.0f : fundo > 1.0f ? 1.0f : fundo;
    l->forca = 1.0f;
    return 1;
}

void LuzViva_Lanterna(int ligar, float alcance, float r, float g, float b)
{
    s_lan.ligada = ligar && alcance > 0.0f;
    s_lan.alcance = alcance;
    s_lan.alcance2 = alcance * alcance;
    s_lan.inv_alcance2 = s_lan.ligada ? 1.0f / s_lan.alcance2 : 0.0f;
    s_lan.cor[0] = r;
    s_lan.cor[1] = g;
    s_lan.cor[2] = b;
    s_versao++;
}

void LuzViva_Facho(int acesa, const float *origem, const float *direcao)
{
    acesa = acesa ? 1 : 0;
    int mudou = acesa != s_lan.acesa;
    s_lan.acesa = acesa;
    for (int e = 0; e < 3; e++) {
        mudou |= s_lan.p[e] != origem[e] || s_lan.dir[e] != direcao[e];
        s_lan.p[e] = origem[e];
        s_lan.dir[e] = direcao[e];
    }
    if (mudou && s_lan.ligada) s_versao++;
}

void LuzViva_Quadro(int quadro)
{
    for (int i = 0; i < LUZ_VIVAS_SETOR; i++) {
        Pontual *l = &s_l[i];
        if (!(l->alcance > 0.0f)) continue;
        /* um seno por luz por quadro (não por vértice) */
        float f = l->hz > 0.0f ? l->fundo + (1.0f - l->fundo) * (0.5f + 0.5f * sinf(6.2831853f * l->hz * (float)quadro * (1.0f / 60.0f))) : 1.0f;
        if (f != l->forca) s_versao++;
        l->forca = f;
    }
}

int LuzViva_Ativas(void)
{
    int n = s_lan.ligada && s_lan.acesa ? 1 : 0;
    for (int i = 0; i < LUZ_VIVAS_SETOR; i++) n += s_l[i].alcance > 0.0f;
    return n;
}

int LuzViva_Pedidas(void)
{
    int n = s_lan.ligada ? 1 : 0;
    for (int i = 0; i < LUZ_VIVAS_SETOR; i++) n += s_l[i].alcance > 0.0f;
    return n;
}

static int EsferaTocaCaixa(const float *c, float r, const float *mn, const float *mx)
{
    float d2 = 0.0f;
    for (int e = 0; e < 3; e++) {
        float d = c[e] < mn[e] ? mn[e] - c[e] : c[e] > mx[e] ? c[e] - mx[e] : 0.0f;
        d2 += d * d;
    }
    return d2 < r * r;
}

int LuzViva_TocaCaixa(const float *mn, const float *mx)
{
    for (int i = 0; i < LUZ_VIVAS_SETOR; i++)
        if (s_l[i].alcance > 0.0f && EsferaTocaCaixa(s_l[i].p, s_l[i].alcance, mn, mx)) return 1;
    /* a lanterna: a esfera que envolve o cone dela (o bico e a boca de 28 graus no fim do alcance): o centro a 0,6415 do
     * alcance na frente, o raio igual. Nada atrás do jogador entra. */
    if (!s_lan.ligada || !s_lan.acesa) return 0;
    float r = 0.6415f * s_lan.alcance;
    const float c[3] = { s_lan.p[0] + s_lan.dir[0] * r, s_lan.p[1] + s_lan.dir[1] * r, s_lan.p[2] + s_lan.dir[2] * r };
    if (!EsferaTocaCaixa(c, r, mn, mx)) return 0;
    /* dentro da esfera, o cone: a esfera que envolve a caixa tem de chegar à lateral dele (do centro dela à lateral são
     * lado x cos 28 - eixo x sen 28; comparado ao quadrado, sem a raiz). O que fica ao lado do facho sai. */
    float h2 = 0.0f, d2 = 0.0f, ax = 0.0f;
    for (int e = 0; e < 3; e++) {
        float h = (mx[e] - mn[e]) * 0.5f, v = (mn[e] + mx[e]) * 0.5f - s_lan.p[e];
        h2 += h * h;
        d2 += v * v;
        ax += v * s_lan.dir[e];
    }
    float lim = sqrtf(h2) + ax * SEN_FORA;
    return lim > 0.0f && (d2 - ax * ax) * (COS_FORA * COS_FORA) < lim * lim;
}

/* A luz viva que chega a um vértice, somada em c (r, g, b). As recusas baratas vêm primeiro (fora do alcance, de costas,
 * fora do cone): a maior parte dos vértices de um pedaço alcançado sai sem a raiz nem a divisão. */
static inline void Vertice(float *c, const float *pos, const float *nrm)
{
    for (int i = 0; i < LUZ_VIVAS_SETOR; i++) {
        const Pontual *l = &s_l[i];
        if (!(l->alcance > 0.0f)) continue;
        float dx = l->p[0] - pos[0], dy = l->p[1] - pos[1], dz = l->p[2] - pos[2];
        float d2 = dx * dx + dy * dy + dz * dz;
        float cai = 1.0f - d2 * l->inv_r2;
        if (cai <= 0.0f) continue;
        float nl = nrm[0] * dx + nrm[1] * dy + nrm[2] * dz; /* N.L vezes a distância */
        if (nl <= 0.0f) continue;
        /* (1 - d²/R²)² x N.L / (1 + 0,15 d) com uma divisão só (N.L = nl / d) */
        float f = cai * cai * nl * l->forca / (sqrtf(d2) + 0.15f * d2 + 1e-4f);
        c[0] += l->cor[0] * f;
        c[1] += l->cor[1] * f;
        c[2] += l->cor[2] * f;
    }
    if (!s_lan.ligada || !s_lan.acesa) return;
    float vx = pos[0] - s_lan.p[0], vy = pos[1] - s_lan.p[1], vz = pos[2] - s_lan.p[2];
    float ax = vx * s_lan.dir[0] + vy * s_lan.dir[1] + vz * s_lan.dir[2]; /* a distância ao longo do facho */
    if (ax <= 0.0f) return;
    float d2 = vx * vx + vy * vy + vz * vz;
    if (d2 >= s_lan.alcance2 || ax * ax <= COS_FORA * COS_FORA * d2) return; /* (o cosseno ao quadrado: sem a raiz) */
    float nl = -(nrm[0] * vx + nrm[1] * vy + nrm[2] * vz); /* N.L vezes a distância */
    if (nl <= 0.0f) return;
    float inv_d = 1.0f / sqrtf(d2 + 1e-4f), d = d2 * inv_d;
    float t = (ax * inv_d - COS_FORA) * (1.0f / (COS_DENTRO - COS_FORA));
    if (t > 1.0f) t = 1.0f;
    float cone = t * t * (3.0f - 2.0f * t);
    /* o fim do alcance sem degrau: a queda quadrada (1 - d²/A²) por cima da queda do prompt */
    float f = cone * nl * inv_d * 1.45f * (1.0f - d2 * s_lan.inv_alcance2) / (1.0f + 0.06f * d + 0.012f * d2);
    c[0] += s_lan.cor[0] * f;
    c[1] += s_lan.cor[1] * f;
    c[2] += s_lan.cor[2] * f;
}

void LuzViva_Somar(float *cor, const float *pos, const float *nrm) { Vertice(cor, pos, nrm); }

void LuzViva_Pintar(unsigned int *ci, float *viva, const float *cor, const float *pos, const float *nrm, int n)
{
    for (int v = 0; v < n; v++, ci += 4, viva += 4, cor += 4, pos += 4, nrm += 4) {
        float c[3] = { cor[0], cor[1], cor[2] };
        Vertice(c, pos, nrm);
        for (int e = 0; e < 3; e++) {
            viva[e] = c[e];
            int i = (int)(c[e] * 128.0f);
            ci[e] = i > 255 ? 255u : (unsigned int)i; /* 128 = a cor da textura; até 255 = quase 2 vezes */
        }
        viva[3] = cor[3];
        ci[3] = 0x80;
    }
}

static int Perto(float a, float b) { return fabsf(a - b) < 0.002f; }

int LuzViva_Teste(char *msg, int max)
{
    int erros = 0;
    LuzViva_Limpar();
    erros += LuzViva_Ativas() != 0;
    /* 1: a pontual branca em (0, 2, 0), alcance 4; o chão embaixo dela: d = 2, (1 - 4/16)² / (1 + 0,3) = 0,4327 */
    LuzViva_Por(0, 0, 2, 0, 1, 1, 1, 4, 0, 0);
    const float chao[3] = { 0, 0, 0 }, cima[3] = { 0, 1, 0 }, baixo[3] = { 0, -1, 0 };
    float c[3] = { 0.25f, 0.25f, 0.25f };
    LuzViva_Somar(c, chao, cima);
    float pontual = c[0];
    erros += !Perto(c[0], 0.25f + 0.5625f / 1.3f);
    /* 2: de costas para a luz e 3: fora do alcance: só a cor que já tinha */
    float c2[3] = { 0.25f, 0.25f, 0.25f }, c3[3] = { 0.25f, 0.25f, 0.25f };
    const float longe[3] = { 5, 0, 0 };
    LuzViva_Somar(c2, chao, baixo);
    LuzViva_Somar(c3, longe, cima);
    erros += c2[0] != 0.25f || c3[0] != 0.25f;
    /* 4: a caixa a 10 m não é tocada; a que está embaixo, sim */
    const float mn1[3] = { 10, 0, 0 }, mx1[3] = { 11, 1, 1 }, mn2[3] = { -1, -1, -1 }, mx2[3] = { 1, 0, 1 };
    erros += LuzViva_TocaCaixa(mn1, mx1) != 0 || LuzViva_TocaCaixa(mn2, mx2) != 1;
    /* 5: piscando a 1 Hz com o fundo 0,2: no quadro 15 (o alto do seno) a força é 1; no 45 (o baixo), 0,2 */
    LuzViva_Por(0, 0, 2, 0, 1, 1, 1, 4, 1, 0.2f);
    float alto[3] = { 0, 0, 0 }, fraco[3] = { 0, 0, 0 };
    LuzViva_Quadro(15);
    LuzViva_Somar(alto, chao, cima);
    LuzViva_Quadro(45);
    LuzViva_Somar(fraco, chao, cima);
    erros += !Perto(alto[0], 0.5625f / 1.3f) || !Perto(fraco[0], 0.2f * 0.5625f / 1.3f);
    /* 6: a lanterna em (0, 1, 0) olhando para +Z, alcance 10: a parede a 4 m no eixo acende; o ponto a 45 graus, não */
    LuzViva_Limpar();
    const float orig[3] = { 0, 1, 0 }, dir[3] = { 0, 0, 1 };
    LuzViva_Lanterna(1, 10, 1, 1, 1);
    LuzViva_Facho(1, orig, dir);
    const float parede[3] = { 0, 1, 4 }, lado[3] = { 4, 1, 4 }, para_tras[3] = { 0, 0, -1 };
    float c6[3] = { 0, 0, 0 }, c7[3] = { 0, 0, 0 };
    LuzViva_Somar(c6, parede, para_tras);
    LuzViva_Somar(c7, lado, para_tras);
    erros += !Perto(c6[0], 1.45f * (1.0f - 0.16f) / (1.0f + 0.24f + 0.192f)) || c7[0] != 0.0f || LuzViva_Ativas() != 1;
    /* 7: a caixa atrás da lanterna fica de fora (a esfera do cone); a que está 6 m à frente, dentro; a que está ao lado
     * do facho (5 m para o lado, a 2,5 m), dentro da esfera e fora do cone, de fora */
    const float mn3[3] = { -1, 0, -3 }, mx3[3] = { 1, 2, -1 }, mn4[3] = { -1, 0, 6 }, mx4[3] = { 1, 2, 7 };
    const float mn5[3] = { 5, 0, 2 }, mx5[3] = { 6, 2, 3 };
    erros += LuzViva_TocaCaixa(mn3, mx3) != 0 || LuzViva_TocaCaixa(mn4, mx4) != 1 || LuzViva_TocaCaixa(mn5, mx5) != 0;
    /* 8: a pintura em lote: a parede a 4 m com a cor 0,25 sai 0,25 + 0,85 = 140 em 128; a cor 1,9 bate no teto de 255;
     * a cor em float guarda a soma sem o teto */
    const float pc[8] = { 0.25f, 0.25f, 0.25f, 1.0f, 1.9f, 1.9f, 1.9f, 1.0f }, pp[8] = { 0, 1, 4, 1, 0, 1, 4, 1 }, pn[8] = { 0, 0, -1, 0, 0, 0, -1, 0 };
    unsigned int pi[8];
    float pv[8];
    LuzViva_Pintar(pi, pv, pc, pp, pn, 2);
    erros += pi[0] != (unsigned int)((0.25f + c6[0]) * 128.0f) || pi[3] != 0x80 || pi[4] != 255 || !Perto(pv[0], 0.25f + c6[0]) || !Perto(pv[4], 1.9f + c6[0]);
    LuzViva_Limpar();
    /* (em milésimos: sem double no printf) */
    snprintf(msg, max, "em milesimos: a pontual a 2 m soma %d, de costas e fora do alcance nada; piscando de %d a %d; a lanterna a 4 m soma %d e fora do cone 0; %d erro(s)",
             (int)((pontual - 0.25f) * 1000.0f), (int)(fraco[0] * 1000.0f), (int)(alto[0] * 1000.0f), (int)(c6[0] * 1000.0f), erros);
    return erros == 0;
}
