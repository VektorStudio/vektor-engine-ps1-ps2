#include "sombra.h"

#include <math.h>
#include <stdio.h>
#include <string.h>

static u32 s_tex[SOMBRA_TEX_LADO * SOMBRA_TEX_LADO] __attribute__((aligned(16)));
static int s_pronta;

const u32 *Sombra_Textura(void)
{
    if (!s_pronta) {
        for (int y = 0; y < SOMBRA_TEX_LADO; y++)
            for (int x = 0; x < SOMBRA_TEX_LADO; x++) {
                float dx = ((float)x + 0.5f) / (SOMBRA_TEX_LADO / 2) - 1.0f, dy = ((float)y + 0.5f) / (SOMBRA_TEX_LADO / 2) - 1.0f;
                float d = 1.0f - sqrtf(dx * dx + dy * dy);
                if (d < 0.0f) d = 0.0f;
                u32 a = (u32)((float)SOMBRA_FORCA * d * (2.0f - d)); /* cai suave até a borda */
                s_tex[y * SOMBRA_TEX_LADO + x] = a << 24;            /* preto */
            }
        s_pronta = 1;
    }
    return s_tex;
}

void Sombra_MatrizPlanar(MATRIX s, float dx, float dy, float dz, float h)
{
    float n = sqrtf(dx * dx + dy * dy + dz * dz);
    if (n < 1e-6f) {
        dx = dz = 0.0f;
        dy = -1.0f;
    } else {
        dx /= n;
        dy /= n;
        dz /= n;
    }
    if (dy > -0.2f) dy = -0.2f;
    /* p' = p - L * (p.y - h) / L.y: x' = x + kx * (y - h), y' = h, z' = z + kz * (y - h) */
    float kx = -dx / dy, kz = -dz / dy;
    for (int i = 0; i < 16; i++) s[i] = 0.0f;
    s[0] = 1.0f;         /* x -> x */
    s[4] = kx;           /* y -> x */
    s[6] = kz;           /* y -> z */
    s[10] = 1.0f;        /* z -> z */
    s[12] = -kx * h;     /* a translação (a linha 3) */
    s[13] = h;
    s[14] = -kz * h;
    s[15] = 1.0f;
}

void Sombra_MatrizPonto(MATRIX s, const float *l, const float *p0, const float *n, float acima)
{
    /* o plano P = (n, d) com n . x + d = 0 passando `acima` à frente de p0; com a luz L = (l, 1) e k = P . L, a projeção
     * (em coluna) é M = k I - L P^T; na convenção do math3d (o ponto em linha), S[linha r][coluna c] = M[c][r] */
    float P[4] = { n[0], n[1], n[2], -(n[0] * p0[0] + n[1] * p0[1] + n[2] * p0[2]) - acima };
    float L[4] = { l[0], l[1], l[2], 1.0f };
    float k = P[0] * L[0] + P[1] * L[1] + P[2] * L[2] + P[3];
    for (int r = 0; r < 4; r++)
        for (int c = 0; c < 4; c++) s[r * 4 + c] = (r == c ? k : 0.0f) - L[c] * P[r];
}

float Sombra_Raio(float raio_base, float altura)
{
    float f = 1.0f - 0.15f * (altura > 0.0f ? altura : 0.0f);
    if (f < 0.4f) f = 0.4f;
    return raio_base * f;
}

int Sombra_Montar(VECTOR *pos, VECTOR *st, float cx, float cz, float raio, float (*chao)(float x, float z, const void *ctx), const void *ctx,
                  float *mn, float *mx)
{
    /* os 5x5 pontos da grade e, de cada quadrado, 2 triângulos */
    float y[5][5];
    for (int j = 0; j < 5; j++)
        for (int i = 0; i < 5; i++) {
            float x = cx - raio + 0.5f * raio * (float)i, z = cz - raio + 0.5f * raio * (float)j;
            y[j][i] = (chao ? chao(x, z, ctx) : 0.0f) + SOMBRA_ACIMA;
        }
    int n = 0;
    static const int q[6][2] = { { 0, 0 }, { 1, 0 }, { 1, 1 }, { 0, 0 }, { 1, 1 }, { 0, 1 } };
    for (int j = 0; j < 4; j++)
        for (int i = 0; i < 4; i++)
            for (int k = 0; k < 6; k++, n++) {
                int a = i + q[k][0], b = j + q[k][1];
                pos[n][0] = cx - raio + 0.5f * raio * (float)a;
                pos[n][1] = y[b][a];
                pos[n][2] = cz - raio + 0.5f * raio * (float)b;
                pos[n][3] = 1.0f;
                st[n][0] = 0.25f * (float)a;
                st[n][1] = 0.25f * (float)b;
                st[n][2] = 0.0f;
                st[n][3] = 1.0f;
            }
    if (mn && mx) {
        for (int e = 0; e < 3; e++) mn[e] = mx[e] = pos[0][e];
        for (int v = 1; v < n; v++)
            for (int e = 0; e < 3; e++) {
                if (pos[v][e] < mn[e]) mn[e] = pos[v][e];
                if (pos[v][e] > mx[e]) mx[e] = pos[v][e];
            }
    }
    return n;
}

/* ---------------- Shadow Map Ortográfico Projetado (64x64 zero-malloc + PCF 3x3) ---------------- */

static VktShadowMap s_sm_global;

static float sm_dot3(const float a[3], const float b[3]) { return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]; }

static void sm_norm3(float v[3])
{
    float l2 = v[0] * v[0] + v[1] * v[1] + v[2] * v[2];
    if (l2 < 1e-10f) { v[0] = 0.0f; v[1] = -1.0f; v[2] = 0.0f; return; }
    float inv = 1.0f / sqrtf(l2);
    v[0] *= inv; v[1] *= inv; v[2] *= inv;
}

static void sm_cross3(const float a[3], const float b[3], float out[3])
{
    out[0] = a[1] * b[2] - a[2] * b[1];
    out[1] = a[2] * b[0] - a[0] * b[2];
    out[2] = a[0] * b[1] - a[1] * b[0];
}

void Sombra_MapaLimpar(VktShadowMap *sm)
{
    if (!sm) return;
    memset(sm->prof, 0xFF, sizeof(sm->prof));
    sm->casters = 0;
}

void Sombra_MapaOrtho(VktShadowMap *sm, const float alvo[3], const float dir_luz[3], float raio_mundo, float z_alcance)
{
    float up_ref[3] = { 0.0f, 1.0f, 0.0f };
    if (!sm) return;
    sm->alvo[0] = alvo ? alvo[0] : 0.0f;
    sm->alvo[1] = alvo ? alvo[1] : 0.0f;
    sm->alvo[2] = alvo ? alvo[2] : 0.0f;
    sm->dir[0] = dir_luz ? dir_luz[0] : 0.35f;
    sm->dir[1] = dir_luz ? dir_luz[1] : -1.0f;
    sm->dir[2] = dir_luz ? dir_luz[2] : 0.25f;
    sm_norm3(sm->dir);
    if (fabsf(sm->dir[1]) > 0.96f) { up_ref[0] = 0.0f; up_ref[1] = 0.0f; up_ref[2] = 1.0f; }
    sm_cross3(up_ref, sm->dir, sm->direita);
    sm_norm3(sm->direita);
    sm_cross3(sm->dir, sm->direita, sm->cima);
    sm_norm3(sm->cima);
    sm->raio = raio_mundo > 0.25f ? raio_mundo : 3.0f;
    sm->z_alcance = z_alcance > 1.0f ? z_alcance : 12.0f;
    if (sm->forca_alfa <= 0) sm->forca_alfa = SOMBRA_FORCA;
    Sombra_MapaLimpar(sm);
}

static void sm_projetar(const VktShadowMap *sm, const float p[3], float *sx, float *sy, float *sz)
{
    float d[3] = { p[0] - sm->alvo[0], p[1] - sm->alvo[1], p[2] - sm->alvo[2] };
    float inv_2r = 1.0f / (2.0f * sm->raio);
    float u = sm_dot3(d, sm->direita) * inv_2r + 0.5f;
    float v = sm_dot3(d, sm->cima) * inv_2r + 0.5f;
    float z = sm_dot3(d, sm->dir) / sm->z_alcance + 0.5f;
    *sx = u * (float)(SOMBRA_MAPA_LADO - 1);
    *sy = v * (float)(SOMBRA_MAPA_LADO - 1);
    *sz = z;
}

void Sombra_MapaRasterTri(VktShadowMap *sm, const float p0[3], const float p1[3], const float p2[3])
{
    float x0, y0, z0, x1, y1, z1, x2, y2, z2;
    float area, inv_area, mnx, mxx, mny, mxy;
    int ix0, ix1, iy0, iy1, x, y;
    if (!sm || !p0 || !p1 || !p2) return;
    sm_projetar(sm, p0, &x0, &y0, &z0);
    sm_projetar(sm, p1, &x1, &y1, &z1);
    sm_projetar(sm, p2, &x2, &y2, &z2);

    area = (x1 - x0) * (y2 - y0) - (y1 - y0) * (x2 - x0);
    if (fabsf(area) < 1e-4f) return;
    inv_area = 1.0f / area;

    mnx = x0 < x1 ? x0 : x1; if (x2 < mnx) mnx = x2;
    mxx = x0 > x1 ? x0 : x1; if (x2 > mxx) mxx = x2;
    mny = y0 < y1 ? y0 : y1; if (y2 < mny) mny = y2;
    mxy = y0 > y1 ? y0 : y1; if (y2 > mxy) mxy = y2;

    ix0 = (int)floorf(mnx); if (ix0 < 0) ix0 = 0;
    ix1 = (int)ceilf(mxx);  if (ix1 >= SOMBRA_MAPA_LADO) ix1 = SOMBRA_MAPA_LADO - 1;
    iy0 = (int)floorf(mny); if (iy0 < 0) iy0 = 0;
    iy1 = (int)ceilf(mxy);  if (iy1 >= SOMBRA_MAPA_LADO) iy1 = SOMBRA_MAPA_LADO - 1;
    if (ix0 > ix1 || iy0 > iy1) return;

    sm->casters++;
    for (y = iy0; y <= iy1; y++) {
        float py = (float)y + 0.5f;
        for (x = ix0; x <= ix1; x++) {
            float px = (float)x + 0.5f;
            float w0 = ((x1 - px) * (y2 - py) - (y1 - py) * (x2 - px)) * inv_area;
            float w1 = ((x2 - px) * (y0 - py) - (y2 - py) * (x0 - px)) * inv_area;
            float w2 = 1.0f - w0 - w1;
            if (w0 < -0.001f || w1 < -0.001f || w2 < -0.001f) continue;
            float z = w0 * z0 + w1 * z1 + w2 * z2;
            if (z < 0.0f) z = 0.0f;
            if (z > 1.0f) z = 1.0f;
            u8 zb = (u8)(z * 254.0f + 0.5f);
            int off = y * SOMBRA_MAPA_LADO + x;
            if (zb < sm->prof[off]) sm->prof[off] = zb;
        }
    }
}

void Sombra_MapaRasterCaixa(VktShadowMap *sm, const float mn[3], const float mx[3])
{
    static const int tris[12][3] = {
        {0,1,3}, {0,3,2}, {4,6,7}, {4,7,5},
        {0,4,5}, {0,5,1}, {2,3,7}, {2,7,6},
        {0,2,6}, {0,6,4}, {1,5,7}, {1,7,3}
    };
    float v[8][3];
    int i;
    if (!sm || !mn || !mx) return;
    for (i = 0; i < 8; i++) {
        v[i][0] = (i & 1) ? mx[0] : mn[0];
        v[i][1] = (i & 2) ? mx[1] : mn[1];
        v[i][2] = (i & 4) ? mx[2] : mn[2];
    }
    for (i = 0; i < 12; i++) Sombra_MapaRasterTri(sm, v[tris[i][0]], v[tris[i][1]], v[tris[i][2]]);
}

float Sombra_MapaAmostrarPcf(const VktShadowMap *sm, const float pos_mundo[3], float bias)
{
    float sx, sy, sz;
    int cx, cy, dx, dy, cont = 0, lit = 0;
    if (!sm || !pos_mundo) return 1.0f;
    sm_projetar(sm, pos_mundo, &sx, &sy, &sz);
    if (sx < 0.0f || sx >= (float)SOMBRA_MAPA_LADO || sy < 0.0f || sy >= (float)SOMBRA_MAPA_LADO) return 1.0f;
    if (sz < 0.0f || sz > 1.0f) return 1.0f;
    cx = (int)(sx + 0.5f);
    cy = (int)(sy + 0.5f);
    float z_cmp = (sz - (bias > 0.0f ? bias : 0.018f)) * 254.0f;
    for (dy = -1; dy <= 1; dy++) {
        int y = cy + dy;
        if (y < 0 || y >= SOMBRA_MAPA_LADO) continue;
        for (dx = -1; dx <= 1; dx++) {
            int x = cx + dx;
            if (x < 0 || x >= SOMBRA_MAPA_LADO) continue;
            u8 d = sm->prof[y * SOMBRA_MAPA_LADO + x];
            cont++;
            if (d == 0xFFu || z_cmp <= (float)d) lit++;
        }
    }
    return cont > 0 ? (float)lit / (float)cont : 1.0f;
}

void Sombra_MapaGerarTextura(const VktShadowMap *sm, u32 *out_rgba, int forca_alfa)
{
    int x, y, dx, dy;
    if (!sm || !out_rgba) return;
    if (forca_alfa <= 0) forca_alfa = SOMBRA_FORCA;
    if (forca_alfa > 128) forca_alfa = 128;
    for (y = 0; y < SOMBRA_MAPA_LADO; y++) {
        for (x = 0; x < SOMBRA_MAPA_LADO; x++) {
            int soma = 0, cont = 0;
            for (dy = -1; dy <= 1; dy++) {
                int yy = y + dy;
                if (yy < 0 || yy >= SOMBRA_MAPA_LADO) continue;
                for (dx = -1; dx <= 1; dx++) {
                    int xx = x + dx;
                    if (xx < 0 || xx >= SOMBRA_MAPA_LADO) continue;
                    soma += (sm->prof[yy * SOMBRA_MAPA_LADO + xx] < 0xFFu) ? 1 : 0;
                    cont++;
                }
            }
            /* Zera bordas extremas para clamping limpo no GS */
            if (x == 0 || y == 0 || x == SOMBRA_MAPA_LADO - 1 || y == SOMBRA_MAPA_LADO - 1) soma = 0;
            u32 a = cont > 0 ? (u32)((forca_alfa * soma) / cont) : 0u;
            out_rgba[y * SOMBRA_MAPA_LADO + x] = a << 24;
        }
    }
}

int Sombra_MapaProjetarGrade(const VktShadowMap *sm, VECTOR *pos, VECTOR *st, float cx, float cz, float raio,
                             float (*chao)(float x, float z, const void *ctx), const void *ctx)
{
    static const int q[6][2] = { { 0, 0 }, { 1, 0 }, { 1, 1 }, { 0, 0 }, { 1, 1 }, { 0, 1 } };
    float y[5][5];
    int i, j, k, n = 0;
    if (!sm || !pos || !st) return 0;
    for (j = 0; j < 5; j++)
        for (i = 0; i < 5; i++) {
            float px = cx - raio + 0.5f * raio * (float)i;
            float pz = cz - raio + 0.5f * raio * (float)j;
            y[j][i] = (chao ? chao(px, pz, ctx) : 0.0f) + SOMBRA_ACIMA;
        }
    for (j = 0; j < 4; j++)
        for (i = 0; i < 4; i++)
            for (k = 0; k < 6; k++, n++) {
                int a = i + q[k][0], b = j + q[k][1];
                float wx = cx - raio + 0.5f * raio * (float)a;
                float wy = y[b][a];
                float wz = cz - raio + 0.5f * raio * (float)b;
                float pw[3] = { wx, wy, wz };
                float sx, sy, sz;
                sm_projetar(sm, pw, &sx, &sy, &sz);
                pos[n][0] = wx; pos[n][1] = wy; pos[n][2] = wz; pos[n][3] = 1.0f;
                st[n][0] = sx / (float)(SOMBRA_MAPA_LADO - 1);
                st[n][1] = sy / (float)(SOMBRA_MAPA_LADO - 1);
                st[n][2] = 0.0f;
                st[n][3] = 1.0f;
            }
    return n;
}

void Sombra_MapaConfigurarGlobal(const float dir_luz[3], float raio, int forca_alfa)
{
    float zero[3] = { 0.0f, 0.0f, 0.0f };
    s_sm_global.ativo = 1;
    s_sm_global.forca_alfa = forca_alfa > 0 ? (forca_alfa > 128 ? 128 : forca_alfa) : SOMBRA_FORCA;
    Sombra_MapaOrtho(&s_sm_global, zero, dir_luz, raio > 0.25f ? raio : 3.5f, 12.0f);
}

void Sombra_MapaDesligarGlobal(void)
{
    s_sm_global.ativo = 0;
}

VktShadowMap *Sombra_MapaGlobal(void)
{
    return &s_sm_global;
}

static float sm_degrau_teste(float x, float z, const void *ctx)
{
    (void)z; (void)ctx;
    return x >= 0.5f ? 0.5f : 0.0f;
}

int Sombra_MapaTeste(char *msg, int max)
{
    static VktShadowMap sm;
    static u32 tex[SOMBRA_MAPA_LADO * SOMBRA_MAPA_LADO];
    static VECTOR gpos[SOMBRA_VERTS], gst[SOMBRA_VERTS];
    const float alvo[3] = { 0.0f, 0.5f, 0.0f };
    const float luz[3] = { 0.5f, -1.0f, 0.25f };
    const float mn[3] = { -0.4f, 0.0f, -0.4f }, mx[3] = { 0.4f, 1.8f, 0.4f };
    const float p_sombra[3] = { 0.45f, 0.0f, 0.22f };   /* onde o topo da caixa projeta na direção da luz */
    const float p_sol[3] = { -1.2f, 0.0f, -0.6f };      /* lado iluminado */
    const float p_longe[3] = { 10.0f, 0.0f, 10.0f };    /* fora do frustum ortográfico */
    const float p_topo[3] = { 0.0f, 1.8f, 0.0f };       /* topo do caster: bias evita self-shadow acne */

    Sombra_MapaOrtho(&sm, alvo, luz, 3.0f, 10.0f);
    Sombra_MapaRasterCaixa(&sm, mn, mx);

    float l_sombra = Sombra_MapaAmostrarPcf(&sm, p_sombra, 0.02f);
    float l_sol = Sombra_MapaAmostrarPcf(&sm, p_sol, 0.02f);
    float l_longe = Sombra_MapaAmostrarPcf(&sm, p_longe, 0.02f);
    float l_topo = Sombra_MapaAmostrarPcf(&sm, p_topo, 0.03f);

    Sombra_MapaGerarTextura(&sm, tex, SOMBRA_FORCA);
    int tex_opacos = 0;
    for (int i = 0; i < SOMBRA_MAPA_LADO * SOMBRA_MAPA_LADO; i++)
        if ((tex[i] >> 24) > 0u) tex_opacos++;
    int canto_limpo = (tex[0] >> 24) == 0u;

    int nv = Sombra_MapaProjetarGrade(&sm, gpos, gst, 0.0f, 0.0f, 1.0f, sm_degrau_teste, 0);
    int degrau_ok = 0;
    for (int i = 0; i < nv; i++)
        if (gpos[i][0] >= 0.5f && gpos[i][1] > 0.5f) { degrau_ok = 1; break; }

    int ok = sm.casters == 12 && l_sombra < 0.35f && l_sol > 0.95f && l_longe > 0.99f &&
             l_topo > 0.70f && tex_opacos > 16 && canto_limpo && nv == SOMBRA_VERTS && degrau_ok;
    snprintf(msg, (size_t)max,
             "tris=%d sombra=%.2f sol=%.2f longe=%.2f topo=%.2f tex_px=%d degrau=%s",
             sm.casters, (double)l_sombra, (double)l_sol, (double)l_longe, (double)l_topo,
             tex_opacos, degrau_ok ? "OK" : "ERRO");
    return ok;
}
