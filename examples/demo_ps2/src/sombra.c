#include "sombra.h"

#include <math.h>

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
