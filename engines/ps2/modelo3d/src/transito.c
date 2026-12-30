/* MV4: o trânsito do PS2 (o contrato e as fontes estão no transito.h). */
#include <math.h>
#include <stdio.h>
#include <string.h>
#include "transito.h"
#ifdef _EE
#include <kernel.h>
#include <timer.h>
#endif

#define DT (1.0f / 60.0f)
#define MAGICA 0x31415552u /* "RUA1" */
#define LONGE 1.0e9f

_Static_assert(sizeof(RuaNo) == 12, "o nó do RUA1 tem 12 bytes");
_Static_assert(sizeof(RuaFaixa) == 40, "a faixa do RUA1 tem 40 bytes");
_Static_assert(sizeof(RuaSinal) == 12, "o semáforo do RUA1 tem 12 bytes");

static const RuaNo *s_nos;
static const RuaFaixa *s_faixas;
static const unsigned short *s_lig;
static const RuaSinal *s_sinais;
static int s_nn, s_nf, s_nl, s_ns;
static TransitoParams s_p = { 0.73f, 1.67f, 1.6f, 2.0f, 5.0f, 1.8f, 1.0f };
static TransitoCarro s_c[TRANSITO_MAX];
static const float *s_obs;
static int s_nobs;
static const TransitoZona *s_zonas;
static int s_nzonas;
static unsigned int s_ticks;
static unsigned int s_quadro, s_semente = 1u;

static unsigned int Sorte(void)
{
    s_semente = s_semente * 1664525u + 1013904223u; /* o gerador linear do Numerical Recipes */
    return s_semente >> 8;
}

int Transito_Malha(const void *dados, int tamanho)
{
    const unsigned char *b = (const unsigned char *)dados;
    memset(s_c, 0, sizeof s_c);
    s_nn = s_nf = s_nl = s_ns = 0;
    s_obs = 0;
    s_nobs = 0;
    s_quadro = 0;
    s_semente = 1u;
    if (!b || tamanho < 12 || ((unsigned long)b & 3u)) return 0;
    unsigned int m;
    unsigned short n[4];
    memcpy(&m, b, 4);
    memcpy(n, b + 4, 8);
    int lig = ((int)n[2] * 2 + 3) & ~3;
    if (m != MAGICA || tamanho < 12 + n[0] * 12 + n[1] * 40 + lig + n[3] * 12) return 0;
    s_nos = (const RuaNo *)(b + 12);
    s_faixas = (const RuaFaixa *)(b + 12 + n[0] * 12);
    s_lig = (const unsigned short *)(b + 12 + n[0] * 12 + n[1] * 40);
    s_sinais = (const RuaSinal *)(b + 12 + n[0] * 12 + n[1] * 40 + lig);
    s_nn = n[0]; s_nf = n[1]; s_nl = n[2]; s_ns = n[3];
    return 1;
}

void Transito_Params(const TransitoParams *p) { s_p = *p; }
const TransitoCarro *Transito_Carro(int i) { return i >= 0 && i < TRANSITO_MAX && s_c[i].ativo ? &s_c[i] : 0; }
const RuaFaixa *Transito_Faixa(int i) { return i >= 0 && i < s_nf ? &s_faixas[i] : 0; }
int Transito_Faixas(void) { return s_nf; }
void Transito_Tirar(int i) { if (i >= 0 && i < TRANSITO_MAX) s_c[i].ativo = 0; }

static int Proxima(int faixa)
{
    const RuaFaixa *f = &s_faixas[faixa];
    return f->quantas ? s_lig[f->primeira + Sorte() % f->quantas] : -1;
}

int Transito_Luz(int faixa)
{
    const RuaFaixa *f = &s_faixas[faixa];
    int sn = s_nos[f->para].sinal;
    if (sn < 0 || sn >= s_ns) return 0;
    unsigned int v = (unsigned int)(s_sinais[sn].verde * 60.0f + 0.5f), a = (unsigned int)(s_sinais[sn].amarelo * 60.0f + 0.5f);
    unsigned int t = s_quadro % (2u * (v + a));
    unsigned int ativa = t < v + a ? 0u : 1u;
    if (f->fase != ativa) return 2;
    return t - ativa * (v + a) < v ? 0 : 1;
}

/* O quanto do desvio ainda falta em s (1 no começo da curva, 0 depois dela). */
static float Resto(const TransitoCarro *c, float s)
{
    float k = 1.0f - (s - c->base) / c->curva;
    return k > 1.0f ? 1.0f : (k > 0.0f ? k : 0.0f);
}

/* Onde o carro está: na linha da faixa mais o resto da curva (ou da troca de faixa). */
static void Pose(TransitoCarro *c)
{
    const RuaFaixa *f = &s_faixas[c->faixa];
    float dx = (f->fx - f->ix) / f->comprimento, dz = (f->fz - f->iz) / f->comprimento;
    if (c->s < 0.0f && c->trav_l > 0.0f) {
        /* na travessia: a Bézier quadrática do fim da faixa de antes, pelo canto, ao começo desta */
        float t = 1.0f + c->s / c->trav_l, u = 1.0f - t;
        if (t < 0.0f) { t = 0.0f; u = 1.0f; }
        c->x = u * u * c->trav[0] + 2.0f * u * t * c->trav[2] + t * t * f->ix;
        c->z = u * u * c->trav[1] + 2.0f * u * t * c->trav[3] + t * t * f->iz;
        float tx = u * (c->trav[2] - c->trav[0]) + t * (f->ix - c->trav[2]), tz = u * (c->trav[3] - c->trav[1]) + t * (f->iz - c->trav[3]);
        if (tx * tx + tz * tz > 1e-8f) c->rumo = atan2f(tx, tz);
        return;
    }
    float k = Resto(c, c->s);
    c->x = f->ix + dx * c->s + c->desvio[0] * k;
    c->z = f->iz + dz * c->s + c->desvio[1] * k;
    if (k > 0.0f) { dx -= c->desvio[0] / c->curva; dz -= c->desvio[1] / c->curva; }
    c->rumo = atan2f(dx, dz);
}

void Transito_Obstaculos(const float *xzr, int n)
{
    s_obs = xzr;
    s_nobs = xzr ? n : 0;
}

/* O obstáculo mais perto que pega a faixa entre os metros de e ate: devolve os metros da frente dele, ou LONGE. */
static float Bloqueio(int faixa, float de, float ate)
{
    const RuaFaixa *f = &s_faixas[faixa];
    float dx = (f->fx - f->ix) / f->comprimento, dz = (f->fz - f->iz) / f->comprimento, melhor = LONGE;
    for (int k = 0; k < s_nobs; k++) {
        const float *o = s_obs + 3 * k;
        float rx = o[0] - f->ix, rz = o[1] - f->iz, ao_longo = rx * dx + rz * dz, lado = fabsf(rx * dz - rz * dx);
        float frente = ao_longo - o[2];
        if (lado < o[2] + s_p.largura * 0.5f && ao_longo + o[2] > de && frente < ate && frente < melhor) melhor = frente;
    }
    return melhor;
}

/* A faixa ao lado (o mesmo trecho e o mesmo sentido) livre do obstáculo e com distância dos carros dela, ou -1. */
static int Lado(int i, float olhar)
{
    const TransitoCarro *c = &s_c[i];
    const RuaFaixa *f = &s_faixas[c->faixa];
    for (int k = 0; k < s_nf; k++) {
        const RuaFaixa *n = &s_faixas[k];
        if (k == c->faixa || n->trecho != f->trecho || n->de != f->de) continue;
        if (Bloqueio(k, c->s - s_p.comprimento, c->s + olhar) < LONGE) continue;
        int livre = 1;
        for (int j = 0; j < TRANSITO_MAX && livre; j++) {
            const TransitoCarro *o = &s_c[j];
            if (!o->ativo || o->faixa != k) continue;
            if (o->s > c->s) livre = o->s - c->s - s_p.comprimento >= s_p.s0 + c->v * s_p.T * 0.5f;
            else livre = c->s - o->s - s_p.comprimento >= s_p.s0 + o->v * s_p.T * 0.5f;
        }
        if (livre) return k;
    }
    return -1;
}

int Transito_Por(int faixa, float s, float v, float fator)
{
    if (faixa < 0 || faixa >= s_nf) return -1;
    for (int i = 0; i < TRANSITO_MAX; i++)
        if (!s_c[i].ativo) {
            TransitoCarro *c = &s_c[i];
            memset(c, 0, sizeof *c);
            c->ativo = 1;
            c->faixa = faixa;
            c->prox = Proxima(faixa);
            c->s = s;
            c->v = v;
            c->fator = fator;
            c->curva = TRANSITO_CURVA;
            c->reserva = -1;
            c->espera_no = -1;
            c->troca = -1;
            Pose(c);
            return i;
        }
    return -1;
}

/* O caminho do carro pelo cruzamento (o fim da faixa, o canto e o começo da próxima), como a Bézier da travessia: na
 * travessia, a guardada; antes dela, a da faixa de agora para a próxima. */
static void Movimento(const TransitoCarro *c, float *p)
{
    const RuaFaixa *f = &s_faixas[c->faixa];
    if (c->s < 0.0f && c->trav_l > 0.0f) {
        p[0] = c->trav[0]; p[1] = c->trav[1]; p[2] = c->trav[2]; p[3] = c->trav[3]; p[4] = f->ix; p[5] = f->iz;
        return;
    }
    const RuaFaixa *n = &s_faixas[c->prox];
    float ax = (f->fx - f->ix) / f->comprimento, az = (f->fz - f->iz) / f->comprimento;
    float bx = (n->fx - n->ix) / n->comprimento, bz = (n->fz - n->iz) / n->comprimento;
    float ex = n->ix - f->fx, ez = n->iz - f->fz, cruz = ax * bz - az * bx;
    p[0] = f->fx; p[1] = f->fz; p[2] = f->fx + ex * 0.5f; p[3] = f->fz + ez * 0.5f; p[4] = n->ix; p[5] = n->iz;
    if (fabsf(cruz) > 0.1f) {
        float t = (ex * bz - ez * bx) / cruz;
        if (t > 0.0f) { p[2] = f->fx + ax * t; p[3] = f->fz + az * t; }
    }
}

static int Corta(const float *a, const float *b, const float *c, const float *d)
{
    float d1 = (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0]), d2 = (b[0] - a[0]) * (d[1] - a[1]) - (b[1] - a[1]) * (d[0] - a[0]);
    float d3 = (d[0] - c[0]) * (a[1] - c[1]) - (d[1] - c[1]) * (a[0] - c[0]), d4 = (d[0] - c[0]) * (b[1] - c[1]) - (d[1] - c[1]) * (b[0] - c[0]);
    return d1 * d2 < 0.0f && d3 * d4 < 0.0f;
}

/* a distância ao quadrado do ponto p ao segmento ab */
static float PontoSegmento(const float *p, const float *a, const float *b)
{
    float ex = b[0] - a[0], ez = b[1] - a[1], l = ex * ex + ez * ez, t = 0.0f;
    if (l > 1e-8f) t = ((p[0] - a[0]) * ex + (p[1] - a[1]) * ez) / l;
    t = t < 0.0f ? 0.0f : (t > 1.0f ? 1.0f : t);
    float dx = a[0] + ex * t - p[0], dz = a[1] + ez * t - p[1];
    return dx * dx + dz * dz;
}

/* 1 = os dois caminhos pelo cruzamento chegam a menos de uma largura de carro um do outro (contando a largura dos dois)
 * ou vão para a mesma faixa. A Bézier fica dentro do triângulo dela; o MV8 achou curvas que passavam perto sem cortar. */
static int Conflito(const TransitoCarro *a, const TransitoCarro *b)
{
    int sa = a->s < 0.0f ? a->faixa : a->prox, sb = b->s < 0.0f ? b->faixa : b->prox;
    if (sa < 0 || sb < 0 || sa == sb) return 1;
    float p[6], q[6], w2 = 4.0f * s_p.largura * s_p.largura;
    Movimento(a, p);
    Movimento(b, q);
    for (int i = 0; i < 2; i++)
        for (int k = 0; k < 2; k++) {
            const float *a0 = p + 2 * i, *a1 = p + 2 * i + 2, *b0 = q + 2 * k, *b1 = q + 2 * k + 2;
            if (Corta(a0, a1, b0, b1) || PontoSegmento(a0, b0, b1) < w2 || PontoSegmento(a1, b0, b1) < w2
                || PontoSegmento(b0, a0, a1) < w2 || PontoSegmento(b1, a0, a1) < w2)
                return 1;
        }
    return 0;
}

/* O da frente: a distância (m, de para-choque a para-choque) e a velocidade dele; o sinal fechado, o cruzamento de outro
 * e o obstáculo são um parado. Aqui o carro pega o cruzamento e escolhe a troca de faixa. */
static float Frente(int i, float *vl)
{
    TransitoCarro *c = &s_c[i];
    float L = s_faixas[c->faixa].comprimento, gap = LONGE;
    *vl = c->v;
    for (int j = 0; j < TRANSITO_MAX; j++) {
        const TransitoCarro *o = &s_c[j];
        if (j == i || !o->ativo) continue;
        float g = LONGE;
        if (o->faixa == c->faixa && o->s > c->s) g = o->s - c->s - s_p.comprimento;
        else if (o->faixa == c->prox) g = L - c->s + o->s - s_p.comprimento;
        if (g < gap) { gap = g; *vl = o->v; }
    }
    int luz = c->prox < 0 ? 2 : Transito_Luz(c->faixa);
    float freia = c->v * c->v / (2.0f * s_p.b);
    int para = luz == 2 || (luz == 1 && L - c->s > freia);
    /* o cruzamento: um carro por vez; com semáforo, só quem tem o verde pede (o MV8 achou o reto e o que vira juntos no
     * mesmo verde) */
    const RuaNo *no = &s_nos[s_faixas[c->faixa].para];
    int n = s_faixas[c->faixa].para;
    /* o sinal fechou antes de ele entrar: solta o cruzamento (o MV8 achou o parado no vermelho segurando o verde dos outros) */
    if (para && c->reserva == n && c->s >= 0.0f) c->reserva = -1;
    int pede = !para && no->cruzamento && c->reserva != n && L - c->s < freia + s_p.s0 + 5.0f;
    if (pede) {
        int outro = 0;
        for (int j = 0; j < TRANSITO_MAX && !outro; j++) {
            /* outro no cruzamento, a faixa de saída sem lugar para o carro inteiro (não trancar o cruzamento) ou outro que
             * espera este cruzamento há mais tempo (o MV8 achou a mão de um lado esperando para sempre) */
            const TransitoCarro *o = &s_c[j];
            outro = j != i && o->ativo
                    && ((o->faixa == c->prox && o->s < 2.0f * s_p.comprimento + s_p.s0)
                        || ((o->reserva == n || (o->espera_no == n && o->espera > c->espera)) && Conflito(c, o)));
        }
        if (outro) {
            para = 1;
            c->espera++;
            c->espera_no = n;
        } else {
            c->reserva = n;
            pede = 0;
        }
    }
    if (!pede) {
        c->espera = 0;
        c->espera_no = -1;
    }
    if (para) {
        float g = L - c->s;
        if (g < gap) { gap = g; *vl = 0.0f; }
    }
    /* o obstáculo nesta faixa ou na próxima */
    float olhar = TRANSITO_TROCA + s_p.s0 + c->v * s_p.T;
    float ob = Bloqueio(c->faixa, c->s - s_p.comprimento, L);
    if (ob < LONGE && ob - c->s < olhar && c->troca < 0 && c->s >= 0.0f) c->troca = Lado(i, olhar);
    if (ob < LONGE && c->troca < 0) {
        float g = ob - c->s;
        if (g < gap) { gap = g > 0.0f ? g : 0.0f; *vl = 0.0f; }
    }
    if (c->prox >= 0) {
        ob = Bloqueio(c->prox, 0.0f, s_faixas[c->prox].comprimento);
        if (ob < LONGE && L - c->s + ob < gap) { gap = L - c->s + ob; *vl = 0.0f; }
    }
    return gap;
}

static unsigned int Relogio(void)
{
#ifdef _EE
    return cpu_ticks();
#else
    return 0u;
#endif
}

void Transito_Passo(void)
{
    unsigned int t0 = Relogio();
    float a[TRANSITO_MAX];
    /* as acelerações primeiro, todas com o quadro de antes (a ordem dos carros não muda nada) */
    for (int i = 0; i < TRANSITO_MAX; i++) {
        TransitoCarro *c = &s_c[i];
        if (!c->ativo) continue;
        float v0 = s_faixas[c->faixa].vel * c->fator, vl, gap = Frente(i, &vl), r = c->v / v0;
        float livre = 1.0f - r * r * r * r;
        if (gap < LONGE) {
            float st = c->v * s_p.T + c->v * (c->v - vl) / (2.0f * sqrtf(s_p.a_max * s_p.b));
            st = s_p.s0 + (st > 0.0f ? st : 0.0f);
            float g = gap > 0.1f ? gap : 0.1f;
            livre -= (st / g) * (st / g);
        }
        a[i] = s_p.a_max * livre;
    }
    for (int i = 0; i < TRANSITO_MAX; i++) {
        TransitoCarro *c = &s_c[i];
        if (!c->ativo) continue;
        if (c->troca >= 0) {
            /* a troca de faixa: a mesma distância andada, o salto de lado some em TRANSITO_TROCA metros */
            const RuaFaixa *n = &s_faixas[c->troca];
            float dx = (n->fx - n->ix) / n->comprimento, dz = (n->fz - n->iz) / n->comprimento;
            c->desvio[0] = c->x - (n->ix + dx * c->s);
            c->desvio[1] = c->z - (n->iz + dz * c->s);
            c->base = c->s;
            c->curva = TRANSITO_TROCA;
            c->faixa = c->troca;
            c->prox = Proxima(c->faixa);
            c->troca = -1;
        }
        c->v += a[i] * DT;
        if (c->v < 0.0f) c->v = 0.0f;
        c->s += c->v * DT;
        while (c->s >= s_faixas[c->faixa].comprimento) {
            const RuaFaixa *f = &s_faixas[c->faixa];
            if (c->prox < 0) { c->s = f->comprimento; c->v = 0.0f; break; }
            /* MV8: a travessia vai do fim desta (com o que sobrou de uma troca de faixa) ao começo da próxima pela Bézier
             * cujo canto é o encontro das duas linhas (paralelas: o meio); o carro entra na faixa nova com s negativo */
            float k = Resto(c, f->comprimento);
            const RuaFaixa *n = &s_faixas[c->prox];
            float p0x = f->fx + c->desvio[0] * k, p0z = f->fz + c->desvio[1] * k;
            float ax = (f->fx - f->ix) / f->comprimento, az = (f->fz - f->iz) / f->comprimento;
            float bx = (n->fx - n->ix) / n->comprimento, bz = (n->fz - n->iz) / n->comprimento;
            float ex = n->ix - p0x, ez = n->iz - p0z, corda = sqrtf(ex * ex + ez * ez), cruz = ax * bz - az * bx;
            float p1x = p0x + ex * 0.5f, p1z = p0z + ez * 0.5f;
            if (fabsf(cruz) > 0.1f) {
                float t = (ex * bz - ez * bx) / cruz;
                if (t > 0.0f) { p1x = p0x + ax * t; p1z = p0z + az * t; }
            }
            float volta = sqrtf((p1x - p0x) * (p1x - p0x) + (p1z - p0z) * (p1z - p0z)) + sqrtf((n->ix - p1x) * (n->ix - p1x) + (n->iz - p1z) * (n->iz - p1z));
            c->trav[0] = p0x; c->trav[1] = p0z; c->trav[2] = p1x; c->trav[3] = p1z;
            c->trav_l = corda < 0.05f ? 0.0f : 0.5f * (corda + volta);
            c->desvio[0] = c->desvio[1] = 0.0f;
            c->base = 0.0f;
            c->curva = TRANSITO_CURVA;
            c->s -= f->comprimento + c->trav_l;
            c->faixa = c->prox;
            c->prox = Proxima(c->faixa);
        }
        /* solta o cruzamento depois da travessia e com o carro inteiro fora dela */
        if (c->reserva >= 0 && s_faixas[c->faixa].de == c->reserva && c->s > s_p.comprimento) c->reserva = -1;
        Pose(c);
    }
    s_quadro++;
    s_ticks = Relogio() - t0;
}

unsigned int Transito_Ticks(void) { return s_ticks; }

void Transito_Zonas(const TransitoZona *z, int n)
{
    s_zonas = z;
    s_nzonas = z ? n : 0;
}

int Transito_Orcamento(float x, float z, int hora, int *pessoas)
{
    hora = ((hora % 24) + 24) % 24;
    if (pessoas) *pessoas = 0;
    for (int i = 0; i < s_nzonas; i++) {
        const TransitoZona *zn = &s_zonas[i];
        if (x < zn->min[0] || x > zn->max[0] || z < zn->min[1] || z > zn->max[1]) continue;
        if (pessoas) *pessoas = zn->pessoas[hora];
        return zn->carros[hora] < TRANSITO_MAX ? zn->carros[hora] : TRANSITO_MAX;
    }
    return 0;
}

int Transito_Ativos(void)
{
    int n = 0;
    for (int i = 0; i < TRANSITO_MAX; i++) n += s_c[i].ativo;
    return n;
}

void Transito_Povoar(const float *j, const float *olhar, float raio_nasce, float raio_some, int quantos)
{
    if (!s_nf) return;
    for (int i = 0; i < TRANSITO_MAX; i++) {
        float dx = s_c[i].x - j[0], dz = s_c[i].z - j[1];
        if (s_c[i].ativo && dx * dx + dz * dz > raio_some * raio_some) s_c[i].ativo = 0;
    }
    if (quantos > TRANSITO_MAX) quantos = TRANSITO_MAX;
    if (Transito_Ativos() > quantos) {
        /* MV7: o orçamento caiu: sai o mais longe dos que estão fora da vista e além do raio de nascer */
        int sai = -1;
        float longe = raio_nasce * raio_nasce;
        for (int i = 0; i < TRANSITO_MAX; i++) {
            float dx = s_c[i].x - j[0], dz = s_c[i].z - j[1], d2 = dx * dx + dz * dz;
            if (!s_c[i].ativo || d2 < longe || dx * olhar[0] + dz * olhar[1] >= 0.5f * sqrtf(d2)) continue;
            longe = d2;
            sai = i;
        }
        if (sai >= 0) s_c[sai].ativo = 0;
        return;
    }
    for (int t = 0; t < 8 && Transito_Ativos() < quantos; t++) {
        int k = (int)(Sorte() % (unsigned int)s_nf);
        const RuaFaixa *f = &s_faixas[k];
        float s = (float)(Sorte() % 1000u) * 0.001f * f->comprimento;
        float x = f->ix + (f->fx - f->ix) * (s / f->comprimento), z = f->iz + (f->fz - f->iz) * (s / f->comprimento);
        float dx = x - j[0], dz = z - j[1], d2 = dx * dx + dz * dz;
        if (d2 < raio_nasce * raio_nasce || d2 >= raio_some * raio_some) continue;
        if (dx * olhar[0] + dz * olhar[1] >= 0.5f * sqrtf(d2)) continue; /* na vista (até 60 graus da frente) */
        int livre = Bloqueio(k, s - s_p.comprimento - s_p.s0, s + s_p.s0) >= LONGE;
        for (int i = 0; i < TRANSITO_MAX && livre; i++)
            livre = !(s_c[i].ativo && s_c[i].faixa == k && fabsf(s_c[i].s - s) < 2.0f * (s_p.comprimento + s_p.s0));
        if (!livre) continue;
        float fator = s_p.fator_min + (1.0f - s_p.fator_min) * (float)(Sorte() % 1000u) * 0.001f;
        Transito_Por(k, s, 0.0f, fator);
    }
}

/* ------------------------------------------------------------------ o autoteste */

static unsigned int s_buf[256];

/* Monta um RUA1 no s_buf, como o Ps2Malha.Gravar. */
static int Montar(const RuaNo *nos, int nn, const RuaFaixa *fx, int nf, const unsigned short *lig, int nl, const RuaSinal *sn, int ns)
{
    unsigned char *b = (unsigned char *)s_buf;
    unsigned int m = MAGICA;
    unsigned short n[4] = { (unsigned short)nn, (unsigned short)nf, (unsigned short)nl, (unsigned short)ns };
    int o = 0;
    memset(s_buf, 0, sizeof s_buf);
    memcpy(b, &m, 4); memcpy(b + 4, n, 8); o = 12;
    memcpy(b + o, nos, (size_t)nn * 12); o += nn * 12;
    memcpy(b + o, fx, (size_t)nf * 40); o += nf * 40;
    if (nl) memcpy(b + o, lig, (size_t)nl * 2);
    o += (nl * 2 + 3) & ~3;
    if (ns) memcpy(b + o, sn, (size_t)ns * 12);
    o += ns * 12;
    return o;
}

static RuaFaixa Faixa(int de, int para, float ix, float iz, float fx, float fz, float vel, int fase, int pri, int qt)
{
    RuaFaixa f;
    memset(&f, 0, sizeof f);
    f.de = (unsigned short)de; f.para = (unsigned short)para;
    f.ix = ix; f.iz = iz; f.fx = fx; f.fz = fz; f.vel = vel;
    f.comprimento = sqrtf((fx - ix) * (fx - ix) + (fz - iz) * (fz - iz));
    f.fase = (unsigned short)fase; f.primeira = (unsigned short)pri; f.quantas = (unsigned short)qt;
    return f;
}

/* a distância pela rua do carro a ao carro b, à frente dele no anel (de para-choque a para-choque) */
static float NoAnel(const TransitoCarro *a, const TransitoCarro *b, float lado)
{
    float d = ((float)b->faixa * lado + b->s) - ((float)a->faixa * lado + a->s);
    if (d < 0.0f) d += 4.0f * lado;
    return d - s_p.comprimento;
}

int Transito_Teste(char *msg, int max)
{
    static const TransitoParams idm = { 0.73f, 1.67f, 1.6f, 2.0f, 5.0f, 1.8f, 1.0f }; /* os do artigo do IDM, o carro de 5 m */
    Transito_Params(&idm);
    /* 1. o anel de 4 faixas de 250 m: o da frente quer 9 m/s, o de trás 15; ele chega e fica na distância de equilíbrio */
    const float lado = 250.0f;
    RuaNo nos[4] = { { 0, 0, -1, 0 }, { 0, 250, -1, 0 }, { 250, 250, -1, 0 }, { 250, 0, -1, 0 } };
    RuaFaixa an[4] = { Faixa(0, 1, 0, 0, 0, 250, 15, 0, 0, 1), Faixa(1, 2, 0, 250, 250, 250, 15, 0, 1, 1),
                       Faixa(2, 3, 250, 250, 250, 0, 15, 0, 2, 1), Faixa(3, 0, 250, 0, 0, 0, 15, 0, 3, 1) };
    unsigned short lan[4] = { 1, 2, 3, 0 };
    int ok_malha = Transito_Malha(s_buf, Montar(nos, 4, an, 4, lan, 4, 0, 0));
    int lider = Transito_Por(0, 50.0f, 0.0f, 0.6f), seg = Transito_Por(0, 0.0f, 0.0f, 1.0f);
    float menor = LONGE;
    for (int q = 0; q < 90 * 60; q++) {
        Transito_Passo();
        float g = NoAnel(&s_c[seg], &s_c[lider], lado);
        if (g < menor) menor = g;
    }
    float v = s_c[seg].v, gap = NoAnel(&s_c[seg], &s_c[lider], lado), r = v / 15.0f;
    float conta = (idm.s0 + v * idm.T) / sqrtf(1.0f - r * r * r * r);
    float v_l = s_c[lider].v;
    int ok1 = ok_malha && fabsf(v - 9.0f) < 0.2f && fabsf(v_l - 9.0f) < 0.05f && fabsf(gap - conta) < conta * 0.05f && menor > idm.s0;
    /* 2. o vermelho: a faixa de 100 m é da fase 1 (fechada nos primeiros 13 s); o carro para antes da linha e sai no verde */
    RuaNo nr[3] = { { 0, 0, -1, 0 }, { 0, 100, 0, 0 }, { 0, 200, -1, 0 } };
    RuaFaixa fr[2] = { Faixa(0, 1, 0, 0, 0, 100, 15, 1, 0, 1), Faixa(1, 2, 0, 100, 0, 200, 15, 0, 1, 0) };
    unsigned short lr[1] = { 1 };
    RuaSinal sr[1] = { { 1, 0, 10.0f, 3.0f } };
    ok_malha = Transito_Malha(s_buf, Montar(nr, 3, fr, 2, lr, 1, sr, 1));
    int c = Transito_Por(0, 40.0f, 10.0f, 1.0f);
    for (int q = 0; q < 12 * 60; q++) Transito_Passo();
    float parado_s = s_c[c].s, parado_v = s_c[c].v;
    int luz_antes = Transito_Luz(0), passou = 0;
    for (int q = 0; q < 10 * 60 && !passou; q++) { Transito_Passo(); passou = s_c[c].faixa == 1; }
    int ok2 = ok_malha && luz_antes == 2 && parado_v < 0.1f && parado_s < 100.0f && parado_s > 100.0f - idm.s0 - 0.5f && passou;
    /* 3. a curva: a faixa nova começa 1,75 m ao lado do fim da outra; o carro não salta e chega à linha da faixa nova */
    RuaNo nc[3] = { { 0, 0, -1, 0 }, { 0, 50, -1, 0 }, { 50, 50, -1, 0 } };
    RuaFaixa fc[2] = { Faixa(0, 1, 1.75f, 0, 1.75f, 50, 10, 0, 0, 1), Faixa(1, 2, 0, 50, 50, 50, 10, 0, 1, 0) };
    unsigned short lc[1] = { 1 };
    ok_malha = Transito_Malha(s_buf, Montar(nc, 3, fc, 2, lc, 1, 0, 0));
    c = Transito_Por(0, 30.0f, 10.0f, 1.0f);
    float px = s_c[c].x, pz = s_c[c].z, passo = 0.0f;
    for (int q = 0; q < 4 * 60; q++) {
        Transito_Passo();
        float d = sqrtf((s_c[c].x - px) * (s_c[c].x - px) + (s_c[c].z - pz) * (s_c[c].z - pz));
        if (d > passo) passo = d;
        px = s_c[c].x; pz = s_c[c].z;
    }
    int ok3 = ok_malha && s_c[c].faixa == 1 && passo < 0.4f && fabsf(s_c[c].z - 50.0f) < 0.01f;
    snprintf(msg, (size_t)max,
             "IDM no anel: o de tras a %.2f m/s (o da frente %.2f), a %.2f m dele (a conta do equilibrio %.2f), o mais perto %.2f m"
             " (s0 %.1f) %s; vermelho: parou a %.2f m da linha a %.3f m/s, saiu no verde=%d %s; curva: o maior passo %.3f m"
             " num quadro, na faixa nova a z=%.3f %s",
             (double)v, (double)v_l, (double)gap, (double)conta, (double)menor, (double)idm.s0, ok1 ? "ok" : "NAO",
             (double)(100.0f - parado_s), (double)parado_v, passou, ok2 ? "ok" : "NAO", (double)passo, (double)s_c[c].z,
             ok3 ? "ok" : "NAO");
    Transito_Malha(0, 0);
    return ok1 && ok2 && ok3;
}

static float Dist(const TransitoCarro *c, float x, float z) { return sqrtf((c->x - x) * (c->x - x) + (c->z - z) * (c->z - z)); }

int Transito_TesteCruza(char *msg, int max)
{
    static const TransitoParams idm = { 0.73f, 1.67f, 1.6f, 2.0f, 5.0f, 1.8f, 0.8f };
    Transito_Params(&idm);
    /* 1. o cruzamento sem semáforo: dois carros chegam juntos, de sul e de oeste */
    RuaNo nx[5] = { { 0, -100, -1, 0 }, { 0, 0, -1, 1 }, { 0, 100, -1, 0 }, { -100, 0, -1, 0 }, { 100, 0, -1, 0 } };
    RuaFaixa fx[4] = { Faixa(0, 1, 0, -100, 0, 0, 10, 0, 0, 1), Faixa(1, 2, 0, 0, 0, 100, 10, 0, 0, 0),
                       Faixa(3, 1, -100, 0, 0, 0, 10, 0, 1, 1), Faixa(1, 4, 0, 0, 100, 0, 10, 0, 0, 0) };
    fx[1].trecho = 1; fx[2].trecho = 2; fx[3].trecho = 3;
    unsigned short lx[2] = { 1, 3 };
    int ok_m = Transito_Malha(s_buf, Montar(nx, 5, fx, 4, lx, 2, 0, 0));
    int a = Transito_Por(0, 60.0f, 10.0f, 1.0f), b = Transito_Por(2, 60.0f, 10.0f, 1.0f), juntos = 0;
    int pos = a >= 0 && b >= 0; /* AE3: sem a malha, o Transito_Por dá -1 e o s_c[-1] lia fora do vetor */
    for (int q = 0; pos && q < 20 * 60; q++) {
        Transito_Passo();
        juntos += Dist(&s_c[a], 0, 0) < idm.comprimento && Dist(&s_c[b], 0, 0) < idm.comprimento;
    }
    int ok1 = ok_m && pos && !juntos && s_c[a].faixa == 1 && s_c[b].faixa == 3 && s_c[a].s > 20.0f && s_c[b].s > 20.0f;
    float sa = pos ? s_c[a].s : 0.0f, sb = pos ? s_c[b].s : 0.0f;
    /* 2. o obstáculo na faixa da direita de uma rua de 2 faixas: ele passa pela outra sem encostar */
    RuaNo no[2] = { { 0, 0, -1, 0 }, { 0, 200, -1, 0 } };
    RuaFaixa fo[2] = { Faixa(0, 1, 1.75f, 0, 1.75f, 200, 10, 0, 0, 0), Faixa(0, 1, 5.25f, 0, 5.25f, 200, 10, 0, 0, 0) };
    static const float obst[3] = { 1.75f, 100.0f, 1.0f };
    ok_m = Transito_Malha(s_buf, Montar(no, 2, fo, 2, 0, 0, 0, 0));
    Transito_Obstaculos(obst, 1);
    int c = Transito_Por(0, 0.0f, 10.0f, 1.0f), pos2 = c >= 0;
    if (!pos2) c = 0; /* (o teste reprova abaixo; o s_c[0] existe) */
    float perto = LONGE;
    for (int q = 0; q < 20 * 60; q++) {
        Transito_Passo();
        float d = Dist(&s_c[c], obst[0], obst[1]);
        if (d < perto) perto = d;
    }
    int ok2 = ok_m && pos2 && s_c[c].faixa == 1 && s_c[c].s > 110.0f && perto > obst[2] + idm.largura * 0.5f;
    float s2 = s_c[c].s;
    /* 3. a mesma rua com uma faixa só: ele para atrás do obstáculo */
    ok_m = Transito_Malha(s_buf, Montar(no, 2, fo, 1, 0, 0, 0, 0));
    Transito_Obstaculos(obst, 1);
    c = Transito_Por(0, 0.0f, 10.0f, 1.0f);
    int pos3 = c >= 0;
    if (!pos3) c = 0;
    for (int q = 0; q < 30 * 60; q++) Transito_Passo();
    float folga = obst[1] - obst[2] - s_c[c].s;
    int ok3 = ok_m && pos3 && s_c[c].v < 0.1f && folga > idm.s0 * 0.8f && folga < idm.s0 + 1.0f;
    /* 4. em volta do jogador: no anel de 250 m, 8 carros nascem fora da vista e longe; o jogador vai ao outro canto e quem
     *    ficou longe some e nasce de novo perto dele */
    RuaNo nr[4] = { { 0, 0, -1, 0 }, { 0, 250, -1, 0 }, { 250, 250, -1, 0 }, { 250, 0, -1, 0 } };
    RuaFaixa an[4] = { Faixa(0, 1, 0, 0, 0, 250, 15, 0, 0, 1), Faixa(1, 2, 0, 250, 250, 250, 15, 0, 1, 1),
                       Faixa(2, 3, 250, 250, 250, 0, 15, 0, 2, 1), Faixa(3, 0, 250, 0, 0, 0, 15, 0, 3, 1) };
    for (int k = 0; k < 4; k++) an[k].trecho = (unsigned short)k;
    unsigned short lan[4] = { 1, 2, 3, 0 };
    ok_m = Transito_Malha(s_buf, Montar(nr, 4, an, 4, lan, 4, 0, 0));
    float j[2] = { 0, 0 }, olhar[2] = { 0, 1 };
    for (int q = 0; q < 60; q++) Transito_Povoar(j, olhar, 80.0f, 300.0f, 8);
    int n1 = Transito_Ativos(), fora = 0, junto = 0;
    for (int i = 0; i < TRANSITO_MAX; i++) {
        if (!s_c[i].ativo) continue;
        float d = Dist(&s_c[i], j[0], j[1]);
        fora += d >= 80.0f && d < 300.0f && (s_c[i].x - j[0]) * olhar[0] + (s_c[i].z - j[1]) * olhar[1] < 0.5f * d;
        for (int k = i + 1; k < TRANSITO_MAX; k++)
            junto += s_c[k].ativo && s_c[k].faixa == s_c[i].faixa && fabsf(s_c[k].s - s_c[i].s) < idm.comprimento + idm.s0;
    }
    j[0] = 250.0f; j[1] = 250.0f;
    for (int q = 0; q < 60; q++) Transito_Povoar(j, olhar, 80.0f, 300.0f, 8);
    int n2 = Transito_Ativos(), perto2 = 0;
    for (int i = 0; i < TRANSITO_MAX; i++) perto2 += s_c[i].ativo && Dist(&s_c[i], j[0], j[1]) < 300.0f;
    int ok4 = ok_m && n1 == 8 && fora == 8 && !junto && n2 == 8 && perto2 == 8;
    snprintf(msg, (size_t)max,
             "cruzamento sem sinal: os dois dentro juntos em %d quadros, passaram (%.1f e %.1f m depois) %s; obstaculo: trocou"
             " de faixa=%d, a %.2f m dele no mais perto, andou %.1f m %s; uma faixa: parou a %.2f m dele a %.3f m/s %s;"
             " em volta: %d nasceram, %d longe e fora da vista, %d juntos; no outro canto %d, %d perto %s",
             juntos, (double)sa, (double)sb, ok1 ? "ok" : "NAO", ok2 ? 1 : 0, (double)perto, (double)s2, ok2 ? "ok" : "NAO",
             (double)folga, (double)s_c[c].v, ok3 ? "ok" : "NAO", n1, fora, junto, n2, perto2, ok4 ? "ok" : "NAO");
    Transito_Malha(0, 0);
    return ok1 && ok2 && ok3 && ok4;
}

int Transito_TesteOrcamento(char *msg, int max)
{
    static const TransitoParams idm = { 0.73f, 1.67f, 1.6f, 2.0f, 5.0f, 1.8f, 0.8f };
    Transito_Params(&idm);
    /* 1. as zonas: o centro (12 carros às 8 h, 2 às 3 h, 50 pessoas às 8 h), a cidade toda em volta (1) e uma de 40 */
    static TransitoZona zn[3];
    memset(zn, 0, sizeof zn);
    zn[0].min[0] = 0; zn[0].min[1] = 0; zn[0].max[0] = 125; zn[0].max[1] = 125;
    zn[0].carros[8] = 12; zn[0].carros[3] = 2; zn[0].pessoas[8] = 50;
    zn[1].min[0] = 2000; zn[1].min[1] = 2000; zn[1].max[0] = 2100; zn[1].max[1] = 2100;
    zn[1].carros[8] = 40;
    zn[2].min[0] = -1000; zn[2].min[1] = -1000; zn[2].max[0] = 1000; zn[2].max[1] = 1000;
    for (int h = 0; h < 24; h++) zn[2].carros[h] = 1;
    Transito_Zonas(zn, 3);
    int pes = 0, c8 = Transito_Orcamento(10, 10, 8, &pes), c3 = Transito_Orcamento(10, 10, 3, 0), c32 = Transito_Orcamento(10, 10, 32, 0);
    int fora_c = Transito_Orcamento(200, 200, 8, 0), nada = Transito_Orcamento(5000, 0, 8, 0), muitos = Transito_Orcamento(2050, 2050, 8, 0);
    int ok1 = c8 == 12 && pes == 50 && c3 == 2 && c32 == 12 && fora_c == 1 && nada == 0 && muitos == TRANSITO_MAX;
    /* 2. o povoar enche até 12; com o orçamento das 3 h, esvazia até 2 sem tirar o carro que está na vista */
    RuaNo nr[4] = { { 0, 0, -1, 0 }, { 0, 250, -1, 0 }, { 250, 250, -1, 0 }, { 250, 0, -1, 0 } };
    RuaFaixa an[4] = { Faixa(0, 1, 0, 0, 0, 250, 15, 0, 0, 1), Faixa(1, 2, 0, 250, 250, 250, 15, 0, 1, 1),
                       Faixa(2, 3, 250, 250, 250, 0, 15, 0, 2, 1), Faixa(3, 0, 250, 0, 0, 0, 15, 0, 3, 1) };
    for (int k = 0; k < 4; k++) an[k].trecho = (unsigned short)k;
    unsigned short lan[4] = { 1, 2, 3, 0 };
    int ok_m = Transito_Malha(s_buf, Montar(nr, 4, an, 4, lan, 4, 0, 0));
    float j[2] = { 0, 0 }, olhar[2] = { 0, 1 };
    for (int q = 0; q < 60; q++) Transito_Povoar(j, olhar, 80.0f, 300.0f, c8);
    int cheio = Transito_Ativos();
    int na_vista = Transito_Por(0, 150.0f, 0.0f, 1.0f);
    for (int q = 0; q < 60; q++) Transito_Povoar(j, olhar, 80.0f, 300.0f, c3);
    int vazio = Transito_Ativos(), ficou = s_c[na_vista].ativo;
    int ok2 = ok_m && cheio == 12 && vazio == 2 && ficou;
    /* 3. o EE do passo com as 32 vagas cheias (a cada 30 m do anel), o pior de 60 quadros */
    ok_m = Transito_Malha(s_buf, Montar(nr, 4, an, 4, lan, 4, 0, 0));
    for (int i = 0; i < TRANSITO_MAX; i++) Transito_Por(i / 8, (float)(i % 8) * 30.0f, 10.0f, 1.0f);
    unsigned int pior = 0;
    for (int q = 0; q < 60; q++) {
        Transito_Passo();
        if (Transito_Ticks() > pior) pior = Transito_Ticks();
    }
    int ok3 = ok_m && Transito_Ativos() == TRANSITO_MAX;
    int us = (int)(((unsigned long long)pior * 1000ull) / 294912ull); /* 294.912 cpu_ticks por ms */
    snprintf(msg, (size_t)max,
             "orcamento: o centro quer %d carros as 8 h (%d pessoas), %d as 3 h, %d na hora 32; fora do centro %d, fora das zonas %d,"
             " a zona de 40 da %d %s; povoar: encheu %d, esvaziou a %d, o da vista ficou=%d %s; o EE do passo com %d carros: %d us"
             " no pior quadro%s %s",
             c8, pes, c3, c32, fora_c, nada, muitos, ok1 ? "ok" : "NAO", cheio, vazio, ficou, ok2 ? "ok" : "NAO", TRANSITO_MAX, us,
             pior ? "" : " (nao medido: o PC)", ok3 ? "ok" : "NAO");
    Transito_Zonas(0, 0);
    Transito_Malha(0, 0);
    return ok1 && ok2 && ok3;
}
