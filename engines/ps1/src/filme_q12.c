/* O quatérnio em Q12 do Filme 3D (DT-229): ver filme_q12.h. */
#include "filme_q12.h"
#include <stdio.h>
#include <stddef.h>

#define Q12_UM 4096

int32_t FilmeQ12_Raiz(int32_t val)
{
    if (val <= 0) return 0;
    /* P03 (13/11/2026): v vai até 2^43 e o bit tem de começar na maior potência de 4 que cabe nele (o 1 << 30 de antes
     * errava a partir de val = 2^20). Fica em 64 bits só com soma, comparação e deslocamento: nada de __muldi3/__divdi3 */
    int64_t v = (int64_t)val << 12;
    int64_t raiz = 0, bit = (int64_t)1 << 42;
    while (bit > v) bit >>= 2;
    while (bit != 0) {
        if (v >= raiz + bit) {
            v -= raiz + bit;
            raiz = (raiz >> 1) + bit;
        } else {
            raiz >>= 1;
        }
        bit >>= 2;
    }
    return (int32_t)raiz;
}

static uint32_t Modulo(int32_t c) { return c < 0 ? 0u - (uint32_t)c : (uint32_t)c; }

FilmeQ12 FilmeQ12_Normalizar(FilmeQ12 q)
{
    /* P03 (13/11/2026): tudo em 32 bits. Com cada componente até 32767, cada quadrado fica abaixo de 2^30 e a soma dos
     * quatro cabe em 32 bits sem sinal; a escala do quatérnio não muda a direção, então o grande desce pela metade */
    while (Modulo(q.w) > 32767u || Modulo(q.x) > 32767u || Modulo(q.y) > 32767u || Modulo(q.z) > 32767u) {
        q.w >>= 1;
        q.x >>= 1;
        q.y >>= 1;
        q.z >>= 1;
    }
    uint32_t soma = (uint32_t)(q.w * q.w) + (uint32_t)(q.x * q.x) + (uint32_t)(q.y * q.y) + (uint32_t)(q.z * q.z);
    int32_t mag = FilmeQ12_Raiz((int32_t)(soma >> 12));
    FilmeQ12 r = { Q12_UM, 0, 0, 0 };
    if (mag <= 0) return r;
    /* uma divisão só: inv = 2^24/mag (mag >= 64 aqui, inv <= 2^18); |c| fica perto de mag (no pior caso, 1,5 mag), então
     * c * inv fica perto de 2^24 e cabe em 32 bits */
    int32_t inv = (Q12_UM << 12) / mag;
    r.w = (q.w * inv) >> 12;
    r.x = (q.x * inv) >> 12;
    r.y = (q.y * inv) >> 12;
    r.z = (q.z * inv) >> 12;
    return r;
}

static FilmeQ12 Mistura(FilmeQ12 a, FilmeQ12 b, int32_t t4096, int caminho_curto)
{
    int64_t dot = (int64_t)a.w * b.w + (int64_t)a.x * b.x + (int64_t)a.y * b.y + (int64_t)a.z * b.z;
    int64_t s = caminho_curto && dot < 0 ? -1 : 1;
    int32_t t = t4096 < 0 ? 0 : (t4096 > Q12_UM ? Q12_UM : t4096), u = Q12_UM - t;
    FilmeQ12 q;
    q.w = (int32_t)(((int64_t)a.w * u + s * b.w * t) >> 12);
    q.x = (int32_t)(((int64_t)a.x * u + s * b.x * t) >> 12);
    q.y = (int32_t)(((int64_t)a.y * u + s * b.y * t) >> 12);
    q.z = (int32_t)(((int64_t)a.z * u + s * b.z * t) >> 12);
    return FilmeQ12_Normalizar(q);
}

FilmeQ12 FilmeQ12_Nlerp(FilmeQ12 a, FilmeQ12 b, int32_t t4096) { return Mistura(a, b, t4096, 1); }

/* P03 (13/11/2026): o Slerp da diretiva QUATERNION_SLERP_Q12, em inteiros de 32 bits. Os quatérnios chegam unitários
 * (|c| <= 4096): o produto escalar cabe em 2^26 e cada soma ponderada em 2^25. */
FilmeQ12 FilmeQ12_Slerp(FilmeQ12 a, FilmeQ12 b, int32_t t4096)
{
    int32_t dot = (a.w * b.w + a.x * b.x + a.y * b.y + a.z * b.z) >> 12;
    if (dot < 0) { /* o caminho curto: -b é a mesma rotação */
        b.w = -b.w;
        b.x = -b.x;
        b.y = -b.y;
        b.z = -b.z;
        dot = -dot;
    }
    int32_t t = t4096 < 0 ? 0 : (t4096 > Q12_UM ? Q12_UM : t4096);
    if (t == 0) return a;
    if (t == Q12_UM) return b;
    /* acima de 0,95 (3891) o ângulo é pequeno e o Nlerp fica a menos de 0,1 grau do Slerp */
    if (dot > 3891) return FilmeQ12_Nlerp(a, b, t);
    /* ω = acos(dot) pela busca binária no icos do SDK (4096 = 360 graus): o menor ângulo de 0 a 90 graus com icos <= dot */
    int32_t lo = 0, hi = 1024;
    while (lo < hi) {
        int32_t meio = (lo + hi) >> 1;
        if (icos(meio) > dot) lo = meio + 1;
        else hi = meio;
    }
    int32_t om = lo;
    /* uma divisão só: com dot <= 3891, ω >= 18 graus e sin ω >= ~1278, então não há divisão por quase zero e inv <= 13128;
     * isin * inv fica abaixo de 2^26 */
    int32_t inv = (1 << 24) / isin(om);
    int32_t wa = (isin(((Q12_UM - t) * om) >> 12) * inv) >> 12;
    int32_t wb = (isin((t * om) >> 12) * inv) >> 12;
    FilmeQ12 q;
    q.w = (a.w * wa + b.w * wb) >> 12;
    q.x = (a.x * wa + b.x * wb) >> 12;
    q.y = (a.y * wa + b.y * wb) >> 12;
    q.z = (a.z * wa + b.z * wb) >> 12;
    return FilmeQ12_Normalizar(q);
}

void FilmeQ12_Matriz(FilmeQ12 q, MATRIX *m)
{
    int64_t xx = ((int64_t)q.x * q.x) >> 12, yy = ((int64_t)q.y * q.y) >> 12, zz = ((int64_t)q.z * q.z) >> 12;
    int64_t xy = ((int64_t)q.x * q.y) >> 12, xz = ((int64_t)q.x * q.z) >> 12, yz = ((int64_t)q.y * q.z) >> 12;
    int64_t wx = ((int64_t)q.w * q.x) >> 12, wy = ((int64_t)q.w * q.y) >> 12, wz = ((int64_t)q.w * q.z) >> 12;
    m->m[0][0] = (int16_t)(Q12_UM - 2 * (yy + zz));
    m->m[0][1] = (int16_t)(2 * (xy - wz));
    m->m[0][2] = (int16_t)(2 * (xz + wy));
    m->m[1][0] = (int16_t)(2 * (xy + wz));
    m->m[1][1] = (int16_t)(Q12_UM - 2 * (xx + zz));
    m->m[1][2] = (int16_t)(2 * (yz - wx));
    m->m[2][0] = (int16_t)(2 * (xz - wy));
    m->m[2][1] = (int16_t)(2 * (yz + wx));
    m->m[2][2] = (int16_t)(Q12_UM - 2 * (xx + yy));
    m->t[0] = m->t[1] = m->t[2] = 0;
}

/* a tabela do Studio (Ps1QuatQ12.Nlerp): a, b, t e o resultado */
typedef struct {
    FilmeQ12 a, b;
    int32_t t;
    FilmeQ12 r;
} CasoQ12;

static const CasoQ12 s_casos[5] = {
    { { 4096, 0, 0, 0 }, { 2896, 0, 2896, 0 }, 2048, { 3784, 0, 1567, 0 } },
    { { 3784, 1567, 0, 0 }, { -2896, 0, -2896, 0 }, 1024, { 3820, 1260, 776, 0 } },
    { { 2048, 2048, 2048, 2048 }, { 2048, -2048, 2048, -2048 }, 0, { 2048, 2048, 2048, 2048 } },
    { { 2048, 2048, 2048, 2048 }, { 2048, -2048, 2048, -2048 }, 4096, { 2048, -2048, 2048, -2048 } },
    { { 357, 0, 0, 4080 }, { 357, 0, 0, -4080 }, 3000, { -167, 0, 0, 4093 } },
};
/* a matriz do 1º resultado, do ToGteMatrix3x3 do Studio */
static const int16_t s_mat[9] = { 2898, 0, 2894, 0, 4096, 0, -2894, 0, 2898 };

/* P03: a raiz contra o isqrt(val * 4096) de referência, em toda a faixa do int32 positivo */
static const int32_t s_raiz[6][2] = {
    { 0, 0 }, { 1, 64 }, { 4096, 4096 }, { 1 << 20, 65536 }, { 1 << 24, 262144 }, { 2147483647, 2965820 },
};
/* P03: o Slerp do Studio (Ps1QuatQ12.Slerp), uma linha por caso: a (w x y z), b (w x y z), t, o resultado (w x y z).
 * Os pares: 10 graus (cai no Nlerp), 90 graus, 179 graus, 90 graus com o produto negativo (o caminho curto), o produto
 * em 3900 (Nlerp) e em 3891 (o último pelo Slerp) */
static const int32_t s_slerp[18][13] = {
    { 4096, 0, 0, 0, 4081, 0, 357, 0, 0, 4096, 0, 0, 0 },
    { 4096, 0, 0, 0, 4081, 0, 357, 0, 2048, 4092, 0, 178, 0 },
    { 4096, 0, 0, 0, 4081, 0, 357, 0, 4096, 4081, 0, 357, 0 },
    { 4096, 0, 0, 0, 2896, 0, 2896, 0, 0, 4096, 0, 0, 0 },
    { 4096, 0, 0, 0, 2896, 0, 2896, 0, 2048, 3785, 0, 1567, 0 },
    { 4096, 0, 0, 0, 2896, 0, 2896, 0, 4096, 2896, 0, 2896, 0 },
    { 4096, 0, 0, 0, 36, 0, 4096, 0, 0, 4096, 0, 0, 0 },
    { 4096, 0, 0, 0, 36, 0, 4096, 0, 2048, 2909, 0, 2884, 0 },
    { 4096, 0, 0, 0, 36, 0, 4096, 0, 4096, 36, 0, 4096, 0 },
    { 4096, 0, 0, 0, -2896, 0, -2896, 0, 0, 4096, 0, 0, 0 },
    { 4096, 0, 0, 0, -2896, 0, -2896, 0, 2048, 3785, 0, 1567, 0 },
    { 4096, 0, 0, 0, -2896, 0, -2896, 0, 4096, 2896, 0, 2896, 0 },
    { 4096, 0, 0, 0, 3900, 0, 1252, 0, 0, 4096, 0, 0, 0 },
    { 4096, 0, 0, 0, 3900, 0, 1252, 0, 2048, 4046, 0, 633, 0 },
    { 4096, 0, 0, 0, 3900, 0, 1252, 0, 4096, 3900, 0, 1252, 0 },
    { 4096, 0, 0, 0, 3891, 0, 1279, 0, 0, 4096, 0, 0, 0 },
    { 4096, 0, 0, 0, 3891, 0, 1279, 0, 2048, 4045, 0, 647, 0 },
    { 4096, 0, 0, 0, 3891, 0, 1279, 0, 4096, 3891, 0, 1279, 0 },
};

static FilmeQ12 Q(const int32_t *v) { FilmeQ12 q = { v[0], v[1], v[2], v[3] }; return q; }
static int Igual(FilmeQ12 a, FilmeQ12 b) { return a.w == b.w && a.x == b.x && a.y == b.y && a.z == b.z; }

int FilmeQ12_Teste(char *msg, int max)
{
    int certos = 0;
    for (int i = 0; i < 5; i++) {
        FilmeQ12 r = FilmeQ12_Nlerp(s_casos[i].a, s_casos[i].b, s_casos[i].t);
        if (r.w == s_casos[i].r.w && r.x == s_casos[i].r.x && r.y == s_casos[i].r.y && r.z == s_casos[i].r.z) certos++;
    }
    MATRIX m;
    FilmeQ12_Matriz(FilmeQ12_Nlerp(s_casos[0].a, s_casos[0].b, s_casos[0].t), &m);
    int mat = 1;
    for (int i = 0; i < 9; i++) mat &= m.m[i / 3][i % 3] == s_mat[i];
    /* a versão errada (sem o caminho curto) nos casos com o produto negativo: tem de dar outro resultado */
    FilmeQ12 e1 = Mistura(s_casos[1].a, s_casos[1].b, s_casos[1].t, 0), e4 = Mistura(s_casos[4].a, s_casos[4].b, s_casos[4].t, 0);
    int errada_difere = (e1.w != s_casos[1].r.w || e1.y != s_casos[1].r.y) && (e4.w != s_casos[4].r.w || e4.z != s_casos[4].r.z);
    int raiz = 0;
    for (int i = 0; i < 6; i++) raiz += FilmeQ12_Raiz(s_raiz[i][0]) == s_raiz[i][1];
    /* P03: o Slerp igual ao Studio; a 90 e a 179 graus ele tem de dar outro resultado que o Nlerp (prova que o caminho
     * do arco foi o usado) */
    int sl = 0;
    for (int i = 0; i < 18; i++) sl += Igual(FilmeQ12_Slerp(Q(s_slerp[i]), Q(s_slerp[i] + 4), s_slerp[i][8]), Q(s_slerp[i] + 9));
    int arco = !Igual(FilmeQ12_Slerp(Q(s_slerp[4]), Q(s_slerp[4] + 4), 2048), FilmeQ12_Nlerp(Q(s_slerp[4]), Q(s_slerp[4] + 4), 2048)) &&
               !Igual(FilmeQ12_Slerp(Q(s_slerp[7]), Q(s_slerp[7] + 4), 2048), FilmeQ12_Nlerp(Q(s_slerp[7]), Q(s_slerp[7] + 4), 2048));
    snprintf(msg, (size_t)max, "%d/5 Nlerp e %d/18 Slerp iguais ao Studio (o arco %s), a matriz %s, a raiz %d/6; sem o caminho curto: (%d %d %d %d) e (%d %d %d %d), %s",
             certos, sl, arco ? "usado" : "NAO USADO", mat ? "igual" : "DIFERENTE", raiz, (int)e1.w, (int)e1.x, (int)e1.y, (int)e1.z,
             (int)e4.w, (int)e4.x, (int)e4.y, (int)e4.z, errada_difere ? "outro resultado" : "O MESMO (o teste nao prova nada)");
    return certos == 5 && sl == 18 && arco && mat && raiz == 6 && errada_difere;
}
