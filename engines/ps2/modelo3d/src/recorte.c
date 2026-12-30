#include "recorte.h"

/* um vértice no recorte: a posição homogênea (x, y, z, w), a cor (r, g, b, a) e o S, T */
typedef struct {
    float p[4], c[4], t[2];
} V;

static int s_com_alfa; /* N3: 1 = o alfa do vértice vem do cor[3] (0 a 1); 0 = 0x80 (o de sempre) */

void Recorte_Alfa(int ligar) { s_com_alfa = ligar; }

/* a distância com sinal ao plano k (>= 0 = dentro): w - x, w + x, w - y, w + y, w - z, w + z, todos com o limite */
static float Dist(const V *v, int k)
{
    float w = v->p[3] * RECORTE_LIMITE;
    switch (k) {
    case 0: return w - v->p[0];
    case 1: return w + v->p[0];
    case 2: return w - v->p[1];
    case 3: return w + v->p[1];
    case 4: return w - v->p[2];
    default: return w + v->p[2];
    }
}

static void Mistura(V *o, const V *a, const V *b, float t)
{
    for (int i = 0; i < 4; i++) o->p[i] = a->p[i] + (b->p[i] - a->p[i]) * t;
    for (int i = 0; i < 4; i++) o->c[i] = a->c[i] + (b->c[i] - a->c[i]) * t;
    for (int i = 0; i < 2; i++) o->t[i] = a->t[i] + (b->t[i] - a->t[i]) * t;
}

/* recorta o polígono (n vértices) contra o plano k; devolve o novo número de vértices (até 9 para um triângulo) */
static int Plano(V *in, int n, V *out, int k)
{
    int m = 0;
    for (int i = 0; i < n; i++) {
        const V *a = &in[i], *b = &in[(i + 1) % n];
        float da = Dist(a, k), db = Dist(b, k);
        if (da >= 0.0f) out[m++] = *a;
        if ((da >= 0.0f) != (db >= 0.0f)) Mistura(&out[m++], a, b, da / (da - db));
    }
    return m;
}

static void Escrever(Saida *s, const V *v, int com_st)
{
    float q = 1.0f / v->p[3];
    int i = s->n++;
    /* o mesmo que o draw_convert_xyz(2048, 2048, 32): ((x / w) + 1) * 2048 * 16, Y para baixo */
    s->xyz[i].x = (unsigned short)(int)((v->p[0] * q + 1.0f) * 32768.0f);
    s->xyz[i].y = (unsigned short)(int)((v->p[1] * q + 1.0f) * -32768.0f);
    /* Z: (z / w + 1) * 2^30, o mesmo da VU1 (vu1.vsm: o FTOI4 da VU tem sinal e não passa de 2^31) */
#ifdef PS2_TELA16
    s->xyz[i].z = (unsigned int)((v->p[2] * q + 1.0f) * 32767.0f); /* o zbuffer de 16 bits: de 0 a 65534 */
#else
    s->xyz[i].z = (unsigned int)((v->p[2] * q + 1.0f) * 1073741824.0f);
#endif
    s->rgba[i].r = (unsigned char)(v->c[0] * 128.0f);
    s->rgba[i].g = (unsigned char)(v->c[1] * 128.0f);
    s->rgba[i].b = (unsigned char)(v->c[2] * 128.0f);
    float alfa = v->c[3] < 0.0f ? 0.0f : (v->c[3] > 1.99f ? 1.99f : v->c[3]); /* N3: até 0xFE (o GS dobra o da textura) */
    s->rgba[i].a = s_com_alfa ? (unsigned char)(alfa * 128.0f) : 0x80;
    s->rgba[i].q = q;
    if (com_st && s->stq) {
        s->stq[i].s = v->t[0] * q;
        s->stq[i].t = v->t[1] * q;
    }
}

static float s_descarte; /* (DT-225) 0 = sem descarte; senão, o triângulo com D * s > 0 sai */

void Recorte_Descarte(float s) { s_descarte = s; }

static float s_rola_s, s_rola_t; /* ROLAUV: a textura que corre, somada ao S, T (como o .w do cabeçalho da VU1) */

void Recorte_RolarUV(float ds, float dt) { s_rola_s = ds; s_rola_t = dt; }

int Recorte_Triangulos(const VECTOR *pos, const VECTOR *cor, const VECTOR *st, int n, MATRIX m, Saida *s)
{
    int antes = s->n;
    V a[9], b[9];
    for (int i = 0; i + 2 < n; i += 3) {
        for (int k = 0; k < 3; k++) {
            VECTOR h;
            vector_apply(h, (float *)pos[i + k], m);
            for (int e = 0; e < 4; e++) a[k].p[e] = h[e];
            for (int e = 0; e < 4; e++) a[k].c[e] = cor[i + k][e];
            a[k].t[0] = st ? st[i + k][0] + s_rola_s : 0.0f;
            a[k].t[1] = st ? st[i + k][1] + s_rola_t : 0.0f;
        }
        if (s_descarte != 0.0f) {
            /* D = det[(x, y, w)]: o lado da face visto da câmera (vale também com um vértice atrás dela) */
            const float *p0 = a[0].p, *p1 = a[1].p, *p2 = a[2].p;
            float d = p0[0] * (p1[1] * p2[3] - p1[3] * p2[1]) - p0[1] * (p1[0] * p2[3] - p1[3] * p2[0]) + p0[3] * (p1[0] * p2[1] - p1[1] * p2[0]);
            if (d * s_descarte > 0.0f) continue;
        }

        /* todo dentro: vai direto; todo fora do mesmo plano: some */
        int fora = 0, dentro = 1;
        for (int k = 0; k < 6 && !fora; k++) {
            float d0 = Dist(&a[0], k), d1 = Dist(&a[1], k), d2 = Dist(&a[2], k);
            if (d0 < 0.0f && d1 < 0.0f && d2 < 0.0f) fora = 1;
            if (d0 < 0.0f || d1 < 0.0f || d2 < 0.0f) dentro = 0;
        }
        if (fora) continue;
        V *poli = a;
        int nv = 3;
        if (!dentro) {
            V *de = a, *para = b;
            for (int k = 0; k < 6 && nv >= 3; k++) {
                nv = Plano(de, nv, para, k);
                V *t = de;
                de = para;
                para = t;
            }
            poli = de;
        }
        if (nv < 3) continue;
        /* um leque: (0, j, j + 1) */
        int custo = (nv - 2) * 3 * (s->stq ? 2 : 1);
        if (s->n + (nv - 2) * 3 > s->max || (s->orcamento && *s->orcamento < custo)) {
            s->faltou++;
            continue;
        }
        if (s->orcamento) *s->orcamento -= custo;
        for (int j = 1; j + 1 < nv; j++) {
            Escrever(s, &poli[0], st != 0);
            Escrever(s, &poli[j], st != 0);
            Escrever(s, &poli[j + 1], st != 0);
        }
    }
    return s->n - antes;
}
