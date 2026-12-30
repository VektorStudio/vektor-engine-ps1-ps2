#include "ragdoll.h"

#include <math.h>
#include <stdio.h>
#include <string.h>

#define RAGDOLL_G 9.8f
#define RAGDOLL_AMORTECER 0.99f /* a velocidade que fica de um passo para o outro (o ar) */
#define RAGDOLL_ATRITO 0.4f     /* quanto da velocidade de lado some num ponto no chão */
#define RAGDOLL_QUIQUE 0.1f

static const unsigned char s_par[RAGDOLL_HASTES][2] = {
    { RAGDOLL_CABECA, RAGDOLL_PEITO }, { RAGDOLL_PEITO, RAGDOLL_MAO_E }, { RAGDOLL_PEITO, RAGDOLL_MAO_D },
    { RAGDOLL_PEITO, RAGDOLL_PE_E },   { RAGDOLL_PEITO, RAGDOLL_PE_D },  { RAGDOLL_PE_E, RAGDOLL_PE_D },
    { RAGDOLL_MAO_E, RAGDOLL_MAO_D },  { RAGDOLL_CABECA, RAGDOLL_PE_E }, { RAGDOLL_CABECA, RAGDOLL_PE_D },
};

static float Dist(const float *a, const float *b)
{
    float d0 = b[0] - a[0], d1 = b[1] - a[1], d2 = b[2] - a[2];
    return sqrtf(d0 * d0 + d1 * d1 + d2 * d2);
}

void Ragdoll_Iniciar(Ragdoll *r, const float pontos[RAGDOLL_PONTOS][3], const float v[3], float chao)
{
    memset(r, 0, sizeof *r);
    r->chao = chao;
    for (int i = 0; i < RAGDOLL_PONTOS; i++)
        for (int e = 0; e < 3; e++) {
            r->p[i][e] = pontos[i][e];
            r->ant[i][e] = pontos[i][e] - v[e] / 60.0f; /* a velocidade inicial num passo de 1/60 s */
        }
    for (int h = 0; h < RAGDOLL_HASTES; h++) {
        r->haste[h][0] = Dist(r->p[s_par[h][0]], r->p[s_par[h][1]]);
        r->haste[h][1] = 0.5f;
        r->haste[h][3] = 1e-8f;
    }
}

/* a haste em C: as duas pontas andam a metade do erro, na linha entre elas */
static void HasteC(float *a, float *b, const float *h)
{
    float d[3] = { b[0] - a[0], b[1] - a[1], b[2] - a[2] };
    float dd = d[0] * d[0] + d[1] * d[1] + d[2] * d[2];
    if (dd < h[3]) dd = h[3];
    float k = (1.0f - h[0] / sqrtf(dd)) * h[1];
    for (int e = 0; e < 3; e++) {
        a[e] += d[e] * k;
        b[e] -= d[e] * k;
    }
}

#if defined(_EE) && defined(__mips__) /* (o host_c define o _EE pelos cabeçalhos do ps2sdk, mas é o gcc do PC) */
#define RAGDOLL_VU0 1
/* a mesma haste pela VU0 em modo macro: vf1 = a, vf2 = b, vf5 = (comprimento, 0,5, -, piso); 1/d pelo VRSQRT */
static void HasteVu0(float *a, float *b, const float *h)
{
    __asm__ __volatile__(
        "lqc2 $vf1, 0x00(%0)\n"
        "lqc2 $vf2, 0x00(%1)\n"
        "lqc2 $vf5, 0x00(%2)\n"
        "vsub.xyz $vf3, $vf2, $vf1\n"        /* d = b - a */
        "vmul.xyz $vf4, $vf3, $vf3\n"
        "vaddy.x $vf4, $vf4, $vf4y\n"
        "vaddz.x $vf4, $vf4, $vf4z\n"        /* d² */
        "vmaxw.x $vf4, $vf4, $vf5w\n"        /* o piso */
        "vrsqrt $Q, $vf0w, $vf4x\n"          /* Q = 1 / d */
        "vwaitq\n"
        "vmulq.x $vf6, $vf5, $Q\n"           /* comprimento / d */
        "vsubx.w $vf7, $vf0, $vf6x\n"        /* 1 - comprimento / d */
        "vmulw.xyz $vf8, $vf3, $vf7w\n"
        "vmuly.xyz $vf8, $vf8, $vf5y\n"      /* x 0,5 */
        "vadd.xyz $vf1, $vf1, $vf8\n"
        "vsub.xyz $vf2, $vf2, $vf8\n"
        "sqc2 $vf1, 0x00(%0)\n"
        "sqc2 $vf2, 0x00(%1)\n"
        :
        : "r"(a), "r"(b), "r"(h)
        : "memory");
}
#endif

void Ragdoll_Passo(Ragdoll *r, float dt, int vu0)
{
    float g = -RAGDOLL_G * dt * dt, mexeu = 0.0f;
    for (int i = 0; i < RAGDOLL_PONTOS; i++)
        for (int e = 0; e < 3; e++) {
            float p = r->p[i][e], v = (p - r->ant[i][e]) * RAGDOLL_AMORTECER;
            r->ant[i][e] = p;
            r->p[i][e] = p + v + (e == 1 ? g : 0.0f);
        }
    int toca = 0;
    float vy[RAGDOLL_PONTOS] = { 0 };
    for (int volta = 0; volta < RAGDOLL_VOLTAS; volta++) {
        for (int h = 0; h < RAGDOLL_HASTES; h++) {
            float *a = r->p[s_par[h][0]], *b = r->p[s_par[h][1]];
#ifdef RAGDOLL_VU0
            if (vu0) {
                HasteVu0(a, b, r->haste[h]);
                continue;
            }
#else
            (void)vu0;
#endif
            HasteC(a, b, r->haste[h]);
        }
        for (int i = 0; i < RAGDOLL_PONTOS; i++) /* o chão em cada volta: as hastes e o chão chegam juntos a um acordo */
            if (r->p[i][1] < r->chao) {
                if (!(toca & (1 << i))) vy[i] = r->p[i][1] - r->ant[i][1];
                toca |= 1 << i;
                r->p[i][1] = r->chao;
            }
    }
    for (int i = 0; i < RAGDOLL_PONTOS; i++) {
        float *p = r->p[i], *q = r->ant[i];
        if (toca & (1 << i)) {
            /* a velocidade para cima: -vy * quique; a queda de um passo só (a gravidade de quem já está deitado) não quica */
            q[1] = vy[i] < 2.0f * g ? r->chao + vy[i] * RAGDOLL_QUIQUE : r->chao;
            q[0] += (p[0] - q[0]) * RAGDOLL_ATRITO;
            q[2] += (p[2] - q[2]) * RAGDOLL_ATRITO;
        }
        float m = fabsf(p[0] - q[0]) + fabsf(p[1] - q[1]) + fabsf(p[2] - q[2]);
        if (m > mexeu) mexeu = m;
    }
    r->parado = mexeu < 1e-4f ? r->parado + 1 : 0;
}

float Ragdoll_Desvio(const Ragdoll *r)
{
    float pior = 0.0f;
    for (int h = 0; h < RAGDOLL_HASTES; h++) {
        float d = fabsf(Dist(r->p[s_par[h][0]], r->p[s_par[h][1]]) - r->haste[h][0]) / r->haste[h][0];
        if (d > pior) pior = d;
    }
    return pior;
}

static void Unitario(float *v)
{
    float n = sqrtf(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
    if (n < 1e-9f) {
        v[0] = 0.0f;
        v[1] = 1.0f;
        v[2] = 0.0f;
        return;
    }
    for (int e = 0; e < 3; e++) v[e] /= n;
}

void Ragdoll_Osso(const Ragdoll *r, int a, int b, const float bind_a[3], const float bind_b[3], float m[12])
{
    float u[3] = { bind_b[0] - bind_a[0], bind_b[1] - bind_a[1], bind_b[2] - bind_a[2] };
    float v[3] = { r->p[b][0] - r->p[a][0], r->p[b][1] - r->p[a][1], r->p[b][2] - r->p[a][2] };
    Unitario(u);
    Unitario(v);
    float c = u[0] * v[0] + u[1] * v[1] + u[2] * v[2];
    float k[3] = { u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0] };
    float R[3][3]; /* R[linha][coluna] */
    if (c < -0.9999f) {
        /* meia volta: em torno de um eixo qualquer perpendicular a u (R = 2ww' - I) */
        float w[3] = { -u[1], u[0], 0.0f };
        if (fabsf(u[2]) > 0.9f) {
            w[0] = 0.0f;
            w[1] = -u[2];
            w[2] = u[1];
        }
        Unitario(w);
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++) R[i][j] = 2.0f * w[i] * w[j] - (i == j ? 1.0f : 0.0f);
    } else {
        /* a rotação mais curta: R = I + [k]x + [k]x² / (1 + c) */
        float K[3][3] = { { 0.0f, -k[2], k[1] }, { k[2], 0.0f, -k[0] }, { -k[1], k[0], 0.0f } };
        float f = 1.0f / (1.0f + c);
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++) {
                float k2 = K[i][0] * K[0][j] + K[i][1] * K[1][j] + K[i][2] * K[2][j];
                R[i][j] = (i == j ? 1.0f : 0.0f) + K[i][j] + k2 * f;
            }
    }
    for (int i = 0; i < 3; i++) {
        m[i * 4 + 0] = R[i][0];
        m[i * 4 + 1] = R[i][1];
        m[i * 4 + 2] = R[i][2];
        m[i * 4 + 3] = r->p[a][i] - (R[i][0] * bind_a[0] + R[i][1] * bind_a[1] + R[i][2] * bind_a[2]);
    }
}

/* o nome sem o prefixo ("mixamorig:"), em minúsculas e só com as letras: "Left_Hand" e "mixamorig:LeftHand" = "lefthand" */
static void Simples(const char *s, char *out, int max)
{
    const char *c = s;
    for (const char *t = s; *t; t++)
        if (*t == ':') c = t + 1;
    int n = 0;
    for (; *c && n < max - 1; c++) {
        char ch = *c;
        if (ch >= 'A' && ch <= 'Z') ch = (char)(ch - 'A' + 'a');
        if (ch >= 'a' && ch <= 'z') out[n++] = ch;
    }
    out[n] = 0;
}

static int AcharMao(const char *const *nomes, int ossos, const char *const *aceitos)
{
    if (!nomes) return -1;
    char s[48];
    for (int b = 0; b < ossos; b++) {
        if (!nomes[b]) continue;
        Simples(nomes[b], s, (int)sizeof s);
        for (int k = 0; aceitos[k]; k++)
            if (strcmp(s, aceitos[k]) == 0) return b;
    }
    return -1;
}

/* b é o osso a ou desce dele? */
static int Desce(const int *pai, int b, int a)
{
    for (int k = 0; b >= 0 && k < RAGDOLL_MAX_OSSOS; k++, b = pai[b])
        if (b == a) return 1;
    return 0;
}

int Ragdoll_Mapa(RagdollMapa *m, const int *pai, const float *junta, int ossos, const char *const *nomes, const int pernas[6], int cabeca)
{
    static const char *const esq[] = { "lefthand", "maoe", "maoesquerda", 0 }, *const dir[] = { "righthand", "maod", "maodireita", 0 };
    memset(m, 0, sizeof *m);
    if (ossos <= 0 || ossos > RAGDOLL_MAX_OSSOS || cabeca < 0 || pernas[0] < 0 || pernas[3] < 0) return 0;
    int pescoco = pai[cabeca], peito = pescoco >= 0 && pai[pescoco] >= 0 ? pai[pescoco] : pescoco;
    m->osso[RAGDOLL_CABECA] = cabeca;
    m->osso[RAGDOLL_PEITO] = peito;
    m->osso[RAGDOLL_MAO_E] = AcharMao(nomes, ossos, esq);
    m->osso[RAGDOLL_MAO_D] = AcharMao(nomes, ossos, dir);
    m->osso[RAGDOLL_PE_E] = pernas[2];
    m->osso[RAGDOLL_PE_D] = pernas[5];
    for (int k = 0; k < RAGDOLL_PONTOS; k++) {
        if (m->osso[k] < 0 || m->osso[k] >= ossos) return 0;
        for (int e = 0; e < 3; e++) m->bind[k][e] = junta[m->osso[k] * 3 + e];
    }
    m->ossos = ossos;
    for (int b = 0; b < ossos; b++) {
        int p = RAGDOLL_CABECA;
        if (Desce(pai, b, pernas[0])) p = RAGDOLL_PE_E;
        else if (Desce(pai, b, pernas[3])) p = RAGDOLL_PE_D;
        else
            for (int lado = RAGDOLL_MAO_E; lado <= RAGDOLL_MAO_D; lado++) {
                int mao = m->osso[lado];
                /* o braço: da mão (e os dedos dela) até logo abaixo do peito */
                if (Desce(pai, b, mao) || (b != peito && Desce(pai, mao, b) && Desce(pai, b, peito))) p = lado;
            }
        m->ponta[b] = (unsigned char)p;
    }
    return 1;
}

void Ragdoll_PontosDaPose(const RagdollMapa *m, const float (*ossos)[12], float pontos[RAGDOLL_PONTOS][3])
{
    for (int k = 0; k < RAGDOLL_PONTOS; k++) {
        const float *M = ossos[m->osso[k]], *v = m->bind[k];
        for (int i = 0; i < 3; i++) pontos[k][i] = M[i * 4] * v[0] + M[i * 4 + 1] * v[1] + M[i * 4 + 2] * v[2] + M[i * 4 + 3];
    }
}

void Ragdoll_Ossos(const Ragdoll *r, const RagdollMapa *m, float (*ossos)[12])
{
    float seg[RAGDOLL_PONTOS][12]; /* uma matriz por haste do peito (a do peito fica sem uso) */
    for (int k = 0; k < RAGDOLL_PONTOS; k++)
        if (k != RAGDOLL_PEITO) Ragdoll_Osso(r, RAGDOLL_PEITO, k, m->bind[RAGDOLL_PEITO], m->bind[k], seg[k]);
    for (int b = 0; b < m->ossos; b++) memcpy(ossos[b], seg[m->ponta[b]], sizeof seg[0]);
}

/* a pose de pé, inclinada para a frente (30 graus em torno do z), com os pés a 2 m do chão */
static void Pose(float pts[RAGDOLL_PONTOS][3])
{
    static const float em_pe[RAGDOLL_PONTOS][3] = {
        { 0.0f, 1.65f, 0.0f }, { 0.0f, 1.35f, 0.0f }, { -0.45f, 1.0f, 0.05f }, { 0.45f, 1.0f, 0.05f }, { -0.15f, 0.0f, 0.0f }, { 0.15f, 0.0f, 0.0f },
    };
    float c = cosf(0.5236f), s = sinf(0.5236f);
    for (int i = 0; i < RAGDOLL_PONTOS; i++) {
        float x = em_pe[i][0], y = em_pe[i][1];
        pts[i][0] = x * c - y * s;
        pts[i][1] = x * s + y * c + 2.0f;
        pts[i][2] = em_pe[i][2];
    }
}

int Ragdoll_Teste(char *msg, int max)
{
    float pts[RAGDOLL_PONTOS][3];
    Pose(pts);
    const float v[3] = { 1.0f, 0.0f, 0.5f };
    Ragdoll r;
    Ragdoll_Iniciar(&r, pts, v, 0.0f);
    float pior = 0.0f, mais_baixo = 99.0f;
    int passos = 0;
    for (; passos < 600 && r.parado < 30; passos++) {
        Ragdoll_Passo(&r, 1.0f / 60.0f, 1);
        float d = Ragdoll_Desvio(&r);
        if (d > pior) pior = d;
        for (int i = 0; i < RAGDOLL_PONTOS; i++)
            if (r.p[i][1] < mais_baixo) mais_baixo = r.p[i][1];
    }
    float peito = r.p[RAGDOLL_PEITO][1], cabeca = r.p[RAGDOLL_CABECA][1];
    int erros = 0;
    erros += !(pior < 0.03f);           /* as hastes não esticam (3 %) */
    erros += mais_baixo < -0.0001f;     /* ninguém atravessa o chão */
    erros += r.parado < 30;             /* o corpo parou */
    erros += !(peito < 0.5f) || !(cabeca < 0.5f); /* caiu deitado (de pé o peito fica a 1,35 m) */
    /* o osso do peito à cabeça segue os pontos: a cabeça de bind vai para a cabeça de agora */
    float m[12];
    Ragdoll_Osso(&r, RAGDOLL_PEITO, RAGDOLL_CABECA, pts[RAGDOLL_PEITO], pts[RAGDOLL_CABECA], m);
    const float *bb = pts[RAGDOLL_CABECA];
    float cab[3];
    for (int i = 0; i < 3; i++) cab[i] = m[i * 4] * bb[0] + m[i * 4 + 1] * bb[1] + m[i * 4 + 2] * bb[2] + m[i * 4 + 3];
    float erro_osso = Dist(cab, r.p[RAGDOLL_CABECA]);
    float det = m[0] * (m[5] * m[10] - m[6] * m[9]) - m[1] * (m[4] * m[10] - m[6] * m[8]) + m[2] * (m[4] * m[9] - m[5] * m[8]);
    erros += !(erro_osso < 0.03f) || fabsf(det - 1.0f) > 0.001f;
    /* o mapa num esqueleto de 14 ossos: 0 quadril, 1 coluna, 2 peito, 3 pescoço, 4 cabeça, 5 braço E, 6 mão E, 7 dedo E,
     * 8 braço D, 9 mão D, 10 coxa E, 11 pé E, 12 coxa D, 13 pé D */
    static const int pai[14] = { -1, 0, 1, 2, 3, 2, 5, 6, 2, 8, 0, 10, 0, 12 };
    static const char *const nomes[14] = { "Hips", "Spine", "Spine2", "Neck", "Head", "mixamorig:LeftArm", "mixamorig:LeftHand", "LeftHandIndex1",
                                           "RightArm", "Right_Hand", "LeftUpLeg", "LeftFoot", "RightUpLeg", "RightFoot" };
    float junta[14 * 3];
    for (int b = 0; b < 14; b++) junta[b * 3] = junta[b * 3 + 1] = junta[b * 3 + 2] = 0.0f;
    const int idx[6] = { 4, 2, 6, 9, 11, 13 }; /* cada ponto da pose no seu osso */
    for (int k = 0; k < RAGDOLL_PONTOS; k++)
        for (int e = 0; e < 3; e++) junta[idx[k] * 3 + e] = pts[k][e];
    const int pernas[6] = { 10, 11, 11, 12, 13, 13 };
    RagdollMapa mapa;
    int achou = Ragdoll_Mapa(&mapa, pai, junta, 14, nomes, pernas, 4);
    static const unsigned char ponta_esperada[14] = { RAGDOLL_CABECA, RAGDOLL_CABECA, RAGDOLL_CABECA, RAGDOLL_CABECA, RAGDOLL_CABECA, RAGDOLL_MAO_E,
                                                      RAGDOLL_MAO_E, RAGDOLL_MAO_E, RAGDOLL_MAO_D, RAGDOLL_MAO_D, RAGDOLL_PE_E, RAGDOLL_PE_E,
                                                      RAGDOLL_PE_D, RAGDOLL_PE_D };
    int mapa_erros = !achou;
    for (int b = 0; achou && b < 14; b++) mapa_erros += mapa.ponta[b] != ponta_esperada[b];
    /* na pose de bind as matrizes são a identidade; depois da queda, cada ponto de bind vai para o ponto de agora */
    float ossos[14][12], ident = 0.0f, longe = 0.0f;
    Ragdoll r0;
    Ragdoll_Iniciar(&r0, pts, v, 0.0f);
    Ragdoll_Ossos(&r0, &mapa, ossos);
    for (int b = 0; b < 14; b++)
        for (int i = 0; i < 12; i++) {
            float d = fabsf(ossos[b][i] - ((i % 5) == 0 ? 1.0f : 0.0f));
            if (d > ident) ident = d;
        }
    Ragdoll_Ossos(&r, &mapa, ossos);
    float de_volta[RAGDOLL_PONTOS][3];
    Ragdoll_PontosDaPose(&mapa, (const float(*)[12])ossos, de_volta);
    for (int k = 0; k < RAGDOLL_PONTOS; k++) {
        float d = Dist(de_volta[k], r.p[k]);
        if (d > longe) longe = d;
    }
    erros += mapa_erros || !(ident < 1e-4f) || !(longe < 0.05f);
    /* a VU0 e a conta em C dão o mesmo corpo (no PC as duas são em C) */
    Ragdoll a, b;
    Ragdoll_Iniciar(&a, pts, v, 0.0f);
    Ragdoll_Iniciar(&b, pts, v, 0.0f);
    float dif = 0.0f;
    for (int k = 0; k < 120; k++) {
        Ragdoll_Passo(&a, 1.0f / 60.0f, 1);
        Ragdoll_Passo(&b, 1.0f / 60.0f, 0);
    }
    for (int i = 0; i < RAGDOLL_PONTOS; i++) {
        float d = Dist(a.p[i], b.p[i]);
        if (d > dif) dif = d;
    }
    erros += !(dif < 0.01f);
    snprintf(msg, (size_t)max, "parou em %d passos (%d quietos); hastes no pior %.2f%% (3%%), o mais baixo y = %.4f, peito %.2f e cabeca %.2f m (deitado); o osso leva a cabeca a %.4f m (det %.4f); mapa %d erro(s), bind %.5f, pontos pelos ossos a %.4f m; VU0 x C: %.5f m",
             passos, r.parado, (double)(pior * 100.0f), (double)mais_baixo, (double)peito, (double)cabeca, (double)erro_osso, (double)det, mapa_erros, (double)ident,
             (double)longe, (double)dif);
    return erros == 0;
}
