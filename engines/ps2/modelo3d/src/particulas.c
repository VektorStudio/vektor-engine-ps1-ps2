#include "particulas.h"
#include "pedacos.h"

#include <math.h>
#include <stdio.h>
#include <string.h>

static float s_p[PART_MAX][3], s_v[PART_MAX][3], s_vida[PART_MAX], s_total[PART_MAX], s_tam[PART_MAX], s_c[PART_MAX][3];
static int s_n; /* as vivas ficam em 0..s_n-1 (a que morre troca de lugar com a última) */
static float s_g = 9.8f;
static VECTOR s_pos[PART_MAX] __attribute__((aligned(16)));
static u32 s_cor[PART_MAX][4] __attribute__((aligned(16)));
static int s_vivas;
static u32 s_tex[PART_TEX_LADO * PART_TEX_LADO] __attribute__((aligned(16)));
static int s_tex_pronta;
static u32 s_sorteio = 12345u;

void Particulas_Limpar(void) { s_n = s_vivas = 0; }

void Particulas_Gravidade(float g) { s_g = g; }

int Particulas_Emitir(float x, float y, float z, float vx, float vy, float vz, float vida, float tamanho, float r, float g, float b)
{
    if (s_n >= PART_MAX || vida <= 0.0f) return -1;
    int i = s_n++;
    s_p[i][0] = x;
    s_p[i][1] = y;
    s_p[i][2] = z;
    s_v[i][0] = vx;
    s_v[i][1] = vy;
    s_v[i][2] = vz;
    s_vida[i] = s_total[i] = vida;
    s_tam[i] = tamanho;
    s_c[i][0] = r;
    s_c[i][1] = g;
    s_c[i][2] = b;
    return i;
}

/* um número de 0 a 1 (o sorteio fixo: um LCG) */
static float Sorteio(void)
{
    s_sorteio = s_sorteio * 1664525u + 1013904223u;
    return (float)(s_sorteio >> 8) * (1.0f / 16777216.0f);
}

int Particulas_Explosao(float x, float y, float z, int n, float velocidade, float vida, float tamanho, float r, float g, float b)
{
    int feitas = 0;
    s_sorteio = 12345u;
    for (int k = 0; k < n; k++) {
        float ang = 6.2831853f * Sorteio(), sobe = 0.2f + 0.8f * Sorteio(), forca = velocidade * (0.5f + 0.5f * Sorteio());
        float lado = sqrtf(1.0f - sobe * sobe);
        if (Particulas_Emitir(x, y, z, cosf(ang) * lado * forca, sobe * forca, sinf(ang) * lado * forca, vida * (0.7f + 0.3f * Sorteio()), tamanho, r, g,
                              b) < 0)
            break;
        feitas++;
    }
    return feitas;
}

void Particulas_Passo(float dt)
{
    for (int i = 0; i < s_n;) {
        s_vida[i] -= dt;
        if (s_vida[i] <= 0.0f) { /* morreu: a última vem para o lugar dela */
            int u = --s_n;
            if (u == i) break; /* AEC: era a última; copiar sobre ela mesma é indefinido no memcpy */
            memcpy(s_p[i], s_p[u], sizeof s_p[i]);
            memcpy(s_v[i], s_v[u], sizeof s_v[i]);
            s_vida[i] = s_vida[u];
            s_total[i] = s_total[u];
            s_tam[i] = s_tam[u];
            memcpy(s_c[i], s_c[u], sizeof s_c[i]);
            continue;
        }
        s_v[i][1] -= s_g * dt;
        for (int e = 0; e < 3; e++) s_p[i][e] += s_v[i][e] * dt;
        i++;
    }
    for (int i = 0; i < s_n; i++) {
        for (int e = 0; e < 3; e++) s_pos[i][e] = s_p[i][e];
        s_pos[i][3] = s_tam[i];
        for (int e = 0; e < 3; e++) {
            float c = s_c[i][e] * 128.0f;
            s_cor[i][e] = c > 255.0f ? 255u : (c < 0.0f ? 0u : (u32)c);
        }
        s_cor[i][3] = (u32)(128.0f * s_vida[i] / s_total[i]);
    }
    s_vivas = s_n;
    /* F59: os cacos do objeto quebrado andam e vão no fim da lista (o mesmo desenho; até encher o PART_MAX) */
    s_vivas += Pedacos_Quadro((float (*)[4])(s_pos + s_n), (unsigned (*)[4])(s_cor + s_n), PART_MAX - s_n);
}

int Particulas_Vivas(const VECTOR **pos, const u32 (**cor)[4])
{
    *pos = s_pos;
    *cor = (const u32(*)[4])s_cor;
    return s_vivas;
}

const u32 *Particulas_Textura(void)
{
    if (!s_tex_pronta) {
        for (int y = 0; y < PART_TEX_LADO; y++)
            for (int x = 0; x < PART_TEX_LADO; x++) {
                float dx = ((float)x + 0.5f) / (PART_TEX_LADO / 2) - 1.0f, dy = ((float)y + 0.5f) / (PART_TEX_LADO / 2) - 1.0f;
                float d = 1.0f - sqrtf(dx * dx + dy * dy);
                if (d < 0.0f) d = 0.0f;
                u32 a = (u32)(128.0f * d * (2.0f - d)); /* cai suave até a borda */
                s_tex[y * PART_TEX_LADO + x] = 0x808080u | (a << 24);
            }
        s_tex_pronta = 1;
    }
    return s_tex;
}

/* o FTOI4 da VU1: x 16 e corta para o inteiro de 32 bits (satura) */
static u32 Ftoi4(float v)
{
    float f = v * 16.0f;
    if (f >= 2147483520.0f) return 0x7FFFFFFFu;
    if (f <= -2147483648.0f) return 0x80000000u;
    return (u32)(s32)f;
}

static PartFlipCfg s_flip = { 0, 0, 8, 1, 1, 8 };

void Particulas_Projetar(MATRIX m, const float *tam, const VECTOR pos, const u32 *cor, int z16, u32 saida[6][4])
{
    float h[4];
    for (int e = 0; e < 4; e++) h[e] = m[e] * pos[0] + m[4 + e] * pos[1] + m[8 + e] * pos[2] + m[12 + e];
    float w = h[3], aw = fabsf(w);
    /* o CLIPW compara com |w|; o x testado é max(|x|, tam[3] * w) (tam[3] = -1e6: atrás da câmera, w < 0, falha) */
    float ax = fabsf(h[0]), kw = tam[3] * w;
    if (kw > ax) ax = kw;
    int fora = ax > aw || h[1] > aw || h[1] < -aw || h[2] > aw || h[2] < -aw;
    float q = 1.0f / w;
    const float vz = z16 ? 32767.0f / 16.0f : 67108864.0f;
    float c[3] = { h[0] * q * 2048.0f + 2048.0f, h[1] * q * -2048.0f + 2048.0f, h[2] * q * vz + vz };
    float meia[2];
    for (int e = 0; e < 2; e++) {
        meia[e] = tam[e] * pos[3] * q;
        if (meia[e] > tam[2]) meia[e] = tam[2];
    }
    u32 adc = fora ? 0x8000u : 0x7FFFu;
    memset(saida, 0, 6 * 16);
    u32 u0 = 0, v0 = 0, u1 = PART_TEX_LADO * 16u, v1 = PART_TEX_LADO * 16u;
    if (s_flip.ativo && s_flip.colunas > 0 && s_flip.linhas > 0) {
        float vida_norm = (float)cor[3] * (1.0f / 128.0f);
        int q = Particulas_QuadroAtual(vida_norm, s_flip.quadro_ini, s_flip.total_quadros);
        int col = q % s_flip.colunas;
        int lin = q / s_flip.colunas;
        u32 du = (PART_TEX_LADO * 16u) / (u32)s_flip.colunas;
        u32 dv = (PART_TEX_LADO * 16u) / (u32)s_flip.linhas;
        u0 = (u32)col * du;
        v0 = (u32)lin * dv;
        u1 = u0 + du;
        v1 = v0 + dv;
    }
    for (int v = 0; v < 2; v++) {
        u32 *uv = saida[v * 3], *rgba = saida[v * 3 + 1], *xyz = saida[v * 3 + 2];
        if (v == 0) {
            uv[0] = u0;
            uv[1] = v0;
            uv[3] = 0x3F800000u;
        } else {
            uv[0] = u1;
            uv[1] = v1;
        }
        memcpy(rgba, cor, 16);
        float s = v == 0 ? -1.0f : 1.0f;
        xyz[0] = Ftoi4(c[0] + s * meia[0]);
        xyz[1] = Ftoi4(c[1] + s * meia[1]);
        xyz[2] = Ftoi4(c[2]);
        xyz[3] = adc;
    }
}

int Particulas_Teste(char *msg, int max)
{
    Particulas_Limpar();
    float g = s_g;
    Particulas_Gravidade(9.8f);
    Particulas_Emitir(0.0f, 10.0f, 0.0f, 1.0f, 5.0f, -2.0f, 2.0f, 0.3f, 1.0f, 0.5f, 0.25f);
    const float dt = 1.0f / 60.0f;
    const int passos = 30;
    for (int k = 0; k < passos; k++) Particulas_Passo(dt);
    /* a fórmula do passo (v primeiro, depois p): p = p0 + v0 n dt - g dt² n (n + 1) / 2 */
    float nn = (float)passos;
    float esp[3] = { 1.0f * nn * dt, 10.0f + 5.0f * nn * dt - 9.8f * dt * dt * nn * (nn + 1.0f) * 0.5f, -2.0f * nn * dt };
    const VECTOR *pos;
    const u32(*cor)[4];
    int n = Particulas_Vivas(&pos, &cor), erro = 0;
    unsigned alfa = n == 1 ? (unsigned)cor[0][3] : 0u;
    float pior = 0.0f;
    for (int e = 0; e < 3 && n == 1; e++)
        if (fabsf(pos[0][e] - esp[e]) > pior) pior = fabsf(pos[0][e] - esp[e]);
    /* o alfa: 128 * (2 - 0,5) / 2 = 96; a cor 1, 0,5, 0,25 = 128, 64, 32 */
    if (n != 1 || pior > 0.001f || cor[0][3] < 95 || cor[0][3] > 96 || cor[0][0] != 128 || cor[0][1] != 64 || cor[0][2] != 32) erro = 1;
    /* morre no fim da vida; a explosão não passa do máximo */
    for (int k = 0; k < 120; k++) Particulas_Passo(dt);
    int depois = Particulas_Vivas(&pos, &cor);
    int feitas = Particulas_Explosao(0, 1, 0, PART_MAX + 50, 3.0f, 1.0f, 0.1f, 1, 1, 1);
    Particulas_Passo(dt);
    int vivas = Particulas_Vivas(&pos, &cor);
    if (depois != 0 || feitas != PART_MAX || vivas != PART_MAX) erro = 1;
    Particulas_Limpar();
    Particulas_Gravidade(g);
    snprintf(msg, (size_t)max, "fisica a %.4f m da formula, alfa %u, %d vivas no fim; explosao de %d: %d feitas",
             (double)pior, alfa, depois, PART_MAX + 50, feitas);
    return !erro;
}

void Particulas_Flipbook(int atlas, int cols, int rows, int quadro_ini, int total)
{
    s_flip.atlas = atlas;
    s_flip.colunas = cols > 0 ? cols : 1;
    s_flip.linhas = rows > 0 ? rows : 1;
    s_flip.quadro_ini = quadro_ini >= 0 ? quadro_ini : 0;
    s_flip.total_quadros = total > 0 ? total : (s_flip.colunas * s_flip.linhas);
    s_flip.ativo = 1;
}

PartFlipCfg Particulas_FlipCfg(void) { return s_flip; }

int Particulas_QuadroAtual(float vida_norm, int quadro_ini, int total)
{
    if (total <= 1) return quadro_ini;
    float prog = 1.0f - (vida_norm < 0.0f ? 0.0f : (vida_norm > 1.0f ? 1.0f : vida_norm));
    int span = total - quadro_ini;
    if (span <= 0) span = 1;
    int q = quadro_ini + (int)(prog * (float)span);
    if (q >= total) q = total - 1;
    if (q < quadro_ini) q = quadro_ini;
    return q;
}

int Particulas_TesteFlip(char *msg, int max)
{
    PartFlipCfg ant = s_flip;
    Particulas_Flipbook(0, 8, 1, 1, 8);
    int q0 = Particulas_QuadroAtual(1.0f, 1, 8);
    int qm = Particulas_QuadroAtual(0.5f, 1, 8);
    int q1 = Particulas_QuadroAtual(0.0f, 1, 8);
    PartFlipCfg c = Particulas_FlipCfg();
    s_flip = ant;
    int ok = c.ativo == 1 && q0 == 1 && qm >= 3 && qm <= 5 && q1 == 7;
    snprintf(msg, (size_t)max, "cols=%d q=(%d,%d,%d)", c.colunas, q0, qm, q1);
    return ok;
}
