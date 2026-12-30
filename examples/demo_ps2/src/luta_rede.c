/* A rede da luta por botões (item 55, E8): ver luta_rede.h. */
#include "luta_rede.h"

#include <string.h>

static int s_rem_q[2][LR_SOMAS];
static u32 s_rem_v[2][LR_SOMAS];
static int s_rem_q_iniciar(int k, int s)
{
    s_rem_q[k][s] = -1;
    return -1;
}

/* o quadro guardado em cada lugar do anel (para não confundir o quadro f com o f - LR_HIST) */
static int s_slot_f[2][LUT_MAX][LR_HIST];
static LutaRede s_lr[2]; /* a do jogo (0) e a do outro lado no teste (1) */

static int Instancia(const LutaRede *lr) { return lr == &s_lr[1] ? 1 : 0; }

LutaRede *LR_Pegar(int k) { return &s_lr[k ? 1 : 0]; }

static void Por32(unsigned char *d, u32 v)
{
    d[0] = (unsigned char)v;
    d[1] = (unsigned char)(v >> 8);
    d[2] = (unsigned char)(v >> 16);
    d[3] = (unsigned char)(v >> 24);
}

static u32 Le32(const unsigned char *d) { return (u32)d[0] | ((u32)d[1] << 8) | ((u32)d[2] << 16) | ((u32)d[3] << 24); }

LutaRede *LR_Iniciar(int k, int n, int meu, int atraso)
{
    k = k ? 1 : 0;
    LutaRede *lr = &s_lr[k];
    memset(lr, 0, sizeof *lr);
    lr->n = n < 1 ? 1 : (n > LUT_MAX ? LUT_MAX : n);
    lr->meu = meu;
    lr->atraso = atraso < 0 ? 0 : (atraso > LR_VOLTA_MAX ? LR_VOLTA_MAX : atraso);
    lr->ligado = 1;
    lr->volta = -1;
    lr->primeira_diferenca = -1;
    for (int i = 0; i < LUT_MAX; i++)
        for (int s = 0; s < LR_HIST; s++) s_slot_f[k][i][s] = -1;
    /* os quadros antes do atraso não têm botão de ninguém: são 0, de verdade */
    for (int i = 0; i < lr->n; i++) {
        for (int f = 0; f < lr->atraso; f++) {
            lr->conf[i][f] = 0;
            lr->tem[i][f] = 1;
            s_slot_f[k][i][f] = f;
        }
        lr->conf_ate[i] = lr->atraso - 1;
        lr->ack_de[i] = lr->atraso - 1;
    }
    for (int s = 0; s < LR_SOMAS; s++) lr->soma_q[s] = s_rem_q_iniciar(k, s);
    return lr;
}

/* guarda o botão b do lutador i no quadro f; avança o "até" dele; confere com o que a luta usou */
static void Guardar(LutaRede *lr, int i, int f, u16 b)
{
    int k = Instancia(lr), s = f % LR_HIST;
    if (f <= lr->conf_ate[i]) {
        lr->velhos++;
        return;
    }
    if (s_slot_f[k][i][s] == f) return; /* já tinha */
    lr->conf[i][s] = b;
    lr->tem[i][s] = 1;
    s_slot_f[k][i][s] = f;
    while (s_slot_f[k][i][(lr->conf_ate[i] + 1) % LR_HIST] == lr->conf_ate[i] + 1) lr->conf_ate[i]++;
    /* já rodado com a previsão: se ela errou, a luta volta a este quadro */
    if (f < lr->rodado && f >= lr->rodado - LR_HIST + 1 && lr->usado[i][s] != b) {
        lr->errados++;
        if (lr->volta < 0 || f < lr->volta) lr->volta = f;
    }
}

/* um quadro mandado em 16 bits, de volta ao inteiro mais perto do quadro rodado */
static int Desdobrar(const LutaRede *lr, u32 v)
{
    return lr->rodado + (int)(short)(unsigned short)(v - (u32)lr->rodado);
}

void LR_Local(LutaRede *lr, int q, u16 botoes, RedePacote *p)
{
    Guardar(lr, lr->meu, q + lr->atraso, botoes);
    /* o mais novo que eu tenho; mas se alguém ainda não recebeu um quadro mais velho que os 8 últimos, os 8 dali */
    int f = lr->conf_ate[lr->meu], falta = f, meu_ack = 0x7FFFFFFF;
    for (int i = 0; i < lr->n; i++) {
        if (i == lr->meu) continue;
        if (lr->ack_de[i] + 1 < falta) falta = lr->ack_de[i] + 1;
        if (lr->conf_ate[i] < meu_ack) meu_ack = lr->conf_ate[i];
    }
    if (meu_ack == 0x7FFFFFFF) meu_ack = f;
    if (falta < f - (LR_REPETE - 1)) f = falta + LR_REPETE - 1;
    memset(p, 0, sizeof *p);
    p->tipo = RP_BOTOES;
    p->de = (unsigned char)lr->meu;
    p->d[0] = (unsigned char)f;
    p->d[1] = (unsigned char)(f >> 8);
    p->d[2] = (unsigned char)meu_ack;
    p->d[3] = (unsigned char)(meu_ack >> 8);
    int k = Instancia(lr);
    for (int r = 0; r < LR_REPETE; r++) {
        int g = f - r, s = g >= 0 ? g % LR_HIST : 0;
        u16 b = g >= 0 && s_slot_f[k][lr->meu][s] == g ? lr->conf[lr->meu][s] : 0;
        p->d[4 + 2 * r] = (unsigned char)b;
        p->d[5 + 2 * r] = (unsigned char)(b >> 8);
    }
}

void LR_Receber(LutaRede *lr, int i, const RedePacote *p)
{
    if (i < 0 || i >= lr->n || i == lr->meu || p->tipo != RP_BOTOES) return;
    lr->recebidos++;
    int f = Desdobrar(lr, (u32)p->d[0] | ((u32)p->d[1] << 8)), ack = Desdobrar(lr, (u32)p->d[2] | ((u32)p->d[3] << 8));
    if (ack > lr->ack_de[i]) lr->ack_de[i] = ack;
    /* do mais velho para o mais novo (o "até" anda junto) */
    for (int r = LR_REPETE - 1; r >= 0; r--) {
        int g = f - r;
        if (g < 0) continue;
        Guardar(lr, i, g, (u16)(p->d[4 + 2 * r] | (p->d[5 + 2 * r] << 8)));
    }
}

int LR_PodeRodar(const LutaRede *lr)
{
    for (int i = 0; i < lr->n; i++)
        if (lr->rodado - lr->conf_ate[i] > LR_VOLTA_MAX) return 0;
    return 1;
}

void LR_Entradas(LutaRede *lr, int f, u16 *saida)
{
    int k = Instancia(lr), s = f % LR_HIST;
    for (int i = 0; i < lr->n; i++) {
        u16 b;
        /* o de verdade, se já chegou (mesmo com um quadro mais velho faltando); senão a previsão */
        if (s_slot_f[k][i][s] == f) b = lr->conf[i][s];
        else {
            /* a previsão: o último botão que chegou dele */
            int u = lr->conf_ate[i];
            b = u >= 0 ? lr->conf[i][u % LR_HIST] : 0;
            lr->previstos++;
        }
        lr->usado[i][s] = b;
        saida[i] = b;
    }
    for (int i = lr->n; i < LUT_MAX; i++) saida[i] = 0;
}

void LR_Rodou(LutaRede *lr) { lr->rodado++; }

int LR_Volta(LutaRede *lr)
{
    int v = lr->volta;
    lr->volta = -1;
    if (v < 0) return -1;
    lr->voltas++;
    if (lr->rodado - v > lr->maior_volta) lr->maior_volta = lr->rodado - v;
    return v;
}

int LR_Final(const LutaRede *lr, int f)
{
    for (int i = 0; i < lr->n; i++)
        if (lr->conf_ate[i] < f) return 0;
    return 1;
}

/* (as somas dos outros que chegaram antes da minha do mesmo quadro: s_rem_q, s_rem_v) */

static void Conferir(LutaRede *lr, int f, u32 a, u32 b)
{
    lr->conferidas++;
    if (a != b) {
        lr->diferentes++;
        if (lr->primeira_diferenca < 0) lr->primeira_diferenca = f;
    }
}

int LR_Soma(LutaRede *lr, int f, u32 soma, RedePacote *p)
{
    int k = Instancia(lr), s = (f / LR_SOMA_A_CADA) % LR_SOMAS;
    if (lr->soma_q[s] == f) return 0; /* já mandada */
    lr->soma_q[s] = f;
    lr->soma_v[s] = soma;
    if (s_rem_q[k][s] == f) Conferir(lr, f, soma, s_rem_v[k][s]);
    memset(p, 0, sizeof *p);
    p->tipo = RP_EVENTO;
    p->de = (unsigned char)lr->meu;
    p->d[0] = LR_EVENTO_SOMA;
    Por32(p->d + 1, (u32)f);
    Por32(p->d + 5, soma);
    p->d[9] = (unsigned char)lr->meu;
    return 1;
}

int LR_EhSoma(const RedePacote *p) { return p->tipo == RP_EVENTO && p->d[0] == LR_EVENTO_SOMA; }

void LR_SomaRecebida(LutaRede *lr, const RedePacote *p)
{
    if (!LR_EhSoma(p)) return;
    int k = Instancia(lr), f = (int)Le32(p->d + 1);
    if (f < 0) return; /* FR7 (21/11/2026, a revisão dos agy): um pacote com quadro negativo daria um índice negativo abaixo */
    int s = (f / LR_SOMA_A_CADA) % LR_SOMAS;
    u32 v = Le32(p->d + 5);
    if (lr->soma_q[s] == f) Conferir(lr, f, lr->soma_v[s], v);
    else {
        s_rem_q[k][s] = f;
        s_rem_v[k][s] = v;
    }
}

/* ------------------------------------------------------------------ a rede de mentira (REDELUTA) */

#define LR_FILA 512
static struct {
    int para, chega;
    unsigned char b[REDE_PACOTE];
} s_fila[LR_FILA];
static int s_fila_n, s_perfil, s_mandados, s_perdidos, s_estragados, s_entregues, s_agora;
static u32 s_sorte;

static u32 Sorte(u32 n)
{
    s_sorte = s_sorte * 1103515245u + 12345u;
    return (s_sorte >> 8) % n;
}

void LR_TesteLigar(int perfil, u32 semente)
{
    s_perfil = perfil < 0 ? 0 : (perfil > 2 ? 2 : perfil);
    s_sorte = semente ? semente : 1u;
    s_fila_n = s_mandados = s_perdidos = s_estragados = s_entregues = s_agora = 0;
}

void LR_TesteMandar(int de, const RedePacote *p, int quadro)
{
    (void)quadro; /* sai na hora da rede (a do último LR_TesteChegou): cada lado está no quadro dele */
    static const int perdas[3] = { 10, 25, 2 };
    s_mandados++;
    if ((int)Sorte(100) < perdas[s_perfil] || s_fila_n >= LR_FILA) {
        s_perdidos++;
        return;
    }
    int atraso = s_perfil == 0 ? 4 + (int)Sorte(7) : s_perfil == 1 ? 4 + (int)Sorte(16) : 1 + (int)Sorte(5) + (Sorte(100) < 3 ? 5 : 0);
    s_fila[s_fila_n].para = 1 - de;
    s_fila[s_fila_n].chega = s_agora + atraso;
    Rede_Montar(p, s_fila[s_fila_n].b);
    if (Sorte(100) < 1) s_fila[s_fila_n].b[8 + (int)Sorte(20)] ^= 0x10; /* estragado no caminho: o CRC recusa */
    s_fila_n++;
}

int LR_TesteChegou(int para, int quadro, RedePacote *p)
{
    s_agora = quadro;
    for (int i = 0; i < s_fila_n;) {
        if (s_fila[i].para != para || s_fila[i].chega > quadro) {
            i++;
            continue;
        }
        unsigned char b[REDE_PACOTE];
        memcpy(b, s_fila[i].b, REDE_PACOTE);
        s_fila[i] = s_fila[--s_fila_n];
        if (!Rede_Ler(b, REDE_PACOTE, p)) {
            s_estragados++;
            continue;
        }
        s_entregues++;
        return 1;
    }
    return 0;
}

void LR_TesteNumeros(int *mandados, int *perdidos, int *estragados, int *entregues)
{
    *mandados = s_mandados;
    *perdidos = s_perdidos;
    *estragados = s_estragados;
    *entregues = s_entregues;
}
