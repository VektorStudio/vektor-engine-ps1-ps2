#include "luz.h"

#include <math.h>
#include <stdlib.h>
#include <string.h>

static float s_dir[LUZ_DIRECIONAIS][3], s_cor[LUZ_DIRECIONAIS][3], s_amb[3];
static int s_versao = 1, s_iniciada, s_modo = LUZ_SH;

static void Garantir(void)
{
    if (!s_iniciada) Luz_Neutra();
}

void Luz_Neutra(void)
{
    s_iniciada = 1;
    for (int i = 0; i < LUZ_DIRECIONAIS; i++) Luz_Direcional(i, 0, 0, 0, 0, 0, 0);
    Luz_Ambiente(1.0f, 1.0f, 1.0f);
}

void Luz_Padrao(void)
{
    s_iniciada = 1;
    /* a câmera fica atrás do jogador (em -Z, olhando para +Z): a principal vem de cima e de -Z, a de preenchimento do
     * lado (+X) e a de contorno de trás (+Z) */
    Luz_Direcional(0, -0.4f, 0.8f, -0.45f, 0.75f, 0.72f, 0.68f);
    Luz_Direcional(1, 0.8f, 0.2f, -0.3f, 0.22f, 0.24f, 0.30f);
    Luz_Direcional(2, 0.0f, 0.4f, 1.0f, 0.15f, 0.15f, 0.15f);
    Luz_Ambiente(0.42f, 0.42f, 0.45f);
}

void Luz_Direcional(int i, float dx, float dy, float dz, float r, float g, float b)
{
    if (i < 0 || i >= LUZ_DIRECIONAIS) return;
    s_iniciada = 1;
    float n = sqrtf(dx * dx + dy * dy + dz * dz);
    if (n < 1e-6f) { /* sem direção: desligada */
        n = 1.0f;
        dx = dy = dz = r = g = b = 0.0f;
    }
    s_dir[i][0] = dx / n;
    s_dir[i][1] = dy / n;
    s_dir[i][2] = dz / n;
    s_cor[i][0] = r;
    s_cor[i][1] = g;
    s_cor[i][2] = b;
    s_versao++;
}

void Luz_Ambiente(float r, float g, float b)
{
    s_iniciada = 1;
    s_amb[0] = r;
    s_amb[1] = g;
    s_amb[2] = b;
    s_versao++;
}

int Luz_Versao(void)
{
    Garantir();
    return s_versao;
}

int Luz_Ler(int i, float out_dir[3], float out_cor[3])
{
    Garantir();
    if (i < 0 || i >= LUZ_DIRECIONAIS || !out_dir || !out_cor) return 0;
    float soma_c = s_cor[i][0] + s_cor[i][1] + s_cor[i][2];
    float soma_d = fabsf(s_dir[i][0]) + fabsf(s_dir[i][1]) + fabsf(s_dir[i][2]);
    if (soma_c < 1e-5f || soma_d < 1e-5f) return 0;
    out_dir[0] = s_dir[i][0]; out_dir[1] = s_dir[i][1]; out_dir[2] = s_dir[i][2];
    out_cor[0] = s_cor[i][0]; out_cor[1] = s_cor[i][1]; out_cor[2] = s_cor[i][2];
    return 1;
}

void Luz_Matriz(VECTOR c[5])
{
    Garantir();
    memset(c, 0, 5 * sizeof(VECTOR));
    for (int e = 0; e < 3; e++) {
        c[3][e] = s_amb[e];
        for (int i = 0; i < LUZ_DIRECIONAIS; i++) {
            for (int k = 0; k < 3; k++) c[k][e] += 0.5f * s_cor[i][e] * s_dir[i][k];
            c[3][e] += 0.25f * s_cor[i][e];
        }
        c[4][e] = 255.0f;
    }
}

void Luz_Modo(int modo)
{
    modo = modo == LUZ_HALF_LAMBERT ? LUZ_HALF_LAMBERT : LUZ_SH;
    if (modo != s_modo) {
        s_modo = modo;
        s_versao++; /* quem guarda cores já iluminadas refaz */
    }
}

int Luz_ModoAtual(void) { return s_modo; }

void Luz_MatrizHL(VECTOR h[LUZ_HL_QW])
{
    Garantir();
    memset(h, 0, LUZ_HL_QW * sizeof(VECTOR));
    for (int i = 0; i < LUZ_DIRECIONAIS; i++)
        for (int k = 0; k < 3; k++) {
            h[k][i] = 0.5f * s_dir[i][k];
            h[4 + i][k] = s_cor[i][k];
        }
    for (int e = 0; e < 3; e++) {
        h[3][e] = 0.5f;
        h[7][e] = s_amb[e];
    }
}

void Luz_CoresHalfLambert(VECTOR *saida, const VECTOR *cor, const VECTOR *normal, int n)
{
    VECTOR h[LUZ_HL_QW];
    Luz_MatrizHL(h);
    for (int i = 0; i < n; i++) {
        const float *nv = normal[i];
        float q[LUZ_DIRECIONAIS];
        for (int j = 0; j < LUZ_DIRECIONAIS; j++) {
            /* na ordem da VU1: x, y, z e o 0,5 */
            float t = h[0][j] * nv[0] + h[1][j] * nv[1] + h[2][j] * nv[2] + h[3][j];
            q[j] = t * t;
        }
        for (int e = 0; e < 3; e++) {
            float l = h[4][e] * q[0] + h[5][e] * q[1] + h[6][e] * q[2] + h[7][e];
            if (l < 0.0f) l = 0.0f;
            float v = cor[i][e] * l;
            saida[i][e] = v > LUZ_TETO ? LUZ_TETO : v;
        }
        saida[i][3] = cor[i][3];
    }
}

void Luz_Cores(VECTOR *saida, const VECTOR *cor, const VECTOR *normal, int n)
{
    if (s_modo == LUZ_HALF_LAMBERT) {
        Luz_CoresHalfLambert(saida, cor, normal, n);
        return;
    }
    VECTOR c[5];
    Luz_Matriz(c);
    for (int i = 0; i < n; i++) {
        const float *nv = normal[i];
        for (int e = 0; e < 3; e++) {
            float l = c[0][e] * nv[0] + c[1][e] * nv[1] + c[2][e] * nv[2] + c[3][e];
            if (l < 0.0f) l = 0.0f;
            float v = cor[i][e] * l;
            saida[i][e] = v > LUZ_TETO ? LUZ_TETO : v;
        }
        saida[i][3] = cor[i][3];
    }
}

void Luz_CoresCel(VECTOR *saida, const VECTOR *cor, const VECTOR *normal, int n, int faixas)
{
    VECTOR c[5], h[LUZ_HL_QW];
    Luz_Matriz(c);
    int hl = s_modo == LUZ_HALF_LAMBERT; /* DT-479: a CorCel e a TexCel da VU1 também fazem o Half-Lambert antes das faixas */
    if (hl) Luz_MatrizHL(h);
    float k = (float)(faixas < 2 ? 2 : faixas), ik = 1.0f / k;
    for (int i = 0; i < n; i++) {
        const float *nv = normal[i];
        float q[LUZ_DIRECIONAIS];
        for (int j = 0; hl && j < LUZ_DIRECIONAIS; j++) {
            float t = h[0][j] * nv[0] + h[1][j] * nv[1] + h[2][j] * nv[2] + h[3][j];
            q[j] = t * t;
        }
        for (int e = 0; e < 3; e++) {
            float l = hl ? h[4][e] * q[0] + h[5][e] * q[1] + h[6][e] * q[2] + h[7][e]
                         : c[0][e] * nv[0] + c[1][e] * nv[1] + c[2][e] * nv[2] + c[3][e];
            if (l < 0.0f) l = 0.0f;
            l = (float)(int)(l * k + 0.5f) * ik; /* o FTOI0 da VU1 trunca: com l >= 0 é o arredondamento */
            float v = cor[i][e] * l;
            saida[i][e] = v > LUZ_TETO ? LUZ_TETO : v;
        }
        saida[i][3] = cor[i][3];
    }
}

/* a ordem dos vértices pela posição (x, y, z), para juntar os que estão no mesmo lugar */

static const float *s_ord_pos;
static int s_ord_passo;
static int Comparar(const void *a, const void *b)
{
    const float *p = s_ord_pos + *(const int *)a * s_ord_passo, *q = s_ord_pos + *(const int *)b * s_ord_passo;
    for (int k = 0; k < 3; k++) {
        if (p[k] < q[k]) return -1;
        if (p[k] > q[k]) return 1;
    }
    return 0;
}

int Luz_Normais(VECTOR *nrm, const float *pos, int passo, int n, int suave)
{
    n = n / 3 * 3;
    if (n <= 0) return 1;
    /* a normal de cada face (b - a) x (c - a) e o centro do modelo */
    float centro[3] = { 0, 0, 0 };
    for (int i = 0; i < n; i++)
        for (int k = 0; k < 3; k++) centro[k] += pos[i * passo + k];
    for (int k = 0; k < 3; k++) centro[k] /= (float)n;
    float lado = 0.0f;
    for (int t = 0; t < n; t += 3) {
        const float *a = pos + t * passo, *b = pos + (t + 1) * passo, *c = pos + (t + 2) * passo;
        float u[3] = { b[0] - a[0], b[1] - a[1], b[2] - a[2] }, v[3] = { c[0] - a[0], c[1] - a[1], c[2] - a[2] };
        float f[3] = { u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0] };
        float m = sqrtf(f[0] * f[0] + f[1] * f[1] + f[2] * f[2]);
        /* a soma do lado para onde as faces apontam (pesada pela área: o tamanho do f) */
        for (int k = 0; k < 3; k++) lado += f[k] * ((a[k] + b[k] + c[k]) * (1.0f / 3.0f) - centro[k]);
        if (m < 1e-12f) {
            f[0] = f[2] = 0.0f;
            f[1] = m = 1.0f;
        }
        for (int j = 0; j < 3; j++) {
            for (int k = 0; k < 3; k++) nrm[t + j][k] = f[k] / m;
            nrm[t + j][3] = 0.0f;
        }
    }
    if (lado < 0.0f)
        for (int i = 0; i < n; i++)
            for (int k = 0; k < 3; k++) nrm[i][k] = -nrm[i][k];
    if (!suave) return 1;
    /* suave: os vértices na mesma posição, em ordem; cada um soma as faces do grupo a menos de 60 graus da sua */
    int *ord = (int *)malloc((size_t)n * sizeof(int));
    float (*face)[3] = (float (*)[3])malloc((size_t)(n / 3) * sizeof *face);
    if (!ord || !face) {
        free(ord);
        free(face);
        return 0;
    }
    for (int t = 0; t < n / 3; t++)
        for (int k = 0; k < 3; k++) face[t][k] = nrm[t * 3][k];
    for (int i = 0; i < n; i++) ord[i] = i;
    s_ord_pos = pos;
    s_ord_passo = passo;
    qsort(ord, (size_t)n, sizeof(int), Comparar);
    for (int g = 0; g < n;) {
        int h = g + 1;
        while (h < n && Comparar(&ord[g], &ord[h]) == 0) h++;
        if (h - g > 1 && h - g <= 64) { /* grupo grande demais (um ponto com muitas faces): fica a normal da face */
            for (int x = g; x < h; x++) {
                const float *fx = face[ord[x] / 3];
                float s[3] = { 0, 0, 0 };
                for (int y = g; y < h; y++) {
                    const float *fy = face[ord[y] / 3];
                    if (fx[0] * fy[0] + fx[1] * fy[1] + fx[2] * fy[2] >= 0.5f)
                        for (int k = 0; k < 3; k++) s[k] += fy[k];
                }
                float m = sqrtf(s[0] * s[0] + s[1] * s[1] + s[2] * s[2]);
                if (m > 1e-6f)
                    for (int k = 0; k < 3; k++) nrm[ord[x]][k] = s[k] / m;
            }
        }
        g = h;
    }
    free(ord);
    free(face);
    return 1;
}
