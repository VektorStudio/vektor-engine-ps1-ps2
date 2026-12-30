#include "agua.h"

void Agua_Padrao(Agua *a, float x0, float z0, float largura, float profundidade, float nivel)
{
    a->ativa = 1;
    a->x0 = x0;
    a->z0 = z0;
    a->largura = largura;
    a->profundidade = profundidade;
    a->nivel = nivel;
    a->colunas = (int)(largura * 2.0f);
    a->fileiras = (int)(profundidade * 2.0f);
    if (a->colunas < 1) a->colunas = 1;
    if (a->fileiras < 1) a->fileiras = 1;
    if (a->colunas > AGUA_MAX_COLUNAS) a->colunas = AGUA_MAX_COLUNAS;
    if (a->fileiras > AGUA_MAX_FILEIRAS) a->fileiras = AGUA_MAX_FILEIRAS;
    a->kx = 1.7f;
    a->kz = 1.1f;
    a->amplitude = 0.25f;
    a->hk = 120.0f;
    a->cor[0] = 30.0f;
    a->cor[1] = 70.0f;
    a->cor[2] = 140.0f;
    a->cor[3] = 128.0f;
    a->mar = 0;
    a->corr[0] = a->corr[1] = 0.0f;
    a->vel = 1.0f;
    a->foto = 0;
    a->azulejo = 4.0f;
}

float Agua_Seno(float u)
{
    /* a mesma ordem de contas do vu1.vsm (VU1Motor_Agua) */
    float r = u * 0.15915494f;
    float n = (float)(int)(r + 1024.5f) - 1024.0f; /* o FTOI0 corta para o inteiro (positivo aqui) */
    r = (r - n) * 6.2831853f;
    float r2 = r * r;
    float p = r2 * -0.00019841270f + 0.0083333333f;
    p = p * r2 + -0.16666667f;
    p = p * r2 + 1.0f;
    return p * r;
}

void Agua_Vertice(const Agua *a, float t, float x, float z, float *y, float cor[4])
{
    float s = Agua_Seno(a->kx * x + t), c = Agua_Seno(a->kz * z + (1.3f * t + 1.5707964f));
    *y = (s + c) * (0.5f * a->amplitude);
    for (int e = 0; e < 3; e++) cor[e] = a->cor[e] + *y * a->hk;
    cor[3] = a->cor[3];
}

int Agua_Malha(const Agua *a, float t, VECTOR *pos, VECTOR *cor, int max)
{
    float dx = a->largura / (float)a->colunas, dz = a->profundidade / (float)a->fileiras;
    int n = 0;
    static const int q[6][2] = { { 0, 0 }, { 1, 0 }, { 1, 1 }, { 0, 0 }, { 1, 1 }, { 0, 1 } };
    for (int j = 0; j < a->fileiras; j++)
        for (int i = 0; i < a->colunas && n + 6 <= max; i++)
            for (int k = 0; k < 6; k++, n++) {
                float x = a->x0 + (float)(i + q[k][0]) * dx, z = a->z0 + (float)(j + q[k][1]) * dz, y, c[4];
                Agua_Vertice(a, t, x, z, &y, c);
                pos[n][0] = x;
                pos[n][1] = y + a->nivel;
                pos[n][2] = z;
                pos[n][3] = 1.0f;
                for (int e = 0; e < 4; e++) cor[n][e] = c[e] * (1.0f / 128.0f);
            }
    return n;
}
