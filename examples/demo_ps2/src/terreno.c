#include "terreno.h"
#include "terreno_ia.h"

#include <math.h>
#include <stdio.h>

static TerrSetor s_setores[TERR_MAX_SETORES];
static int s_n_setores;

static int Lado(void) { return g_TerrLado >= 2 && g_TerrLado <= TERR_MAX_LADO && g_TerrTamanho > 0.0f ? g_TerrLado : 0; }

int Terreno_Existe(void) { return Lado() > 0; }

/* o lado da célula e a coordenada do vértice i (de -tamanho/2 a +tamanho/2) */
static float Celula(void) { return g_TerrTamanho / (float)(Lado() - 1); }
static float Coord(int i) { return -0.5f * g_TerrTamanho + (float)i * Celula(); }

static int Vert(VECTOR *pos, VECTOR *cor, int o, int x, int z)
{
    int n = Lado(), k = z * n + x;
    pos[o][0] = Coord(x);
    pos[o][1] = g_TerrAltura[k];
    pos[o][2] = Coord(z);
    pos[o][3] = 1.0f;
    cor[o][0] = g_TerrCor[k * 3];
    cor[o][1] = g_TerrCor[k * 3 + 1];
    cor[o][2] = g_TerrCor[k * 3 + 2];
    cor[o][3] = 1.0f;
    return o + 1;
}

int Terreno_Montar(VECTOR *pos, VECTOR *cor)
{
    int n = Lado(), o = 0;
    s_n_setores = 0;
    if (!n) return 0;
    int celulas = n - 1;
    for (int sz = 0; sz < celulas; sz += TERR_SETOR) {
        for (int sx = 0; sx < celulas; sx += TERR_SETOR) {
            TerrSetor *s = &s_setores[s_n_setores++];
            s->inicio = o;
            s->largura = celulas - sx < TERR_SETOR ? celulas - sx : TERR_SETOR;
            s->altura = celulas - sz < TERR_SETOR ? celulas - sz : TERR_SETOR;
            for (int z = sz; z < sz + TERR_SETOR && z < celulas; z++) {
                for (int x = sx; x < sx + TERR_SETOR && x < celulas; x++) {
                    /* a = (x0, z0), b = (x1, z0), c = (x1, z1), d = (x0, z1): abc e acd (o mesmo giro do chão de xadrez) */
                    o = Vert(pos, cor, o, x, z);
                    o = Vert(pos, cor, o, x + 1, z);
                    o = Vert(pos, cor, o, x + 1, z + 1);
                    o = Vert(pos, cor, o, x, z);
                    o = Vert(pos, cor, o, x + 1, z + 1);
                    o = Vert(pos, cor, o, x, z + 1);
                }
            }
            s->verts = o - s->inicio;
            for (int e = 0; e < 3; e++) s->min[e] = s->max[e] = pos[s->inicio][e];
            for (int v = s->inicio + 1; v < o; v++)
                for (int e = 0; e < 3; e++) {
                    if (pos[v][e] < s->min[e]) s->min[e] = pos[v][e];
                    if (pos[v][e] > s->max[e]) s->max[e] = pos[v][e];
                }
        }
    }
    return o;
}

int Terreno_Recolorir(VECTOR *cor, const unsigned char *grade, int amostra, int *onde)
{
    int n = Lado(), escuros = 0;
    if (onde) *onde = -1;
    if (!n) return 0;
    /* a mesma ordem do Terreno_Montar: setor por setor, célula por célula, os 6 cantos abc e acd */
    static const int CX[6] = { 0, 1, 1, 0, 1, 0 }, CZ[6] = { 0, 0, 1, 0, 1, 1 };
    int celulas = n - 1, o = 0;
    for (int sz = 0; sz < celulas; sz += TERR_SETOR)
        for (int sx = 0; sx < celulas; sx += TERR_SETOR)
            for (int z = sz; z < sz + TERR_SETOR && z < celulas; z++)
                for (int x = sx; x < sx + TERR_SETOR && x < celulas; x++)
                    for (int c = 0; c < 6; c++, o++) {
                        int k = (z + CZ[c]) * n + x + CX[c];
                        const unsigned char *f = grade ? grade + k * 3 : 0;
                        for (int e = 0; e < 3; e++)
                            cor[o][e] = f ? g_TerrCor[k * 3 + e] * ((float)f[e] * (1.0f / 128.0f)) : g_TerrCor[k * 3 + e];
                        if (f && (f[0] < 128 || f[1] < 128 || f[2] < 128)) escuros++;
                        if (onde && k == amostra && *onde < 0) *onde = o;
                    }
    return escuros;
}

const TerrSetor *Terreno_Setores(int *n)
{
    *n = s_n_setores;
    return s_setores;
}

float Terreno_Altura(float x, float z)
{
    int n = Lado();
    if (!n) return 0.0f;
    float c = Celula();
    float fx = (x + 0.5f * g_TerrTamanho) / c, fz = (z + 0.5f * g_TerrTamanho) / c;
    float lim = (float)(n - 1);
    if (fx < 0.0f) fx = 0.0f;
    if (fz < 0.0f) fz = 0.0f;
    if (fx > lim) fx = lim;
    if (fz > lim) fz = lim;
    int ix = (int)fx, iz = (int)fz;
    if (ix > n - 2) ix = n - 2;
    if (iz > n - 2) iz = n - 2;
    float u = fx - (float)ix, v = fz - (float)iz;
    float a = g_TerrAltura[iz * n + ix], b = g_TerrAltura[iz * n + ix + 1];
    float cc = g_TerrAltura[(iz + 1) * n + ix + 1], d = g_TerrAltura[(iz + 1) * n + ix];
    /* u >= v: o triângulo abc; senão, o acd */
    if (u >= v) return a + (b - a) * u + (cc - b) * v;
    return a + (cc - d) * u + (d - a) * v;
}

float Terreno_MenorAlturaRet(float x0, float x1, float z0, float z1, int *dentro, float *maior)
{
    int n = Lado();
    *dentro = 0;
    if (maior) *maior = 0.0f;
    if (!n) return 0.0f;
    float meio = 0.5f * g_TerrTamanho, c = Celula();
    *dentro = x0 >= -meio && x1 <= meio && z0 >= -meio && z1 <= meio;
    /* as células que tocam no retângulo (presas na grade) e os cantos delas */
    int i0 = (int)floorf((x0 + meio) / c), i1 = (int)floorf((x1 + meio) / c) + 1, j0 = (int)floorf((z0 + meio) / c), j1 = (int)floorf((z1 + meio) / c) + 1;
    if (i0 < 0) i0 = 0;
    if (j0 < 0) j0 = 0;
    if (i1 > n - 1) i1 = n - 1;
    if (j1 > n - 1) j1 = n - 1;
    /* FR7 (21/11/2026, a revisão dos agy): o retângulo todo além da grade deixava o i0/j0 acima de n - 1 (a 1ª leitura
     * fora do vetor) */
    if (i0 > n - 1) i0 = n - 1;
    if (j0 > n - 1) j0 = n - 1;
    float h = g_TerrAltura[j0 * n + i0], hx = h;
    for (int j = j0; j <= j1; j++)
        for (int i = i0; i <= i1; i++) {
            if (g_TerrAltura[j * n + i] < h) h = g_TerrAltura[j * n + i];
            if (g_TerrAltura[j * n + i] > hx) hx = g_TerrAltura[j * n + i];
        }
    if (maior) *maior = hx;
    return h;
}

int Terreno_Teste(char *msg, int max)
{
    int n = Lado();
    if (!n) {
        snprintf(msg, (size_t)max, "sem terreno");
        return 0;
    }
    /* nos vértices, a altura da tabela; no meio de cada célula (em cima da diagonal), a média dos 2 cantos dela */
    float pior = 0.0f;
    for (int z = 0; z < n; z++)
        for (int x = 0; x < n; x++) {
            float d = fabsf(Terreno_Altura(Coord(x), Coord(z)) - g_TerrAltura[z * n + x]);
            if (d > pior) pior = d;
        }
    for (int z = 0; z + 1 < n; z++)
        for (int x = 0; x + 1 < n; x++) {
            float meio = 0.5f * (g_TerrAltura[z * n + x] + g_TerrAltura[(z + 1) * n + x + 1]);
            float d = fabsf(Terreno_Altura(Coord(x) + 0.5f * Celula(), Coord(z) + 0.5f * Celula()) - meio);
            if (d > pior) pior = d;
        }
    /* os setores: em sequência, cobrindo todos os triângulos */
    int soma = 0, seguidos = 1;
    for (int i = 0; i < s_n_setores; i++) {
        if (s_setores[i].inicio != soma) seguidos = 0;
        soma += s_setores[i].verts;
    }
    int esperado = (n - 1) * (n - 1) * 6;
    /* a menor altura de um retângulo (a água escondida embaixo do chão, DT-202): nunca acima do chão em nenhum ponto dele
     * (21 x 21 pontos em 12 retângulos de tamanhos e lugares diferentes, com bordas fora das linhas da grade) */
    int acima = 0;
    for (int r = 0; r < 12; r++) {
        float lado = Celula() * (0.37f + 1.9f * (float)r), x0 = Coord(0) + Celula() * (0.21f + 2.3f * (float)r), z0 = Coord(0) + Celula() * (0.63f + 1.7f * (float)r);
        int dentro;
        float hm = Terreno_MenorAlturaRet(x0, x0 + lado, z0, z0 + lado, &dentro, 0);
        for (int a = 0; a <= 20; a++)
            for (int b = 0; b <= 20; b++)
                acima += hm > Terreno_Altura(x0 + lado * (float)a / 20.0f, z0 + lado * (float)b / 20.0f) + 1e-4f;
    }
    int dentro_meio, dentro_fora;
    Terreno_MenorAlturaRet(-1.0f, 1.0f, -1.0f, 1.0f, &dentro_meio, 0);
    Terreno_MenorAlturaRet(0.0f, g_TerrTamanho, 0.0f, 1.0f, &dentro_fora, 0);
    int ok = pior < 0.001f && seguidos && soma == esperado && s_n_setores > 0 && acima == 0 && dentro_meio && !dentro_fora;
    snprintf(msg, (size_t)max,
             "grade de %dx%d (%.1f m), %d triangulos em %d setores; altura de %.2f m no centro; maior erro %.4f m; a menor altura de 12 retangulos "
             "acima do chao em %d de 5292 pontos, o do meio %s e o que passa da borda %s",
             n, n, (double)g_TerrTamanho, soma / 3, s_n_setores, (double)Terreno_Altura(0.0f, 0.0f), (double)pior, acima,
             dentro_meio ? "dentro" : "FORA", dentro_fora ? "DENTRO" : "fora");
    return ok;
}
