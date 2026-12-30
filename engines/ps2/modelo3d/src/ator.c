#include "ator.h"
#include "entidade.h"
#include "ik.h"
#include "som.h"

#include <math.h>
#include <stdio.h>
#include <string.h>

int Ator_PorNome(const char *nome)
{
    for (int k = 0; nome && k < g_AtoresIaCount && k < ATORES_MAX; k++)
        if (g_AtoresIa[k].nome && strcmp(g_AtoresIa[k].nome, nome) == 0) return k;
    return -1;
}

int Ator_Osso(int tipo, const char *nome)
{
    if (!Ator_Valido(tipo) || !nome || !g_AtoresIa[tipo].ossos_nomes) return -1;
    for (int o = 0; o < g_AtoresIa[tipo].p->ossos; o++)
        if (g_AtoresIa[tipo].ossos_nomes[o] && strcmp(g_AtoresIa[tipo].ossos_nomes[o], nome) == 0) return o;
    return -1;
}

int Ator_Valido(int tipo)
{
    if (tipo < 0 || tipo >= g_AtoresIaCount || tipo >= ATORES_MAX) return 0;
    const PersIa *p = g_AtoresIa[tipo].p;
    return p && p->verts > 0 && p->verts <= PERS_MAX_VERTS && p->clipes_n > 0 && p->ossos > 0 && p->ossos <= PERS_MAX_OSSOS;
}

int Ator_Clipe(int tipo, int estado, float t, float *quadro)
{
    const AtorIa *a = &g_AtoresIa[tipo];
    const PersIa *p = a->p;
    int c;
    switch (estado) {
    case EST_PATRULHA: c = p->andar; break;
    case EST_PERSEGUIR:
    case EST_FUGIR: c = a->correr >= 0 ? a->correr : p->andar; break;
    case EST_PROCURAR: c = p->andar; break;
    case EST_ATACAR: c = a->atacar; break;
    case EST_DANO: c = a->dano; break;
    case EST_MORTO: c = a->morrer; break;
    default: c = p->parado; break;
    }
    if (c < 0 || c >= p->clipes_n) c = p->parado >= 0 && p->parado < p->clipes_n ? p->parado : 0;
    *quadro = t * 30.0f; /* os clipes são amostrados a 30 quadros por segundo (o Studio) */
    return c;
}

void Ator_Ossos(int tipo, int clipe, float quadro, float (*ossos)[12])
{
    const PersIa *p = g_AtoresIa[tipo].p;
    const PersIaClipe *cl = &p->clipes[clipe];
    int n = cl->quadros;
    if (n <= 1) quadro = 0.0f;
    else if (cl->laco) {
        quadro = fmodf(quadro, (float)n);
        if (quadro < 0.0f) quadro += (float)n;
    } else if (quadro > (float)(n - 1)) quadro = (float)(n - 1); /* sem laço: fica no último quadro (o morto deitado) */
    if (quadro < 0.0f) quadro = 0.0f;
    int f0 = (int)quadro, f1 = cl->laco ? (f0 + 1) % n : (f0 + 1 < n ? f0 + 1 : f0);
    float a = quadro - (float)f0;
    const float *m0 = p->mat + (cl->inicio + f0 * p->ossos) * 12, *m1 = p->mat + (cl->inicio + f1 * p->ossos) * 12;
    for (int o = 0; o < p->ossos; o++)
        for (int k = 0; k < 12; k++) ossos[o][k] = m0[o * 12 + k] + (m1[o * 12 + k] - m0[o * 12 + k]) * a;
}

void Ator_OssosEstado(int tipo, int estado, int quadros, int estado_antes, int quadros_antes, float (*ossos)[12])
{
    float q;
    int c = Ator_Clipe(tipo, estado, (float)quadros * (1.0f / 60.0f), &q);
    Ator_Ossos(tipo, c, q, ossos);
    if (estado_antes < 0 || estado_antes == estado || quadros >= ATOR_MISTURA) return;
    float q0;
    int c0 = Ator_Clipe(tipo, estado_antes, (float)(quadros_antes + quadros) * (1.0f / 60.0f), &q0);
    if (c0 == c) return;
    static float antes[PERS_MAX_OSSOS][12] __attribute__((aligned(16)));
    Ator_Ossos(tipo, c0, q0, antes);
    float w = (float)(quadros + 1) / (float)(ATOR_MISTURA + 1); /* o peso do clipe novo */
    const PersIa *p = g_AtoresIa[tipo].p;
    for (int o = 0; o < p->ossos; o++)
        for (int k = 0; k < 12; k++) ossos[o][k] = antes[o][k] + (ossos[o][k] - antes[o][k]) * w;
}

static void Ator_Vertice(int tipo, const float (*ossos)[12], int i, float *o)
{
    const PersIa *p = g_AtoresIa[tipo].p;
    const float *v = p->pos + i * 3;
    o[0] = o[1] = o[2] = 0.0f;
    for (int k = 0; k < 4; k++) { /* I2: até 4 ossos (os de 2 têm os outros pesos em 0) */
        int w = p->peso[i * 4 + k];
        if (!w) continue;
        const float *m = ossos[p->osso[i * 4 + k]];
        float f = (float)w * (1.0f / 255.0f);
        o[0] += (m[0] * v[0] + m[1] * v[1] + m[2] * v[2] + m[3]) * f;
        o[1] += (m[4] * v[0] + m[5] * v[1] + m[6] * v[2] + m[7]) * f;
        o[2] += (m[8] * v[0] + m[9] * v[1] + m[10] * v[2] + m[11]) * f;
    }
}

void Ator_SkinEE(int tipo, const float (*ossos)[12], float yaw, const float *pos, VECTOR *saida, float *mn, float *mx)
{
    const PersIa *p = g_AtoresIa[tipo].p;
    float cy = cosf(yaw), sy = sinf(yaw);
    float a[3] = { 1e9f, 1e9f, 1e9f }, b[3] = { -1e9f, -1e9f, -1e9f };
    for (int i = 0; i < p->verts; i++) {
        float o[3];
        Ator_Vertice(tipo, ossos, i, o);
        saida[i][0] = o[0] * cy + o[2] * sy + pos[0];
        saida[i][1] = o[1] + pos[1];
        saida[i][2] = -o[0] * sy + o[2] * cy + pos[2];
        saida[i][3] = 1.0f;
        for (int k = 0; k < 3; k++) {
            if (saida[i][k] < a[k]) a[k] = saida[i][k];
            if (saida[i][k] > b[k]) b[k] = saida[i][k];
        }
    }
    if (mn && mx)
        for (int k = 0; k < 3; k++) {
            mn[k] = a[k];
            mx[k] = b[k];
        }
}

void Ator_SkinEEBase(int tipo, const float (*ossos)[12], float yaw, const float *pos, const VECTOR *base, VECTOR *saida)
{
    const PersIa *p = g_AtoresIa[tipo].p;
    float cy = cosf(yaw), sy = sinf(yaw);
    for (int i = 0; i < p->verts; i++) {
        const float *v = base[i];
        float o[3] = { 0.0f, 0.0f, 0.0f };
        for (int k = 0; k < 4; k++) {
            int w = p->peso[i * 4 + k];
            if (!w) continue;
            const float *m = ossos[p->osso[i * 4 + k]];
            float f = (float)w * (1.0f / 255.0f);
            o[0] += (m[0] * v[0] + m[1] * v[1] + m[2] * v[2] + m[3]) * f;
            o[1] += (m[4] * v[0] + m[5] * v[1] + m[6] * v[2] + m[7]) * f;
            o[2] += (m[8] * v[0] + m[9] * v[1] + m[10] * v[2] + m[11]) * f;
        }
        saida[i][0] = o[0] * cy + o[2] * sy + pos[0];
        saida[i][1] = o[1] + pos[1];
        saida[i][2] = -o[0] * sy + o[2] * cy + pos[2];
        saida[i][3] = 1.0f;
    }
}

void Ator_SkinNormaisEE(int tipo, const float (*ossos)[12], float yaw, const VECTOR *nrm, VECTOR *saida)
{
    const PersIa *p = g_AtoresIa[tipo].p;
    float cy = cosf(yaw), sy = sinf(yaw);
    for (int i = 0; i < p->verts; i++) {
        const float *v = nrm[i];
        float o[3] = { 0.0f, 0.0f, 0.0f };
        for (int k = 0; k < 4; k++) {
            int w = p->peso[i * 4 + k];
            if (!w) continue;
            const float *m = ossos[p->osso[i * 4 + k]];
            float f = (float)w * (1.0f / 255.0f);
            o[0] += (m[0] * v[0] + m[1] * v[1] + m[2] * v[2]) * f;
            o[1] += (m[4] * v[0] + m[5] * v[1] + m[6] * v[2]) * f;
            o[2] += (m[8] * v[0] + m[9] * v[1] + m[10] * v[2]) * f;
        }
        saida[i][0] = o[0] * cy + o[2] * sy;
        saida[i][1] = o[1];
        saida[i][2] = -o[0] * sy + o[2] * cy;
        saida[i][3] = 0.0f;
    }
}

int Ator_Paleta(int tipo, const float (*ossos)[12], float yaw, VECTOR (*colunas)[4])

{
    const PersIa *p = g_AtoresIa[tipo].p;
    if (p->ossos > PERS_OSSOS_VU) return 0;
    float cy = cosf(yaw), sy = sinf(yaw);
    for (int o = 0; o < p->ossos; o++) {
        const float *m = ossos[o];
        /* a matriz do osso em linhas vira 4 colunas, com o giro do corpo em volta do Y em cada uma (Personagem_Paleta) */
        for (int c = 0; c < 4; c++) {
            float x = m[c], y = m[4 + c], z = m[8 + c];
            colunas[o][c][0] = x * cy + z * sy;
            colunas[o][c][1] = y;
            colunas[o][c][2] = -x * sy + z * cy;
            colunas[o][c][3] = c == 3 ? 1.0f : 0.0f;
        }
    }
    return p->ossos;
}

void Ator_DadosSkin(int tipo, u32 (*skin)[4], int base_paleta)
{
    const PersIa *p = g_AtoresIa[tipo].p;
    for (int i = 0; i < p->verts; i++) {
        int o0 = p->osso[i * 4], o1 = p->osso[i * 4 + 1], w1 = p->peso[i * 4 + 1];
        if (w1 == 0) o1 = o0;
        float p0 = (float)p->peso[i * 4] * (1.0f / 255.0f), p1 = (float)w1 * (1.0f / 255.0f);
        skin[i][0] = (u32)(base_paleta + 4 * o0);
        skin[i][1] = (u32)(base_paleta + 4 * o1);
        memcpy(&skin[i][2], &p0, 4);
        memcpy(&skin[i][3], &p1, 4);
    }
}

int Ator_Ossos4(int tipo)
{
    const PersIa *p = g_AtoresIa[tipo].p;
    for (int i = 0; i < p->verts; i++)
        if (p->peso[i * 4 + 2]) return 1;
    return 0;
}

void Ator_DadosSkin2(int tipo, u32 (*skin2)[4], int base_paleta)
{
    /* I2: os ossos 2 e 3 (sem peso: o osso 0 com peso 0) */
    const PersIa *p = g_AtoresIa[tipo].p;
    for (int i = 0; i < p->verts; i++) {
        int w2 = p->peso[i * 4 + 2], w3 = p->peso[i * 4 + 3];
        int o2 = w2 ? p->osso[i * 4 + 2] : p->osso[i * 4], o3 = w3 ? p->osso[i * 4 + 3] : p->osso[i * 4];
        float p2 = (float)w2 * (1.0f / 255.0f), p3 = (float)w3 * (1.0f / 255.0f);
        skin2[i][0] = (u32)(base_paleta + 4 * o2);
        skin2[i][1] = (u32)(base_paleta + 4 * o3);
        memcpy(&skin2[i][2], &p2, 4);
        memcpy(&skin2[i][3], &p3, 4);
    }
}

void Ator_Caixa(int tipo, float *mn, float *mx)
{
    const PersIa *p = g_AtoresIa[tipo].p;
    float r = 0.0f;
    for (int k = 0; k < 3; k += 2) {
        if (fabsf(p->caixa[k]) > r) r = fabsf(p->caixa[k]);
        if (fabsf(p->caixa[3 + k]) > r) r = fabsf(p->caixa[3 + k]);
    }
    mn[0] = mn[2] = -r;
    mx[0] = mx[2] = r;
    mn[1] = p->caixa[1];
    mx[1] = p->caixa[4];
}

int Ator_Teste(char *msg, int max)
{
    if (g_AtoresIaCount <= 0) {
        snprintf(msg, (size_t)max, "o projeto nao tem atores (atores.json)");
        return -1;
    }
    static float ossos[PERS_MAX_OSSOS][12] __attribute__((aligned(16)));
    int erros = 0, n = 0, misturas = 0;
    float pior = 0.0f;
    char nomes[96] = "";
    for (int k = 0; k < g_AtoresIaCount && k < ATORES_MAX; k++) {
        if (!Ator_Valido(k)) {
            erros++;
            continue;
        }
        const PersIa *p = g_AtoresIa[k].p;
        n++;
        size_t u = strlen(nomes);
        snprintf(nomes + u, sizeof nomes - u, "%s%s", u ? ", " : "", g_AtoresIa[k].nome);
        /* o vértice do Studio (como o PERSIA) */
        int c = p->teste[0], f = p->teste[1], v = p->teste[2];
        if (c < 0 || c >= p->clipes_n || v < 0 || v >= p->verts) {
            erros++;
            continue;
        }
        Ator_Ossos(k, c, (float)f, ossos);
        float o[3];
        Ator_Vertice(k, (const float(*)[12])ossos, v, o);
        float d = fabsf(o[0] - p->teste_esp[0]) + fabsf(o[1] - p->teste_esp[1]) + fabsf(o[2] - p->teste_esp[2]);
        if (d > pior) pior = d;
        erros += d >= 0.003f;
        /* o clipe de cada estado: o do morto sem laço fica no último quadro (o quadro pedido muito depois do fim) */
        float q;
        int cm = Ator_Clipe(k, EST_MORTO, 100.0f, &q);
        if (g_AtoresIa[k].morrer >= 0) erros += cm != g_AtoresIa[k].morrer || p->clipes[cm].laco;
        int ca = Ator_Clipe(k, EST_PATRULHA, 0.0f, &q);
        erros += p->andar >= 0 && ca != p->andar;
        int cp = Ator_Clipe(k, EST_PARADO, 0.0f, &q);
        erros += p->parado >= 0 && cp != p->parado;
        /* a troca suave (item 52d): sem estado de antes, e depois dos ATOR_MISTURA quadros, a pose de sempre (bit a bit);
         * no 1º quadro depois de trocar de parado para patrulha, entre as duas */
        static float um[PERS_MAX_OSSOS][12] __attribute__((aligned(16))), dois[PERS_MAX_OSSOS][12] __attribute__((aligned(16)));
        size_t bytes = sizeof(float) * 12 * (size_t)p->ossos;
        Ator_Ossos(k, ca, (5.0f * (1.0f / 60.0f)) * 30.0f, um); /* a mesma conta do Ator_Clipe */
        Ator_OssosEstado(k, EST_PATRULHA, 5, -1, 0, dois);
        erros += memcmp(um, dois, bytes) != 0;
        Ator_Ossos(k, ca, ((float)ATOR_MISTURA * (1.0f / 60.0f)) * 30.0f, um);
        Ator_OssosEstado(k, EST_PATRULHA, ATOR_MISTURA, EST_PARADO, 40, dois);
        erros += memcmp(um, dois, bytes) != 0;
        if (ca != cp) {
            static float parado[PERS_MAX_OSSOS][12] __attribute__((aligned(16)));
            Ator_Ossos(k, cp, (40.0f * (1.0f / 60.0f)) * 30.0f, parado);
            Ator_Ossos(k, ca, 0.0f, um);
            Ator_OssosEstado(k, EST_PATRULHA, 0, EST_PARADO, 40, dois);
            float w = 1.0f / (float)(ATOR_MISTURA + 1), pior_m = 0.0f;
            for (int o = 0; o < p->ossos; o++)
                for (int e = 0; e < 12; e++) {
                    float d = fabsf(dois[o][e] - (parado[o][e] + (um[o][e] - parado[o][e]) * w));
                    if (d > pior_m) pior_m = d;
                }
            erros += pior_m > 1e-5f;
            misturas++;
        }
    }
    snprintf(msg, (size_t)max, "%d ator(es) (%s): o vertice do Studio a %.4f m no pior, o clipe de cada estado e o morrer sem repetir; a troca suave de clipe certa (%d tipo(s) misturados)",
             n, nomes, (double)pior, misturas);
    return erros == 0 && n > 0;
}

/* ------------------------------------------------------------------ o IK dos pés nos atores (DT-164) */

/* por tipo: as 2 pernas reconhecidas, os ossos que andam com a coxa e com a canela de cada perna (bits) e a altura do
 * tornozelo na pose parada (o pé no chão) */
static struct {
    int tentou, pernas;
    unsigned int com[4][PERS_MAX_OSSOS / 32];
    float pe_altura[2];
} s_ik[ATORES_MAX];

#define COM(t, g, b) ((s_ik[t].com[g][(b) >> 5] >> ((b) & 31)) & 1u)

static void PontoOsso(const float *m, const float *j, float *o)
{
    for (int e = 0; e < 3; e++) o[e] = m[e * 4] * j[0] + m[e * 4 + 1] * j[1] + m[e * 4 + 2] * j[2] + m[e * 4 + 3];
}

static int DesceDe(const PersIa *p, int b, int de)
{
    for (int k = 0; b >= 0 && k < PERS_MAX_OSSOS; k++, b = p->pai[b])
        if (b == de) return 1;
    return 0;
}

static int Ator_TemIK(int tipo)
{
    if (!Ator_Valido(tipo)) return 0;
    const PersIa *p = g_AtoresIa[tipo].p;
    if (!p->pai || !p->junta) return 0;
    for (int k = 0; k < 6; k++)
        if (p->pernas[k] < 0 || p->pernas[k] >= p->ossos) return 0;
    return 1;
}

static void PrepararIK(int t)
{
    s_ik[t].tentou = 1;
    s_ik[t].pernas = Ator_TemIK(t);
    memset(s_ik[t].com, 0, sizeof s_ik[t].com);
    if (!s_ik[t].pernas) return;
    const PersIa *p = g_AtoresIa[t].p;
    for (int b = 0; b < p->ossos; b++)
        for (int g = 0; g < 4; g++)
            if (DesceDe(p, b, p->pernas[(g >> 1) * 3 + (g & 1)])) s_ik[t].com[g][b >> 5] |= 1u << (b & 31);
    static float ossos[PERS_MAX_OSSOS][12]; /* (6 KB: fora da pilha) */
    Ator_Ossos(t, p->parado >= 0 ? p->parado : 0, 0.0f, ossos);
    for (int l = 0; l < 2; l++) {
        float a[3];
        PontoOsso(ossos[p->pernas[l * 3 + 2]], p->pe_ponto + l * 3, a);
        s_ik[t].pe_altura[l] = a[1];
    }
}

int Ator_IK(int tipo, float (*ossos)[12], float yaw, const float *pos, float (*chao)(float, float, float), float *subiu)
{
    if (subiu) subiu[0] = subiu[1] = 0.0f;
    if (tipo < 0 || tipo >= ATORES_MAX || !chao) return 0;
    if (!s_ik[tipo].tentou) PrepararIK(tipo);
    if (!s_ik[tipo].pernas) return 0;
    const PersIa *p = g_AtoresIa[tipo].p;
    float cy = cosf(yaw), sy = sinf(yaw);
    int pernas = 0;
    for (int l = 0; l < 2; l++) {
        float h[3], k[3], a[3];
        int bh = p->pernas[l * 3], bk = p->pernas[l * 3 + 1], ba = p->pernas[l * 3 + 2];
        PontoOsso(ossos[bh], p->junta + bh * 3, h);
        PontoOsso(ossos[bk], p->junta + bk * 3, k);
        PontoOsso(ossos[ba], p->pe_ponto + l * 3, a);
        /* o chão embaixo do tornozelo (no mundo: o giro e a posição do ator, como o Ator_SkinEE) */
        float wx = pos[0] + a[0] * cy + a[2] * sy, wz = pos[2] - a[0] * sy + a[2] * cy;
        float alvo_y = chao(wx, wz, pos[1] + a[1] + 0.4f) - pos[1] + s_ik[tipo].pe_altura[l];
        if (alvo_y <= a[1] + 0.005f) continue; /* o pé já está no chão ou acima dele */
        const float t[3] = { a[0], alvo_y, a[2] };
        float r1[9], r2[9], kn[3];
        Ik_DoisOssos(h, k, a, t, r1, r2, kn);
        for (int b = 0; b < p->ossos; b++) {
            if (COM(tipo, l * 2, b)) Ik_Girar(ossos[b], r1, h);
            if (COM(tipo, l * 2 + 1, b)) Ik_Girar(ossos[b], r2, kn);
        }
        if (subiu) subiu[l] = alvo_y - a[1];
        pernas++;
    }
    return pernas;
}

/* ATORIK: o chão de teste (uma altura só) */
static float s_chao_ik;
static float ChaoIk(float x, float z, float ymax)
{
    (void)x;
    (void)z;
    (void)ymax;
    return s_chao_ik;
}

static float Distancia(const float *a, const float *b)
{
    return sqrtf((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]) + (a[2] - b[2]) * (a[2] - b[2]));
}

int Ator_TesteIK(unsigned int (*relogio)(void), char *msg, int max)
{
    int t = -1;
    for (int k = 0; k < g_AtoresIaCount && k < ATORES_MAX && t < 0; k++)
        if (Ator_TemIK(k)) t = k;
    /* quem ganha o IK: o jogador remoto sempre; os outros, quando o jogo liga (ps2.entidade_ik) */
    int er = Ent_Criar(ENT_REMOTO, 0, 0, 0, -1), em = Ent_Criar(ENT_MOB, 0, 0, 0, -1);
    const Entidade *eer = Ent_Pegar(er), *eem = Ent_Pegar(em);
    int quem = eer && eem && eer->ik && !eem->ik && Ent_IK(em, 1) && Ent_Pegar(em)->ik;
    Ent_Apagar(er);
    Ent_Apagar(em);
    if (t < 0) {
        snprintf(msg, (size_t)max, "o jogo nao tem ator com 2 pernas reconhecidas (%d tipo(s)); quem ganha o IK %s", g_AtoresIaCount, quem ? "ok" : "ERRADO");
        return quem ? -1 : 0;
    }
    const PersIa *p = g_AtoresIa[t].p;
    static float base[PERS_MAX_OSSOS][12], os[PERS_MAX_OSSOS][12];
    Ator_OssosEstado(t, EST_PARADO, 0, -1, 0, base);
    const float pos[3] = { 3.0f, 1.0f, -2.0f };
    const float yaw = 0.7f;
    /* (1) o chão bem abaixo dos pés: nada muda */
    memcpy(os, base, sizeof(float) * 12 * (size_t)p->ossos);
    s_chao_ik = pos[1] - 10.0f;
    float sub[2];
    int n0 = Ator_IK(t, os, yaw, pos, ChaoIk, sub);
    int igual = n0 == 0 && memcmp(os, base, sizeof(float) * 12 * (size_t)p->ossos) == 0;
    /* (2) o chão 15 cm acima dos pés: os 2 tornozelos sobem até ele, a coxa e a canela com o mesmo comprimento */
    memcpy(os, base, sizeof(float) * 12 * (size_t)p->ossos);
    s_chao_ik = pos[1] + 0.15f;
    int n1 = Ator_IK(t, os, yaw, pos, ChaoIk, sub);
    float pior_alvo = 0.0f, pior_osso = 0.0f;
    for (int l = 0; l < 2; l++) {
        int bh = p->pernas[l * 3], bk = p->pernas[l * 3 + 1], ba = p->pernas[l * 3 + 2];
        float h0[3], k0[3], a0[3], h1[3], k1[3], a1[3];
        PontoOsso(base[bh], p->junta + bh * 3, h0);
        PontoOsso(base[bk], p->junta + bk * 3, k0);
        PontoOsso(base[ba], p->pe_ponto + l * 3, a0);
        PontoOsso(os[bh], p->junta + bh * 3, h1);
        PontoOsso(os[bk], p->junta + bk * 3, k1);
        PontoOsso(os[ba], p->pe_ponto + l * 3, a1);
        float e = fabsf(a1[1] - (0.15f + s_ik[t].pe_altura[l]));
        e += fabsf(a1[0] - a0[0]) + fabsf(a1[2] - a0[2]);
        if (e > pior_alvo) pior_alvo = e;
        float d1 = fabsf(Distancia(h1, k1) - Distancia(h0, k0)), d2 = fabsf(Distancia(k1, a1) - Distancia(k0, a0));
        if (d1 > pior_osso) pior_osso = d1;
        if (d2 > pior_osso) pior_osso = d2;
    }
    int subiu = n1 == 2 && pior_alvo < 0.002f && pior_osso < 0.001f && sub[0] > 0.1f && sub[1] > 0.1f;
    /* (3) o custo: 3 jogadores remotos por quadro, 100 vezes (a pose do clipe com e sem o IK) */
    unsigned int c0 = relogio ? relogio() : 0;
    for (int r = 0; r < 300; r++) Ator_OssosEstado(t, EST_PATRULHA, r, -1, 0, os);
    unsigned int c1 = relogio ? relogio() : 0;
    for (int r = 0; r < 300; r++) {
        Ator_OssosEstado(t, EST_PATRULHA, r, -1, 0, os);
        Ator_IK(t, os, yaw, pos, ChaoIk, 0);
    }
    unsigned int c2 = relogio ? relogio() : 0;
    /* (os cpu_ticks do EE: 294.912 por milissegundo) */
    float us_ik = relogio ? ((float)(c2 - c1) - (float)(c1 - c0)) / 300.0f / 294.912f : 0.0f;
    snprintf(msg, (size_t)max,
             "ator %s (%d ossos): quem ganha o IK %s; chao abaixo %s; chao 15 cm acima: %d pernas, tornozelo a %.2f mm do alvo, ossos %.2f mm; "
             "%.1f us por ator (3 remotos: %.3f ms)",
             g_AtoresIa[t].nome ? g_AtoresIa[t].nome : "?", p->ossos, quem ? "ok" : "ERRADO", igual ? "nada mudou" : "MUDOU", n1, (double)(pior_alvo * 1000.0f),
             (double)(pior_osso * 1000.0f), (double)us_ik, (double)(us_ik * 3.0f / 1000.0f));
    return quem && igual && subiu;
}

/* F7: a tabela vazia do jogo sem sons de clipe (o atores_ia.c do Studio traz a de verdade) */
__attribute__((weak)) const AtorSom g_AtoresSons[1] = { { -1, -1, 0.0f, NULL, 0 } };
__attribute__((weak)) const int g_AtoresSonsCount = 0;
static const AtorSom *s_sons_teste;
static int s_sons_teste_n, s_sons_idx[ATOR_SONS_MAX], s_sons_idx_ok;

static const AtorSom *SonsTab(int *n)
{
    *n = s_sons_teste ? s_sons_teste_n : g_AtoresSonsCount;
    if (*n > ATOR_SONS_MAX) *n = ATOR_SONS_MAX;
    return s_sons_teste ? s_sons_teste : g_AtoresSons;
}

int Ator_TemSons(int tipo)
{
    static unsigned mascara;
    static int pronta;
    if (!pronta) { /* os tipos da tabela do jogo, uma vez (o laço das entidades pergunta a cada quadro) */
        for (int i = 0; i < g_AtoresSonsCount && i < ATOR_SONS_MAX; i++)
            if (g_AtoresSons[i].tipo >= 0 && g_AtoresSons[i].tipo < 32) mascara |= 1u << g_AtoresSons[i].tipo;
        pronta = 1;
    }
    return tipo >= 0 && tipo < 32 && (mascara >> tipo & 1u);
}

/* o quadro f do clipe passou de qa (exclusivo) até qb (inclusivo)? Com laço, em qualquer volta; sem, só até o último */
static int Cruzou(float f, float qa, float qb, int n, int laco)
{
    if (n < 1 || f < 0.0f || f > (float)(n - 1)) return 0;
    if (!laco) return qa < f && f <= qb;
    return floorf((qb - f) / (float)n) > floorf((qa - f) / (float)n);
}

static int SonsDoQuadroN(int tipo, int clipe, float antes, float agora, int n, int laco, const float *pos)
{
    int tn, pedidos = 0;
    const AtorSom *t = SonsTab(&tn);
    if (!s_sons_idx_ok && !s_sons_teste) { /* o índice de cada som pelo nome, uma vez (não por quadro) */
        for (int i = 0; i < tn; i++) {
            s_sons_idx[i] = -1;
            for (int k = 0; k < g_SonsCount && t[i].som; k++)
                if (g_Sons[k].nome && strcmp(g_Sons[k].nome, t[i].som) == 0) {
                    s_sons_idx[i] = k;
                    break;
                }
        }
        s_sons_idx_ok = 1;
    }
    for (int i = 0; i < tn; i++) {
        if (t[i].tipo != tipo || t[i].clipe != clipe || !Cruzou(t[i].quadro, antes, agora, n, laco)) continue;
        pedidos++;
        if (s_sons_teste || s_sons_idx[i] < 0) continue;
        Som_TomExtra(t[i].cents);
        Som_Tocar3dAqui(s_sons_idx[i], 100, pos);
        Som_TomExtra(0);
    }
    return pedidos;
}

int Ator_SonsDoQuadro(int tipo, int clipe, float antes, float agora, const float *pos)
{
    if (!Ator_Valido(tipo) || clipe < 0 || clipe >= g_AtoresIa[tipo].p->clipes_n) return 0;
    const PersIaClipe *cl = &g_AtoresIa[tipo].p->clipes[clipe];
    return SonsDoQuadroN(tipo, clipe, antes, agora, cl->quadros, cl->laco, pos);
}

int Ator_TesteSons(char *msg, int max)
{
    static const AtorSom tab[4] = { { 0, 1, 0.0f, "x", 0 }, { 0, 0, 0.0f, "x", 0 }, { 0, 0, 5.0f, "x", -100 }, { 0, 0, 9.0f, "x", 0 } };
    const float pos[3] = { 0.0f, 0.0f, 0.0f };
    s_sons_teste = tab;
    s_sons_teste_n = 4;
    int laco = SonsDoQuadroN(0, 0, -1.0f, 0.0f, 8, 1, pos); /* o começo: o quadro 0 */
    for (int q = 0; q < 64; q++) laco += SonsDoQuadroN(0, 0, (float)q, (float)(q + 1), 8, 1, pos);
    int sem = SonsDoQuadroN(0, 0, -1.0f, 0.0f, 8, 0, pos); /* sem laço: o 0 e o 5; o 9 passa do fim */
    for (int q = 0; q < 20; q++) sem += SonsDoQuadroN(0, 0, (float)q, (float)q + 1.0f, 8, 0, pos);
    int meio = SonsDoQuadroN(0, 0, 4.5f, 5.5f, 8, 1, pos) + SonsDoQuadroN(0, 0, 13.5f, 21.25f, 8, 1, pos); /* quadros quebrados e um salto grande */
    s_sons_teste = NULL;
    int achados = 0;
    for (int t = 0; t < g_AtoresIaCount; t++) achados += Ator_TemSons(t);
    snprintf(msg, (size_t)max, "com laco %d sons em 8 voltas (17), sem laco %d (2), no meio %d (3); %d tipo(s) do jogo com sons", laco, sem, meio, achados);
    return laco == 17 && sem == 2 && meio == 3;
}
