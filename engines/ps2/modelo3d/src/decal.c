#include "decal.h"

#include <math.h>
#include <stdio.h>

typedef struct {
    float c[3], t[3], b[3]; /* o meio (já à frente da superfície) e os dois eixos do quadrado (cada um com metade do lado) */
    float cor[3];
    int tipo; /* tile 0..3 no atlas 2x2 */
} Decal;

static Decal s_d[DECAL_MAX];
static int s_n, s_prox;
static u32 s_tex[DECAL_TEX_LADO * DECAL_TEX_LADO] __attribute__((aligned(16)));
static u32 s_atlas[DECAL_ATLAS_LADO * DECAL_ATLAS_LADO] __attribute__((aligned(16)));
static int s_pronta, s_atlas_pronto;

const u32 *Decal_AtlasTextura(void)
{
    if (!s_atlas_pronto) {
        for (int ty = 0; ty < 2; ty++) {
            for (int tx = 0; tx < 2; tx++) {
                int tipo = ty * 2 + tx;
                for (int y = 0; y < DECAL_TEX_LADO; y++) {
                    for (int x = 0; x < DECAL_TEX_LADO; x++) {
                        float dx = ((float)x + 0.5f) / (DECAL_TEX_LADO / 2) - 1.0f;
                        float dy = ((float)y + 0.5f) / (DECAL_TEX_LADO / 2) - 1.0f;
                        float d = sqrtf(dx * dx + dy * dy);
                        float a = 0.0f;
                        if (tipo == DECAL_TIPO_MANCHA) {
                            a = d <= 0.6f ? 1.0f : (d >= 1.0f ? 0.0f : (1.0f - d) / 0.4f);
                        } else if (tipo == DECAL_TIPO_TIRO) {
                            /* nucleo escuro pequeno com halo fino */
                            a = d <= 0.28f ? 1.0f : (d <= 0.58f ? (0.58f - d) / 0.30f * 0.65f : 0.0f);
                        } else if (tipo == DECAL_TIPO_SANGUE) {
                            float ang = atan2f(dy, dx);
                            float borda = 0.72f + 0.16f * sinf(ang * 5.0f);
                            a = d <= borda ? 1.0f : (d <= borda + 0.15f ? (borda + 0.15f - d) / 0.15f : 0.0f);
                        } else {
                            /* pegada alongada em Y */
                            float px = dx * 1.45f, py = dy * 0.90f;
                            float pd = sqrtf(px * px + py * py);
                            a = pd <= 0.70f ? 0.90f : (pd <= 0.92f ? (0.92f - pd) / 0.22f * 0.90f : 0.0f);
                        }
                        u32 al = (u32)(128.0f * a + 0.5f);
                        int ax = tx * DECAL_TEX_LADO + x;
                        int ay = ty * DECAL_TEX_LADO + y;
                        s_atlas[ay * DECAL_ATLAS_LADO + ax] = (al << 24) | 0x808080u;
                    }
                }
            }
        }
        s_atlas_pronto = 1;
    }
    return s_atlas;
}

const u32 *Decal_Textura(void)
{
    if (!s_pronta) {
        for (int y = 0; y < DECAL_TEX_LADO; y++)
            for (int x = 0; x < DECAL_TEX_LADO; x++) {
                float dx = ((float)x + 0.5f) / (DECAL_TEX_LADO / 2) - 1.0f, dy = ((float)y + 0.5f) / (DECAL_TEX_LADO / 2) - 1.0f;
                float d = sqrtf(dx * dx + dy * dy);
                /* cheio até 0,6 do raio, depois cai até 0 na borda */
                float a = d <= 0.6f ? 1.0f : (d >= 1.0f ? 0.0f : (1.0f - d) / 0.4f);
                u32 al = (u32)(128.0f * a + 0.5f);
                s_tex[y * DECAL_TEX_LADO + x] = (al << 24) | 0x808080u;
            }
        s_pronta = 1;
    }
    return s_tex;
}

static void Normalizar(float *v)
{
    float n = sqrtf(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
    if (n < 1e-6f) {
        v[0] = v[2] = 0.0f;
        v[1] = 1.0f;
        return;
    }
    for (int e = 0; e < 3; e++) v[e] /= n;
}

static void Cruz(float *o, const float *a, const float *b)
{
    o[0] = a[1] * b[2] - a[2] * b[1];
    o[1] = a[2] * b[0] - a[0] * b[2];
    o[2] = a[0] * b[1] - a[1] * b[0];
}

int Decal_PorTipo(int tipo, float x, float y, float z, float nx, float ny, float nz, float tam, float r, float g, float b, float giro)
{
    int idx = Decal_Por(x, y, z, nx, ny, nz, tam, r, g, b, giro);
    if (tipo < 0 || tipo > 3) tipo = DECAL_TIPO_MANCHA;
    s_d[idx].tipo = tipo;
    return idx;
}

int Decal_Por(float x, float y, float z, float nx, float ny, float nz, float tam, float r, float g, float b, float giro)
{
    Decal *d = &s_d[s_prox];
    float n[3] = { nx, ny, nz };
    Normalizar(n);
    /* os eixos: o "de cima" é o y do mundo (nas paredes) ou o z (no chão e no teto) */
    float cima[3] = { 0.0f, 1.0f, 0.0f };
    if (fabsf(n[1]) > 0.9f) {
        cima[1] = 0.0f;
        cima[2] = 1.0f;
    }
    float t[3], bb[3];
    Cruz(t, cima, n);
    Normalizar(t);
    Cruz(bb, n, t);
    float cg = cosf(giro), sg = sinf(giro), h = 0.5f * tam;
    for (int e = 0; e < 3; e++) {
        d->t[e] = (cg * t[e] + sg * bb[e]) * h;
        d->b[e] = (-sg * t[e] + cg * bb[e]) * h;
    }
    d->c[0] = x + n[0] * DECAL_ACIMA;
    d->c[1] = y + n[1] * DECAL_ACIMA;
    d->c[2] = z + n[2] * DECAL_ACIMA;
    d->cor[0] = r;
    d->cor[1] = g;
    d->cor[2] = b;
    d->tipo = DECAL_TIPO_MANCHA;
    int i = s_prox;
    s_prox = (s_prox + 1) % DECAL_MAX;
    if (s_n < DECAL_MAX) s_n++;
    return i;
}

void Decal_Limpar(void)
{
    s_n = s_prox = 0;
}

static int Decal_Quantos(void) { return s_n; }

static int MontarInterno(VECTOR *pos, VECTOR *st, u32 (*cor_i)[4], VECTOR *cor, float *mn, float *mx, int usar_atlas)
{
    static const float q[6][2] = { { -1, -1 }, { 1, -1 }, { 1, 1 }, { -1, -1 }, { 1, 1 }, { -1, 1 } };
    int v = 0;
    for (int k = 0; k < s_n; k++) {
        const Decal *d = &s_d[k];
        float u0 = 0.0f, v0 = 0.0f, esc = 1.0f;
        if (usar_atlas) {
            int tx = d->tipo & 1;
            int ty = (d->tipo >> 1) & 1;
            u0 = (float)tx * 0.5f;
            v0 = (float)ty * 0.5f;
            esc = 0.5f;
        }
        for (int j = 0; j < 6; j++, v++) {
            for (int e = 0; e < 3; e++) pos[v][e] = d->c[e] + q[j][0] * d->t[e] + q[j][1] * d->b[e];
            pos[v][3] = 1.0f;
            st[v][0] = u0 + (0.5f + 0.5f * q[j][0]) * esc;
            st[v][1] = v0 + (0.5f + 0.5f * q[j][1]) * esc;
            st[v][2] = 0.0f;
            st[v][3] = 1.0f;
            for (int e = 0; e < 3; e++) {
                float c = d->cor[e] < 0.0f ? 0.0f : (d->cor[e] > 1.0f ? 1.0f : d->cor[e]);
                cor[v][e] = c;
                cor_i[v][e] = (u32)(c * 128.0f + 0.5f);
            }
            cor[v][3] = 1.0f;
            cor_i[v][3] = 0x80;
        }
    }
    if (v > 0 && mn && mx) {
        for (int e = 0; e < 3; e++) mn[e] = mx[e] = pos[0][e];
        for (int i = 1; i < v; i++)
            for (int e = 0; e < 3; e++) {
                if (pos[i][e] < mn[e]) mn[e] = pos[i][e];
                if (pos[i][e] > mx[e]) mx[e] = pos[i][e];
            }
    }
    return v;
}

int Decal_Montar(VECTOR *pos, VECTOR *st, u32 (*cor_i)[4], VECTOR *cor, float *mn, float *mx)
{
    return MontarInterno(pos, st, cor_i, cor, mn, mx, 0);
}

int Decal_MontarAtlas(VECTOR *pos, VECTOR *st, u32 (*cor_i)[4], VECTOR *cor, float *mn, float *mx)
{
    return MontarInterno(pos, st, cor_i, cor, mn, mx, 1);
}

int Decal_AtlasTeste(char *msg, int max)
{
    static VECTOR pos[DECAL_VERTS] __attribute__((aligned(16))), st[DECAL_VERTS] __attribute__((aligned(16))), cor[DECAL_VERTS] __attribute__((aligned(16)));
    static u32 ci[DECAL_VERTS][4] __attribute__((aligned(16)));
    const u32 *at = Decal_AtlasTextura();
    Decal_Limpar();
    Decal_PorTipo(DECAL_TIPO_MANCHA, 0, 0, 0, 0, 1, 0, 0.5f, 1, 1, 1, 0);
    Decal_PorTipo(DECAL_TIPO_TIRO, 1, 0, 0, 0, 1, 0, 0.3f, 0.2f, 0.2f, 0.2f, 0);
    Decal_PorTipo(DECAL_TIPO_SANGUE, 2, 0, 0, 0, 1, 0, 0.6f, 0.8f, 0.05f, 0.05f, 0);
    Decal_PorTipo(DECAL_TIPO_PEGADA, 3, 0, 0, 0, 1, 0, 0.4f, 0.3f, 0.2f, 0.1f, 0);
    int v = Decal_MontarAtlas(pos, st, ci, cor, 0, 0);
    int ok_uv = (v == 24 &&
                 fabsf(st[0][0] - 0.0f) < 1e-4f && fabsf(st[0][1] - 0.0f) < 1e-4f &&
                 fabsf(st[6][0] - 0.5f) < 1e-4f && fabsf(st[6][1] - 0.0f) < 1e-4f &&
                 fabsf(st[12][0] - 0.0f) < 1e-4f && fabsf(st[12][1] - 0.5f) < 1e-4f &&
                 fabsf(st[18][0] - 0.5f) < 1e-4f && fabsf(st[18][1] - 0.5f) < 1e-4f);
    int ok_tex = (at[(8 * DECAL_ATLAS_LADO) + 8] >> 24) > 100u &&
                 (at[(24 * DECAL_ATLAS_LADO) + 24] >> 24) > 90u;
    Decal_Limpar();
    int ok = ok_uv && ok_tex;
    snprintf(msg, (size_t)max, "atlas=32x32(4tiles) verts=%d uv_ok=%d tex_ok=%d", v, ok_uv, ok_tex);
    return ok;
}

int Decal_Teste(char *msg, int max)
{
    static VECTOR pos[DECAL_VERTS] __attribute__((aligned(16))), st[DECAL_VERTS] __attribute__((aligned(16))), cor[DECAL_VERTS] __attribute__((aligned(16)));
    static u32 ci[DECAL_VERTS][4] __attribute__((aligned(16)));
    int erros = 0;
    float mn[3], mx[3];
    /* no chão: (2, 0, 3), lado 0,5 -> os cantos em y = 0,01, x de 1,75 a 2,25 */
    Decal_Limpar();
    Decal_Por(2.0f, 0.0f, 3.0f, 0.0f, 1.0f, 0.0f, 0.5f, 1.0f, 0.0f, 0.0f, 0.0f);
    int n = Decal_Montar(pos, st, ci, cor, mn, mx);
    if (n != 6 || fabsf(mn[1] - DECAL_ACIMA) > 1e-5f || fabsf(mx[1] - DECAL_ACIMA) > 1e-5f || fabsf(mn[0] - 1.75f) > 1e-4f ||
        fabsf(mx[0] - 2.25f) > 1e-4f || fabsf(mn[2] - 2.75f) > 1e-4f || ci[0][0] != 128 || ci[0][1] != 0)
        erros++;
    /* na parede virada para -z, em (0, 1, 5): os cantos em z = 4,99, x e y de 0,75 a 1,25 em volta do meio */
    Decal_Limpar();
    Decal_Por(0.0f, 1.0f, 5.0f, 0.0f, 0.0f, -2.0f, 0.5f, 0.2f, 0.2f, 0.2f, 0.0f);
    n = Decal_Montar(pos, st, ci, cor, mn, mx);
    if (n != 6 || fabsf(mn[2] - (5.0f - DECAL_ACIMA)) > 1e-5f || fabsf(mx[2] - mn[2]) > 1e-5f || fabsf(mx[1] - mn[1] - 0.5f) > 1e-4f ||
        fabsf(mx[0] - mn[0] - 0.5f) > 1e-4f)
        erros++;
    /* girado 45 graus no chão: a caixa cresce para lado * raiz(2) */
    Decal_Limpar();
    Decal_Por(0.0f, 0.0f, 0.0f, 0.0f, 1.0f, 0.0f, 1.0f, 1.0f, 1.0f, 1.0f, 0.7853982f);
    Decal_Montar(pos, st, ci, cor, mn, mx);
    float diag = mx[0] - mn[0];
    if (fabsf(diag - 1.4142136f) > 1e-3f) erros++;
    /* o anel: 70 decals; ficam 64 e o 1º (x = 0) foi trocado pelo 65º (x = 64) */
    Decal_Limpar();
    for (int k = 0; k < 70; k++) Decal_Por((float)k, 0.0f, 0.0f, 0.0f, 1.0f, 0.0f, 0.2f, 1.0f, 1.0f, 1.0f, 0.0f);
    n = Decal_Montar(pos, st, ci, cor, mn, mx);
    int quantos = Decal_Quantos();
    float x0 = 0.0f;
    for (int j = 0; j < 6; j++) x0 += pos[j][0] / 6.0f;
    if (quantos != DECAL_MAX || n != DECAL_VERTS || fabsf(x0 - 64.0f) > 1e-3f) erros++;
    Decal_Limpar();
    snprintf(msg, (size_t)max, "no chao e na parede a %.2f m da superficie, o giro de 45 graus com a caixa de %.3f m, o anel com %d de 70 (o 1o trocado pelo x = %.0f)%s",
             (double)DECAL_ACIMA, (double)diag, quantos, (double)x0, erros ? " ERRADO" : "");
    return erros == 0;
}
