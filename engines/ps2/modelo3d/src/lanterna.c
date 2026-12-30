#include "lanterna.h"

#include <math.h>
#include <stdio.h>

static int s_ligada;
static float s_alcance = 5.0f, s_angulo = 25.0f, s_cor[3] = { 1.0f, 0.93f, 0.78f };
static int s_funil = 1;
static float s_orig[3], s_dir[3]; /* o peito e a direção do facho neste quadro */
static float s_dist = -1.0f, s_ponto[3], s_normal[3]; /* onde bateu (s_dist < 0: em nada até o alcance) */
static float s_fase;              /* o balanço do passo */

void Lanterna_Ligar(int ligar) { s_ligada = ligar ? 1 : 0; }
int Lanterna_Ligada(void) { return s_ligada; }

static float Preso(float v, float a, float b) { return v < a ? a : (v > b ? b : v); }

void Lanterna_Config(float alcance, float angulo, float r, float g, float b, int funil)
{
    s_alcance = Preso(alcance, 1.0f, 20.0f);
    s_angulo = Preso(angulo, 5.0f, 90.0f);
    s_cor[0] = Preso(r, 0.0f, 1.0f);
    s_cor[1] = Preso(g, 0.0f, 1.0f);
    s_cor[2] = Preso(b, 0.0f, 1.0f);
    s_funil = funil ? 1 : 0;
}

void Lanterna_Quadro(float x, float y, float z, float yaw, int andando, float chao_y,
                     float (*raio)(const float *de, const float *dir, float max, float *normal))
{
    float fx = sinf(yaw), fz = cosf(yaw);
    /* o balanço do passo (como no PS1): a mão sobe e desce ~3 cm em meio segundo e vai ~4 cm para os lados em um
     * segundo; parado, fica */
    float sobe = 0.0f, lado = 0.0f;
    if (andando) {
        s_fase += 1.0f / 60.0f;
        sobe = 0.03f * sinf(s_fase * 12.566371f);
        lado = 0.04f * sinf(s_fase * 6.2831853f);
    }
    s_orig[0] = x + fx * LANTERNA_FRENTE - fz * lado;
    s_orig[1] = y + LANTERNA_ALTURA + sobe;
    s_orig[2] = z + fz * LANTERNA_FRENTE + fx * lado;
    float ci = cosf(LANTERNA_INCLINA), si = sinf(LANTERNA_INCLINA);
    s_dir[0] = fx * ci;
    s_dir[1] = -si;
    s_dir[2] = fz * ci;
    /* a batida: a caixa mais perto do mundo e o chão (o plano y = chao_y) */
    s_dist = -1.0f;
    float n[3] = { 0.0f, 1.0f, 0.0f };
    if (raio) {
        float d = raio(s_orig, s_dir, s_alcance, n);
        if (d >= 0.0f && d <= s_alcance) s_dist = d;
    }
    if (s_dir[1] < 0.0f) {
        float d = (s_orig[1] - chao_y) / -s_dir[1];
        if (d >= 0.0f && d <= s_alcance && (s_dist < 0.0f || d < s_dist)) {
            s_dist = d;
            n[0] = n[2] = 0.0f;
            n[1] = 1.0f;
        }
    }
    if (s_dist >= 0.0f) {
        for (int e = 0; e < 3; e++) {
            s_ponto[e] = s_orig[e] + s_dir[e] * s_dist;
            s_normal[e] = n[e];
        }
    }
}

float Lanterna_Bateu(float *ponto, float *normal)
{
    for (int e = 0; e < 3; e++) {
        if (ponto) ponto[e] = s_ponto[e];
        if (normal) normal[e] = s_normal[e];
    }
    return s_dist;
}

void Lanterna_Origem(float *o)
{
    for (int e = 0; e < 3; e++) o[e] = s_orig[e];
}

void Lanterna_Direcao(float *d)
{
    for (int e = 0; e < 3; e++) d[e] = s_dir[e];
}

int Lanterna_NoFacho(const float *c, float r)
{
    if (!s_ligada || s_dist < 0.0f) return 0;
    float v[3] = { c[0] - s_orig[0], c[1] - s_orig[1], c[2] - s_orig[2] };
    float t = v[0] * s_dir[0] + v[1] * s_dir[1] + v[2] * s_dir[2];
    if (t < 0.3f || t > s_dist - 0.1f) return 0; /* atrás do peito, colado nele ou depois da parede */
    float perp2 = v[0] * v[0] + v[1] * v[1] + v[2] * v[2] - t * t;
    float cone = t * tanf(s_angulo * 0.5f * 0.017453293f) + r;
    return perp2 < cone * cone;
}

static void Normalizar(float *v)
{
    float n = sqrtf(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
    if (n < 1e-6f) return;
    for (int e = 0; e < 3; e++) v[e] /= n;
}

static void Cruz(float *o, const float *a, const float *b)
{
    o[0] = a[1] * b[2] - a[2] * b[1];
    o[1] = a[2] * b[0] - a[0] * b[2];
    o[2] = a[0] * b[1] - a[1] * b[0];
}

/* dois eixos perpendiculares a n (unitário) */
static void Eixos(const float *n, float *t, float *b)
{
    float cima[3] = { 0.0f, 1.0f, 0.0f };
    if (fabsf(n[1]) > 0.9f) {
        cima[1] = 0.0f;
        cima[2] = 1.0f;
    }
    Cruz(t, cima, n);
    Normalizar(t);
    Cruz(b, n, t);
}

static int s_nv;

static void Vertice(VECTOR *pos, VECTOR *st, u32 (*cor_i)[4], VECTOR *cor, const float *p, float s, float t, float brilho, float alfa)
{
    int i = s_nv++;
    pos[i][0] = p[0];
    pos[i][1] = p[1];
    pos[i][2] = p[2];
    pos[i][3] = 1.0f;
    st[i][0] = s;
    st[i][1] = t;
    st[i][2] = 1.0f;
    st[i][3] = 0.0f;
    for (int e = 0; e < 3; e++) {
        float c = Preso(s_cor[e] * brilho, 0.0f, 1.0f);
        cor[i][e] = c;
        cor_i[i][e] = (u32)(c * 128.0f + 0.5f);
    }
    cor[i][3] = Preso(alfa, 0.0f, 1.0f);
    cor_i[i][3] = (u32)(cor[i][3] * 128.0f + 0.5f);
}

/* um quadrado (2 triângulos) de lado 2*h no centro c, nos eixos t e b, com a textura redonda inteira */
static void Quadrado(VECTOR *pos, VECTOR *st, u32 (*cor_i)[4], VECTOR *cor, const float *c, const float *t, const float *b, float h,
                     float brilho, float alfa)
{
    float p[4][3];
    static const float sx[4] = { -1.0f, 1.0f, 1.0f, -1.0f }, sy[4] = { -1.0f, -1.0f, 1.0f, 1.0f };
    for (int k = 0; k < 4; k++)
        for (int e = 0; e < 3; e++) p[k][e] = c[e] + (sx[k] * t[e] + sy[k] * b[e]) * h;
    static const int ordem[6] = { 0, 1, 2, 0, 2, 3 };
    for (int k = 0; k < 6; k++) {
        int v = ordem[k];
        Vertice(pos, st, cor_i, cor, p[v], sx[v] > 0.0f ? 1.0f : 0.0f, sy[v] > 0.0f ? 1.0f : 0.0f, brilho, alfa);
    }
}

int Lanterna_Montar(VECTOR *pos, VECTOR *st, u32 (*cor_i)[4], VECTOR *cor, float *mn, float *mx)
{
    s_nv = 0;
    if (!s_ligada) return 0;
    float fim = s_dist >= 0.0f ? s_dist : s_alcance;
    float tg = tanf(s_angulo * 0.5f * 3.14159265f / 180.0f);
    float t[3], b[3];
    Eixos(s_dir, t, b);
    /* o funil: o ápice na mão (claro, mas fraco: é a poeira no ar) e o anel no fim (some) */
    if (s_funil) {
        float raio = fim * tg;
        for (int k = 0; k < LANTERNA_SEGS; k++) {
            float a0 = 6.2831853f * (float)k / LANTERNA_SEGS, a1 = 6.2831853f * (float)(k + 1) / LANTERNA_SEGS;
            float p0[3], p1[3];
            for (int e = 0; e < 3; e++) {
                p0[e] = s_orig[e] + s_dir[e] * fim + (cosf(a0) * t[e] + sinf(a0) * b[e]) * raio;
                p1[e] = s_orig[e] + s_dir[e] * fim + (cosf(a1) * t[e] + sinf(a1) * b[e]) * raio;
            }
            /* a textura do meio (o branco cheio) em todos: o degradê vem só do alfa dos vértices */
            Vertice(pos, st, cor_i, cor, s_orig, 0.5f, 0.5f, 1.0f, 0.22f);
            Vertice(pos, st, cor_i, cor, p0, 0.5f, 0.5f, 1.0f, 0.0f);
            Vertice(pos, st, cor_i, cor, p1, 0.5f, 0.5f, 1.0f, 0.0f);
        }
    }
    /* a mancha onde bateu: o miolo e o halo, mais fortes de perto (cai com o quadrado da distância relativa) */
    if (s_dist >= 0.0f) {
        float n[3] = { s_normal[0], s_normal[1], s_normal[2] }, mt[3], mb[3];
        Eixos(n, mt, mb);
        float c[3];
        for (int e = 0; e < 3; e++) c[e] = s_ponto[e] + n[e] * 0.02f;
        float rel = s_dist / s_alcance, forca = 1.0f - 0.6f * rel * rel;
        float raio = s_dist * tg + 0.05f;
        Quadrado(pos, st, cor_i, cor, c, mt, mb, raio * 0.8f, forca, 0.85f * forca);
        Quadrado(pos, st, cor_i, cor, c, mt, mb, raio * 1.9f, forca, 0.35f * forca);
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

/* a parede do teste: a caixa x de -2 a 2, y de 0 a 3, z de 3 a 3,2 (a 3 m à frente de quem olha para +Z) */
static float RaioTeste(const float *de, const float *dir, float max, float *normal)
{
    static const float mn[3] = { -2.0f, 0.0f, 3.0f }, mx[3] = { 2.0f, 3.0f, 3.2f };
    float t0 = 0.0f, t1 = max;
    int eixo = -1;
    for (int e = 0; e < 3; e++) {
        if (fabsf(dir[e]) < 1e-9f) {
            if (de[e] < mn[e] || de[e] > mx[e]) return -1.0f;
            continue;
        }
        float a = (mn[e] - de[e]) / dir[e], b = (mx[e] - de[e]) / dir[e];
        if (a > b) {
            float x = a;
            a = b;
            b = x;
        }
        if (a > t0) {
            t0 = a;
            eixo = e;
        }
        if (b < t1) t1 = b;
        if (t0 > t1) return -1.0f;
    }
    if (eixo < 0) return -1.0f;
    for (int e = 0; e < 3; e++) normal[e] = 0.0f;
    normal[eixo] = dir[eixo] > 0.0f ? -1.0f : 1.0f;
    return t0;
}

int Lanterna_Teste(char *msg, int max)
{
    static VECTOR pos[LANTERNA_VERTS] __attribute__((aligned(16))), st[LANTERNA_VERTS] __attribute__((aligned(16)));
    static VECTOR cor[LANTERNA_VERTS] __attribute__((aligned(16)));
    static u32 cor_i[LANTERNA_VERTS][4] __attribute__((aligned(16)));
    float mn[3], mx[3], p[3], n[3];
    int ok = 1;
    const char *falhou = "";
    Lanterna_Config(5.0f, 25.0f, 1.0f, 1.0f, 1.0f, 1);
    /* desligada: nada */
    Lanterna_Ligar(0);
    Lanterna_Quadro(0.0f, 0.0f, 0.0f, 0.0f, 0, 0.0f, RaioTeste);
    if (Lanterna_Montar(pos, st, cor_i, cor, mn, mx) != 0) ok = 0, falhou = "desligada desenhou";
    Lanterna_Ligar(1);
    /* olhando para +Z, parado: a origem no peito, 25 cm à frente; a parede a 3 m: a batida na face de z = 3 */
    Lanterna_Quadro(0.0f, 0.0f, 0.0f, 0.0f, 0, 0.0f, RaioTeste);
    float d = Lanterna_Bateu(p, n);
    float esperado = (3.0f - LANTERNA_FRENTE) / cosf(LANTERNA_INCLINA);
    if (ok && (fabsf(s_orig[1] - LANTERNA_ALTURA) > 1e-4f || fabsf(s_orig[2] - LANTERNA_FRENTE) > 1e-4f)) ok = 0, falhou = "origem";
    if (ok && fabsf(d - esperado) > 0.01f) ok = 0, falhou = "distancia da parede";
    if (ok && (fabsf(p[2] - 3.0f) > 0.01f || n[2] > -0.99f)) ok = 0, falhou = "ponto ou normal da parede";
    int nv = Lanterna_Montar(pos, st, cor_i, cor, mn, mx);
    if (ok && nv != LANTERNA_VERTS) ok = 0, falhou = "vertices";
    /* o anel do funil no fim: a distância até o eixo é fim * tg(12,5 graus) */
    if (ok) {
        float r = 0.0f;
        for (int e = 0; e < 3; e++) {
            float q = pos[1][e] - (s_orig[e] + s_dir[e] * d);
            r += q * q;
        }
        if (fabsf(sqrtf(r) - d * tanf(12.5f * 3.14159265f / 180.0f)) > 0.01f) ok = 0, falhou = "raio do funil";
    }
    /* a mancha virada para a normal: os 4 cantos do miolo na mesma distância 0,02 m à frente da parede */
    if (ok) {
        int i0 = LANTERNA_SEGS * 3;
        for (int k = 0; k < 6; k++)
            if (fabsf(pos[i0 + k][2] - (3.0f - 0.02f)) > 1e-3f) ok = 0, falhou = "mancha fora da parede";
    }
    /* olhando para -Z (yaw = pi), sem parede: bate no chão a 1,25 / sen(12) m (dentro de 5 m? 6,0 m: não bate) */
    Lanterna_Quadro(0.0f, 0.0f, 0.0f, 3.14159265f, 0, 0.0f, RaioTeste);
    if (ok && Lanterna_Bateu(0, 0) >= 0.0f) ok = 0, falhou = "bateu sem nada";
    /* com o alcance de 8 m, bate no chão: normal para cima */
    Lanterna_Config(8.0f, 25.0f, 1.0f, 1.0f, 1.0f, 1);
    Lanterna_Quadro(0.0f, 0.0f, 0.0f, 3.14159265f, 0, 0.0f, RaioTeste);
    d = Lanterna_Bateu(p, n);
    if (ok && (fabsf(d - LANTERNA_ALTURA / sinf(LANTERNA_INCLINA)) > 0.01f || n[1] < 0.99f || fabsf(p[1]) > 1e-3f)) ok = 0, falhou = "chao";
    if (msg) snprintf(msg, (size_t)max, "parede %.2f m chao %.2f m %d vertices%s%s", (double)esperado, (double)d, nv, ok ? "" : " falhou: ", falhou);
    Lanterna_Config(5.0f, 25.0f, 1.0f, 0.93f, 0.78f, 1);
    Lanterna_Ligar(0);
    return ok;
}
