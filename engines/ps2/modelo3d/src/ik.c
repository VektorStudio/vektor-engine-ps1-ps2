#include "ik.h"

#include <math.h>
#include <stdio.h>

static float Pontual(const float *a, const float *b) { return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]; }
static float Tam(const float *a) { return sqrtf(Pontual(a, a)); }

static void Normal(float *a)
{
    float t = Tam(a);
    if (t > 1e-12f)
        for (int e = 0; e < 3; e++) a[e] /= t;
}

static void Mul3(const float *r, const float *v, float *o)
{
    for (int i = 0; i < 3; i++) o[i] = r[i * 3] * v[0] + r[i * 3 + 1] * v[1] + r[i * 3 + 2] * v[2];
}

/* A rotação (3x3, linha a linha) que leva a direção a para a direção b (as duas unitárias). */
static void Ik_Rotacao(const float *a, const float *b, float *r)
{
    float v[3] = { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] }, c = Pontual(a, b);
    if (c < -0.99999f) {
        /* opostos: meia volta em volta de um eixo perpendicular a a */
        float e[3] = { 1, 0, 0 };
        if (fabsf(a[0]) > 0.9f) e[0] = 0, e[1] = 1;
        float x[3] = { a[1] * e[2] - a[2] * e[1], a[2] * e[0] - a[0] * e[2], a[0] * e[1] - a[1] * e[0] };
        Normal(x);
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++) r[i * 3 + j] = 2.0f * x[i] * x[j] - (i == j ? 1.0f : 0.0f);
        return;
    }
    /* Rodrigues: R = I + [v]x + [v]x^2 / (1 + c) */
    float k = 1.0f / (1.0f + c);
    float vx[9] = { 0, -v[2], v[1], v[2], 0, -v[0], -v[1], v[0], 0 };
    for (int i = 0; i < 3; i++)
        for (int j = 0; j < 3; j++) {
            float q = 0.0f;
            for (int m = 0; m < 3; m++) q += vx[i * 3 + m] * vx[m * 3 + j];
            r[i * 3 + j] = (i == j ? 1.0f : 0.0f) + vx[i * 3 + j] + q * k;
        }
}

void Ik_DoisOssos(const float *h, const float *k, const float *a, const float *t, float *r1, float *r2, float *k_novo)
{
    float hk[3], ka[3], ht[3];
    for (int e = 0; e < 3; e++) {
        hk[e] = k[e] - h[e];
        ka[e] = a[e] - k[e];
        ht[e] = t[e] - h[e];
    }
    float l1 = Tam(hk), l2 = Tam(ka), d = Tam(ht);
    /* P05: um osso de tamanho zero (o joelho no quadril ou no tornozelo, de um modelo mal montado) não tem ângulo; a
     * lei dos cossenos dividiria por 2·l1·d = 0 e o NaN iria para a pose. A perna fica como está. */
    if (l1 < 1e-5f || l2 < 1e-5f) {
        for (int i = 0; i < 9; i++) r1[i] = r2[i] = (i % 4 == 0) ? 1.0f : 0.0f;
        for (int e = 0; e < 3; e++) k_novo[e] = k[e];
        return;
    }
    float dir[3] = { ht[0], ht[1], ht[2] };
    Normal(dir);
    /* a distância possível: nem dobrada além do limite nem esticada demais. F31 (28/11): o joelho entre 5 e 165 graus (o
     * ângulo entre a coxa e a canela; a lei dos cossenos dá a distância quadril-tornozelo de cada ponta) */
    float dmin = sqrtf(l1 * l1 + l2 * l2 - 2.0f * l1 * l2 * 0.9961947f), dmax = sqrtf(l1 * l1 + l2 * l2 + 2.0f * l1 * l2 * 0.9659258f);
    if (dmin < fabsf(l1 - l2) + 1e-4f) dmin = fabsf(l1 - l2) + 1e-4f;
    if (d < dmin) d = dmin;
    if (d > dmax) d = dmax;
    /* o plano da dobra: para onde o joelho aponta em relação à linha quadril-tornozelo de agora (a frente da perna),
     * tirado da direção do alvo. (Tirar o joelho de agora da linha até o alvo invertia a dobra quando o pé ia para a
     * frente e para cima, num degrau: o joelho de antes ficava atrás da linha nova. Achado pelo IKRAMPA, item 48f.) */
    float ha[3] = { a[0] - h[0], a[1] - h[1], a[2] - h[2] };
    Normal(ha);
    float polo[3], pa = Pontual(hk, ha);
    for (int e = 0; e < 3; e++) polo[e] = hk[e] - pa * ha[e];
    if (Tam(polo) < 1e-6f) polo[0] = 0, polo[1] = 0, polo[2] = 1; /* a perna reta: dobra para a frente (+Z) */
    float pd = Pontual(polo, dir);
    for (int e = 0; e < 3; e++) polo[e] -= pd * dir[e];
    if (Tam(polo) < 1e-6f) {
        float z[3] = { 0, 0, 1 };
        float pz = Pontual(z, dir);
        for (int e = 0; e < 3; e++) polo[e] = z[e] - pz * dir[e];
    }
    Normal(polo);
    /* a lei dos cossenos: o ângulo no quadril entre a coxa e a linha quadril-alvo */
    float ca = (l1 * l1 + d * d - l2 * l2) / (2.0f * l1 * d);
    if (ca > 1.0f) ca = 1.0f;
    if (ca < -1.0f) ca = -1.0f;
    float sa = sqrtf(1.0f - ca * ca);
    for (int e = 0; e < 3; e++) k_novo[e] = h[e] + l1 * (ca * dir[e] + sa * polo[e]);
    float de[3], para[3];
    for (int e = 0; e < 3; e++) {
        de[e] = hk[e];
        para[e] = k_novo[e] - h[e];
    }
    Normal(de);
    Normal(para);
    Ik_Rotacao(de, para, r1);
    /* a canela: do tornozelo depois da coxa girar para o alvo possível */
    float a1[3], t1[3];
    Mul3(r1, ka, a1); /* a canela gira junto com a coxa */
    for (int e = 0; e < 3; e++) t1[e] = h[e] + dir[e] * d - k_novo[e];
    Normal(a1);
    Normal(t1);
    Ik_Rotacao(a1, t1, r2);
}

void Ik_Girar(float *m, const float *r, const float *p)
{
    float n[12];
    for (int i = 0; i < 3; i++)
        for (int c = 0; c < 4; c++) n[i * 4 + c] = r[i * 3] * m[c] + r[i * 3 + 1] * m[4 + c] + r[i * 3 + 2] * m[8 + c];
    float rp[3];
    Mul3(r, p, rp);
    for (int i = 0; i < 3; i++) n[i * 4 + 3] += p[i] - rp[i];
    for (int k = 0; k < 12; k++) m[k] = n[k];
}

void Ik_Olhar(const float *dir, int alvo, float max_ang, float amortecimento, float *yaw, float *pitch, float *r)
{
    float qy = 0.0f, qp = 0.0f;
    if (alvo) {
        qy = atan2f(dir[0], dir[2]);
        qp = atan2f(dir[1], sqrtf(dir[0] * dir[0] + dir[2] * dir[2]));
        if (qy > max_ang) qy = max_ang;
        if (qy < -max_ang) qy = -max_ang;
        if (qp > max_ang) qp = max_ang;
        if (qp < -max_ang) qp = -max_ang;
    }
    *yaw += (qy - *yaw) * amortecimento;
    *pitch += (qp - *pitch) * amortecimento;
    /* R = Ry(yaw) * Rx(-pitch): para os lados em volta de Y, para cima em volta de X (o +Z sobe com o pitch) */
    float cy = cosf(*yaw), sy = sinf(*yaw), cp = cosf(*pitch), sp = sinf(*pitch);
    float ry[9] = { cy, 0, sy, 0, 1, 0, -sy, 0, cy };
    float rx[9] = { 1, 0, 0, 0, cp, sp, 0, -sp, cp };
    for (int i = 0; i < 3; i++)
        for (int j = 0; j < 3; j++) r[i * 3 + j] = ry[i * 3] * rx[j] + ry[i * 3 + 1] * rx[3 + j] + ry[i * 3 + 2] * rx[6 + j];
}

int Ik_Teste(char *msg, int max)
{
    int erros = 0;
    /* a perna: quadril em 1 m, joelho um pouco à frente, tornozelo no chão */
    const float h[3] = { 0, 1.0f, 0 }, k[3] = { 0, 0.5f, 0.05f }, a[3] = { 0, 0, 0 };
    float l1 = sqrtf(0.25f + 0.0025f), l2 = sqrtf(0.25f + 0.0025f);
    /* ao alcance: o pé sobe 20 cm e vai 10 cm para a frente */
    const float t[3] = { 0, 0.2f, 0.1f };
    float r1[9], r2[9], kn[3];
    Ik_DoisOssos(h, k, a, t, r1, r2, kn);
    /* o tornozelo novo: a canela girada pelas duas rotações, a partir do joelho novo */
    float ka[3] = { a[0] - k[0], a[1] - k[1], a[2] - k[2] }, k1[3], k2[3];
    float m1[9];
    for (int i = 0; i < 3; i++)
        for (int j = 0; j < 3; j++) m1[i * 3 + j] = r2[i * 3] * r1[j] + r2[i * 3 + 1] * r1[3 + j] + r2[i * 3 + 2] * r1[6 + j];
    Mul3(m1, ka, k1);
    float an[3] = { kn[0] + k1[0], kn[1] + k1[1], kn[2] + k1[2] };
    float err_a = sqrtf((an[0] - t[0]) * (an[0] - t[0]) + (an[1] - t[1]) * (an[1] - t[1]) + (an[2] - t[2]) * (an[2] - t[2]));
    float hk2[3] = { kn[0] - h[0], kn[1] - h[1], kn[2] - h[2] };
    float err_l = fabsf(Tam(hk2) - l1) + fabsf(Tam(k1) - l2);
    if (err_a > 0.001f || err_l > 0.0005f) erros++;
    /* longe: 3 m para baixo; a perna estica na direção dele até o joelho de 165 graus (F31), nunca reta */
    const float tl[3] = { 0, -2.0f, 0 };
    Ik_DoisOssos(h, k, a, tl, r1, r2, kn);
    for (int i = 0; i < 3; i++)
        for (int j = 0; j < 3; j++) m1[i * 3 + j] = r2[i * 3] * r1[j] + r2[i * 3 + 1] * r1[3 + j] + r2[i * 3 + 2] * r1[6 + j];
    Mul3(m1, ka, k2);
    float al[3] = { kn[0] + k2[0], kn[1] + k2[1], kn[2] + k2[2] };
    float dmax = sqrtf(l1 * l1 + l2 * l2 + 2.0f * l1 * l2 * 0.9659258f);
    float esticada = fabsf((h[1] - al[1]) - dmax) + fabsf(al[0]) + fabsf(al[2]);
    if (esticada > 0.002f) erros++;
    /* F31: perto demais (o tornozelo no quadril): o joelho para em 5 graus, a coxa e a canela sem se cruzar */
    const float tp[3] = { 0, 0.97f, 0.02f };
    Ik_DoisOssos(h, k, a, tp, r1, r2, kn);
    for (int i = 0; i < 3; i++)
        for (int j = 0; j < 3; j++) m1[i * 3 + j] = r2[i * 3] * r1[j] + r2[i * 3 + 1] * r1[3 + j] + r2[i * 3 + 2] * r1[6 + j];
    Mul3(m1, ka, k2);
    float coxa[3] = { h[0] - kn[0], h[1] - kn[1], h[2] - kn[2] };
    float cj = Pontual(coxa, k2) / (Tam(coxa) * Tam(k2)); /* o cosseno do ângulo no joelho */
    if (cj > 0.9961947f + 1e-3f) erros++;
    /* a rotação de (1,0,0) para (0,0,1) */
    const float ex[3] = { 1, 0, 0 }, ez[3] = { 0, 0, 1 };
    float rr[9], o[3];
    Ik_Rotacao(ex, ez, rr);
    Mul3(rr, ex, o);
    if (fabsf(o[0]) > 1e-5f || fabsf(o[2] - 1.0f) > 1e-5f) erros++;
    /* o "olhar para": o alvo a 90 graus para o lado, limite de 60, 20% por quadro */
    float yaw = 0.0f, pitch = 0.0f;
    const float lado[3] = { 1, 0, 0 };
    Ik_Olhar(lado, 1, 1.0471976f, 0.2f, &yaw, &pitch, rr);
    float yaw1 = yaw;
    for (int q = 0; q < 60; q++) Ik_Olhar(lado, 1, 1.0471976f, 0.2f, &yaw, &pitch, rr);
    float yaw60 = yaw;
    for (int q = 0; q < 60; q++) Ik_Olhar(lado, 0, 1.0471976f, 0.2f, &yaw, &pitch, rr);
    if (fabsf(yaw1 - 0.2094395f) > 1e-4f || fabsf(yaw60 - 1.0471976f) > 1e-3f || fabsf(yaw) > 1e-3f) erros++;
    snprintf(msg, (size_t)max, "2 ossos: o tornozelo a %.4f m do alvo, os ossos a %.5f m do comprimento; longe: a %.4f do joelho de 165 graus; perto: o joelho a %.1f graus; olhar: %.1f graus no 1o quadro, %.1f no limite, volta a %.2f",
             (double)err_a, (double)err_l, (double)esticada, (double)(acosf(cj) * 57.29578f), (double)(yaw1 * 57.29578f), (double)(yaw60 * 57.29578f), (double)(yaw * 57.29578f));
    return erros == 0;
}
