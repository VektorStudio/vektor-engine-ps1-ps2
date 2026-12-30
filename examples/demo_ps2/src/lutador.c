#include "lutador.h"
#include "entidade.h"
#include "ator.h"
#include "camera.h"

#include <math.h>
#include <stdio.h>
#include <string.h>
#include <libpad.h>
#include <math3d.h>
#ifdef PS2_MULTITAP
#include <libmtap.h>
#endif

static Lutador s_l[LUT_MAX];
static int s_n;
static int s_xmin = -8000, s_xmax = 8000, s_chao = 0;
static int s_plano_ligado, s_plano_z;
static LutPlataforma s_plat[LUT_PLATAFORMAS];
static int s_n_plat;
/* as entradas do controle além da porta 1 (a porta 1 é a do jogador, aberta pelo main) */
static char s_pad_buf[LUT_MAX][256] __attribute__((aligned(64)));
static int s_aberta[2][4];
static int s_multitap;
#ifdef PS2_MULTITAP
static int s_portas_vistas;
#endif

/* a física padrão (o jogador de hoje em ponto fixo: 3 m/s = 50 mm/quadro; o pulo de 4 m/s = 67 mm/quadro; a gravidade
 * de 9,8 m/s² = 2,7 mm/quadro², arredondada para 3: o pulo sobe ~0,75 m em vez de ~0,82) */
#define LUT_VEL 50
#define LUT_PULO 67
#define LUT_GRAV 3
#define LUT_DESCE 10 /* quadros atravessando a plataforma depois do baixo + X */
#define LUT_ATRITO 8 /* o que o empurrão perde por quadro no chão (o ATRITO do combate do Mesh Depth) */

/* ------------------------------------------------------------------ os botões */

u16 Lut_DePad(u32 p)
{
    u16 b = 0;
    if (p & PAD_LEFT) b |= LB_ESQ;
    if (p & PAD_RIGHT) b |= LB_DIR;
    if (p & PAD_UP) b |= LB_CIMA;
    if (p & PAD_DOWN) b |= LB_BAIXO;
    if (p & PAD_SQUARE) b |= LB_ATQ;
    if (p & PAD_CROSS) b |= LB_PULO;
    if (p & PAD_TRIANGLE) b |= LB_HAB;
    if (p & PAD_CIRCLE) b |= LB_ESP;
    if (p & PAD_R1) b |= LB_GUARDA;
    if (p & PAD_START) b |= LB_START;
    if (p & PAD_SELECT) b |= LB_SELECT;
    if (p & PAD_L1) b |= LB_L1;
    if (p & PAD_L2) b |= LB_L2;
    if (p & PAD_R2) b |= LB_R2;
    return b;
}

u32 Lut_ParaPad(u16 b)
{
    static const struct {
        u16 l;
        u32 p;
    } t[] = { { LB_ESQ, PAD_LEFT }, { LB_DIR, PAD_RIGHT }, { LB_CIMA, PAD_UP }, { LB_BAIXO, PAD_DOWN }, { LB_ATQ, PAD_SQUARE },
              { LB_PULO, PAD_CROSS }, { LB_HAB, PAD_TRIANGLE }, { LB_ESP, PAD_CIRCLE }, { LB_GUARDA, PAD_R1 }, { LB_START, PAD_START },
              { LB_SELECT, PAD_SELECT }, { LB_L1, PAD_L1 }, { LB_L2, PAD_L2 }, { LB_R2, PAD_R2 } };
    u32 p = 0;
    for (unsigned k = 0; k < sizeof t / sizeof t[0]; k++)
        if (b & t[k].l) p |= t[k].p;
    return p;
}

/* ------------------------------------------------------------------ ligar */

static void Zerar(Lutador *l, int i)
{
    memset(l, 0, sizeof *l);
    l->ativo = 1;
    l->origem = LUT_LOCAL;
    l->ent = -1;
    l->lado = i % 2 ? -1 : 1;
    l->x = (i % 2 ? 1 : -1) * (1000 + 1000 * (i / 2));
    l->y = s_chao;
    l->no_chao = 1;
    l->plataforma = -1;
    l->fisica = 1;
    l->vel = LUT_VEL;
    l->pulo = LUT_PULO;
    l->grav = LUT_GRAV;
    l->atrito = LUT_ATRITO;
    l->clipe = -1;
    /* as portas: sem multitap, o 1º na porta 1 e o 2º na porta 2; com o multitap na porta 1, os 4 nas entradas A a D dela */
    l->porta = s_multitap ? 0 : (i == 1 ? 1 : 0);
    l->slot = s_multitap ? i : 0;
}

/* abre a entrada (porta, slot) do controle; a porta 1 entrada A é do main (o jogador) */
static void Abrir(int porta, int slot, int i)
{
    if (porta < 0 || porta > 1 || slot < 0 || slot > 3 || s_aberta[porta][slot] || (porta == 0 && slot == 0)) return;
    s_aberta[porta][slot] = padPortOpen(porta, slot, s_pad_buf[i]) != 0;
}

void Lut_MultitapPorta(void)
{
#ifdef PS2_MULTITAP
    if (!s_portas_vistas) {
        mtapPortOpen(0);
        s_portas_vistas = 1;
    }
#endif
}

static void AbrirPortas(void)
{
#ifdef PS2_MULTITAP
    /* o multitap na porta 1 (o libmtap com o XMTAPMAN do main): as entradas B, C e D */
    Lut_MultitapPorta();
    s_multitap = mtapGetConnection(0) == 1;
#endif
    for (int i = 0; i < s_n; i++) {
        Lutador *l = &s_l[i];
        if (l->origem != LUT_LOCAL) continue;
        l->porta = s_multitap ? 0 : (i == 1 ? 1 : 0);
        l->slot = s_multitap ? i : 0;
        Abrir(l->porta, l->slot, i);
    }
}

int Lut_Ligar(int n)
{
    if (n < 0 || n > LUT_MAX) return 0;
    for (int i = 0; i < LUT_MAX; i++) {
        if (s_l[i].ativo && s_l[i].ent >= 0) Ent_Apagar(s_l[i].ent);
        memset(&s_l[i], 0, sizeof s_l[i]);
    }
    s_n = n;
    for (int i = 0; i < n; i++) Zerar(&s_l[i], i);
    if (n > 0) AbrirPortas();
    return 1;
}

int Lut_Quantos(void) { return s_n; }

Lutador *Lut_Pegar(int i) { return i >= 0 && i < s_n && s_l[i].ativo ? &s_l[i] : 0; }

int Lut_Corpo(int i, int ator)
{
    Lutador *l = Lut_Pegar(i);
    if (!l) return 0;
    if (l->ent >= 0) {
        Ent_Apagar(l->ent);
        l->ent = -1;
    }
    if (ator < 0) return i == 0; /* o corpo do jogador: só o 1º */
    if (!Ator_Valido(ator)) return 0;
    int e = Ent_Criar(ENT_LUTADOR, (float)l->x * 0.001f, (float)l->y * 0.001f, (float)l->z * 0.001f, -1);
    if (e < 0) return 0;
    Ent_Ator(e, ator);
    l->ent = e;
    return 1;
}

void Lut_Plano(int ligado, int z)
{
    s_plano_ligado = ligado;
    s_plano_z = z;
}

void Lut_Arena(int xmin, int xmax, int chao)
{
    s_xmin = xmin < xmax ? xmin : xmax;
    s_xmax = xmin < xmax ? xmax : xmin;
    s_chao = chao;
}

void Lut_ArenaInfo(int *xmin, int *xmax, int *chao)
{
    if (xmin) *xmin = s_xmin;
    if (xmax) *xmax = s_xmax;
    if (chao) *chao = s_chao;
}

int Lut_Plataforma(int x0, int x1, int y)
{
    if (s_n_plat >= LUT_PLATAFORMAS) return -1;
    LutPlataforma *p = &s_plat[s_n_plat];
    p->x0 = x0 < x1 ? x0 : x1;
    p->x1 = x0 < x1 ? x1 : x0;
    p->y = y;
    return s_n_plat++;
}

void Lut_PlataformasLimpar(void) { s_n_plat = 0; }

int Lut_Plataformas(const LutPlataforma **p)
{
    if (p) *p = s_plat;
    return s_n_plat;
}

int Lut_ChaoEm(int x, int y0, int y1, int descendo, int *qual)
{
    int h = s_chao, q = -1;
    if (!descendo)
        for (int k = 0; k < s_n_plat; k++) {
            const LutPlataforma *p = &s_plat[k];
            /* cruzou o topo vindo de cima (ou já estava nele) neste quadro */
            if (x >= p->x0 && x <= p->x1 && y0 >= p->y && y1 <= p->y && p->y > h) {
                h = p->y;
                q = k;
            }
        }
    if (qual) *qual = q;
    return h;
}

/* ------------------------------------------------------------------ a entrada */

void Lut_Entrada(u32 botoes_porta1)
{
    static int quadro;
    /* o multitap pode ser ligado com o jogo rodando: confere a cada segundo */
    if (s_n > 0 && ++quadro % 60 == 0) AbrirPortas();
    for (int i = 0; i < s_n; i++) {
        Lutador *l = &s_l[i];
        l->botoes_ant = l->botoes;
        if (l->origem != LUT_LOCAL) {
            l->botoes = l->prox; /* o script ou a rede deu no quadro anterior */
            continue;
        }
        if (l->porta == 0 && l->slot == 0) {
            l->botoes = Lut_DePad(botoes_porta1);
            continue;
        }
        u16 b = 0;
        if (s_aberta[l->porta][l->slot]) {
            struct padButtonStatus st;
            int e = padGetState(l->porta, l->slot);
            if ((e == PAD_STATE_STABLE || e == PAD_STATE_FINDCTP1) && padRead(l->porta, l->slot, &st) != 0) b = Lut_DePad(0xFFFF ^ st.btns);
        }
        l->botoes = b;
    }
}

u16 Lut_Botoes(int i) { return i >= 0 && i < s_n ? s_l[i].botoes : 0; }

void Lut_PorBotoes(int i, u16 b)
{
    if (i >= 0 && i < s_n) s_l[i].botoes = b;
}

void Lut_Proximos(int i, int origem, u16 b)
{
    if (i < 0 || i >= s_n) return;
    s_l[i].origem = origem;
    s_l[i].prox = b;
}

void Lut_Portas(int *multitap, int *abertas)
{
    int n = 0;
    for (int p = 0; p < 2; p++)
        for (int s = 0; s < 4; s++) n += s_aberta[p][s];
    if (multitap) *multitap = s_multitap;
    if (abertas) *abertas = n + 1; /* + a porta 1 do jogador */
}

/* ------------------------------------------------------------------ o quadro */

static int Dir(u16 b) { return ((b & LB_DIR) ? 1 : 0) - ((b & LB_ESQ) ? 1 : 0); }

/* a física da engine em inteiros (a mesma conta do gate em Python, ver tools/verify/ps2.py: _lutador_referencia) */
static void Fisica(Lutador *l)
{
    u16 b = l->botoes, novo = (u16)(b & ~l->botoes_ant);
    int d = Dir(b);
    if (l->no_chao) {
        l->vx = d * l->vel;
        if ((novo & LB_PULO) && (b & LB_BAIXO) && l->plataforma >= 0) {
            /* baixo + X em cima da plataforma: desce atravessando */
            l->desce = LUT_DESCE;
            l->no_chao = 0;
            l->plataforma = -1;
            l->vy = 0;
        } else if (novo & LB_PULO) {
            l->vy = l->pulo;
            l->no_chao = 0;
            l->plataforma = -1;
        }
    } else
        l->vx = d * (l->vel * 3 / 4);
    if (d) l->lado = d;
    int y0 = l->y;
    if (!l->no_chao) l->vy -= l->grav;
    l->x += l->vx + l->ex;
    l->y += l->vy;
    if (l->x < s_xmin) l->x = s_xmin;
    if (l->x > s_xmax) l->x = s_xmax;
    if (l->no_chao && l->plataforma >= 0) {
        /* andou para fora da plataforma: cai */
        const LutPlataforma *p = &s_plat[l->plataforma];
        if (l->x < p->x0 || l->x > p->x1) {
            l->no_chao = 0;
            l->plataforma = -1;
        }
    }
    if (!l->no_chao && l->vy <= 0) {
        int q, h = Lut_ChaoEm(l->x, y0, l->y, l->desce > 0, &q);
        if (l->y <= h) {
            l->y = h;
            l->vy = 0;
            l->no_chao = 1;
            l->plataforma = q;
        }
    }
    if (l->desce > 0) l->desce--;
    /* o empurrão: o atrito come no chão */
    if (l->no_chao) {
        if (l->ex > l->atrito) l->ex -= l->atrito;
        else if (l->ex < -l->atrito) l->ex += l->atrito;
        else l->ex = 0;
    }
}

void Lut_Empurrar(int i, int dvx, int dvy)
{
    Lutador *l = Lut_Pegar(i);
    if (!l) return;
    if (l->fisica) l->ex += dvx;
    else l->vx += dvx;
    l->vy += dvy;
    if (dvy > 0) {
        l->no_chao = 0;
        l->plataforma = -1;
    }
}

void Lut_Passo(float *jogador_xyz)
{
    for (int i = 0; i < s_n; i++) {
        Lutador *l = &s_l[i];
        if (!l->ativo) continue;
        if (l->hitstop > 0) {
            l->hitstop--; /* congelado: nem a física nem o quadro do clipe andam */
        } else {
            if (l->fisica) Fisica(l);
            if (!l->clipe_dado) l->quadro++; /* o quadro que o script deu é o que aparece neste quadro */
        }
        l->clipe_dado = 0;
        if (s_plano_ligado) l->z = s_plano_z; /* o 2.5D: ninguém sai do plano */
        Entidade *e = l->ent >= 0 ? Ent_Pegar(l->ent) : 0;
        if (e) {
            e->pos[0] = (float)l->x * 0.001f;
            e->pos[1] = (float)l->y * 0.001f;
            e->pos[2] = (float)l->z * 0.001f;
            e->yaw = l->lado > 0 ? 1.5707963f : -1.5707963f; /* virar de lado: na hora, sem misturar o clipe */
            e->estado = l->no_chao && l->vx != 0 ? EST_PATRULHA : EST_PARADO;
            e->estado_antes = -1;
            e->clipe_fixo = l->clipe;
            e->quadro_fixo = (float)l->quadro * 0.5f; /* os clipes são amostrados a 30 quadros por segundo */
        }
        if (i == 0 && jogador_xyz) {
            jogador_xyz[0] = (float)l->x * 0.001f;
            jogador_xyz[1] = (float)l->y * 0.001f;
            jogador_xyz[2] = (float)l->z * 0.001f;
        }
    }
    /* a câmera lateral da luta (E2) enquadra os pés de todos */
    if (Camera_LutaLigada()) {
        float pes[LUT_MAX][3];
        int n = 0;
        for (int i = 0; i < s_n; i++)
            if (s_l[i].ativo) {
                pes[n][0] = (float)s_l[i].x * 0.001f;
                pes[n][1] = (float)s_l[i].y * 0.001f;
                pes[n][2] = (float)s_l[i].z * 0.001f;
                n++;
            }
        Camera_LutaAlvos((const float(*)[3])pes, n);
    }
}

int Lut_Clipe(int i, int clipe, int quadro)
{
    Lutador *l = Lut_Pegar(i);
    if (!l) return 0;
    if (clipe >= 0) {
        const Entidade *e = l->ent >= 0 ? Ent_Pegar(l->ent) : 0;
        if (!e || e->ator < 0 || clipe >= g_AtoresIa[e->ator].p->clipes_n) return 0;
    }
    l->clipe = clipe;
    l->quadro = quadro;
    l->clipe_dado = 1;
    return 1;
}

int Lut_ClipePorNome(int i, const char *nome)
{
    Lutador *l = Lut_Pegar(i);
    const Entidade *e = l && l->ent >= 0 ? Ent_Pegar(l->ent) : 0;
    if (!e || e->ator < 0 || !nome) return -1;
    const PersIa *p = g_AtoresIa[e->ator].p;
    for (int c = 0; c < p->clipes_n; c++)
        if (p->clipes[c].nome && strcmp(p->clipes[c].nome, nome) == 0) return c;
    return -1;
}

static u32 Fnv(u32 h, int v)
{
    u32 u = (u32)v;
    for (int k = 0; k < 4; k++) h = (h ^ ((u >> (8 * k)) & 0xFFu)) * 16777619u;
    return h;
}

u32 Lut_Soma(void)
{
    u32 h = 2166136261u;
    h = Fnv(h, s_n);
    for (int i = 0; i < s_n; i++) {
        const Lutador *l = &s_l[i];
        const int v[] = { l->ativo, l->botoes, l->botoes_ant, l->x, l->y, l->z, l->vx, l->vy, l->ex, l->atrito, l->lado, l->no_chao, l->plataforma,
                          l->desce, l->hitstop, l->fisica, l->vel, l->pulo, l->grav, l->clipe, l->quadro };
        for (unsigned k = 0; k < sizeof v / sizeof v[0]; k++) h = Fnv(h, v[k]);
    }
    return h;
}

/* ------------------------------------------------------------------ LUTADORTEST */

/* o roteiro do teste: cada lutador aperta o que a tabela diz entre os quadros dados (o gate refaz em Python) */
static u16 Roteiro(int i, int q)
{
    switch (i) {
    case 0: /* anda para a direita, pula por baixo da plataforma e fica em cima; depois baixo + X e desce */
        if (q < 40) return LB_DIR;
        if (q >= 40 && q < 42) return LB_PULO;
        if (q >= 120 && q < 122) return LB_BAIXO | LB_PULO;
        return 0;
    case 1: /* anda para a esquerda até o limite da arena */
        return q < 200 ? LB_ESQ : 0;
    case 2: /* pula parado duas vezes (o 2º aperto no ar não pula) */
        return (q >= 10 && q < 12) || (q >= 30 && q < 32) ? LB_PULO : 0;
    default: /* pula andando para a esquerda e passa por cima da plataforma */
        if (q >= 5 && q < 7) return LB_PULO | LB_ESQ;
        return q < 60 ? LB_ESQ : 0;
    }
}

static u32 RodarTeste(char *linha, int max, int quadros)
{
    /* (sem abrir as portas do controle: os botões vêm do roteiro) */
    for (int i = 0; i < LUT_MAX; i++) memset(&s_l[i], 0, sizeof s_l[i]);
    s_n = 4;
    for (int i = 0; i < 4; i++) {
        Zerar(&s_l[i], i);
        s_l[i].origem = LUT_SCRIPT;
    }
    Lut_Arena(-3000, 3000, 0);
    Lut_PlataformasLimpar();
    Lut_Plataforma(-500, 500, 400);
    s_l[0].x = -2000;
    s_l[1].x = 1000;
    s_l[2].x = 2000;
    s_l[3].x = 600;
    for (int q = 0; q < quadros; q++) {
        for (int i = 0; i < 4; i++) {
            s_l[i].botoes_ant = s_l[i].botoes;
            s_l[i].botoes = Roteiro(i, q);
        }
        Lut_Passo(0);
    }
    int n = 0;
    for (int i = 0; i < 4 && n < max; i++)
        n += snprintf(linha + n, (size_t)(max - n), "%s%d,%d,%d,%d,%d,%d,%d", i ? " " : "", s_l[i].x, s_l[i].y, s_l[i].vx, s_l[i].vy, s_l[i].lado,
                      s_l[i].no_chao, s_l[i].plataforma);
    return Lut_Soma();
}

int Lut_Teste(char *msg, int max)
{
    /* guarda o estado do jogo (o teste roda antes do jogo começar, mas não pode deixar nada ligado) */
    char a[200], b[200];
    u32 s1 = RodarTeste(a, sizeof a, 240);
    int topo = 0;
    {
        /* o lutador 0 em cima da plataforma no quadro 100 (antes do baixo + X) */
        char t[200];
        RodarTeste(t, sizeof t, 100);
        topo = s_l[0].y == 400 && s_l[0].no_chao && s_l[0].plataforma == 0;
    }
    u32 s2 = RodarTeste(b, sizeof b, 240);
    /* os bits do controle no formato do ESPEC e de volta */
    u32 pads = PAD_LEFT | PAD_SQUARE | PAD_CROSS | PAD_R1 | PAD_START;
    u16 e = Lut_DePad(pads);
    int bits_ok = e == (LB_ESQ | LB_ATQ | LB_PULO | LB_GUARDA | LB_START) && Lut_ParaPad(e) == pads && Lut_DePad(PAD_CIRCLE) == LB_ESP &&
                  Lut_DePad(PAD_TRIANGLE) == LB_HAB;
    Lut_Ligar(0);
    Lut_PlataformasLimpar();
    Lut_Arena(-8000, 8000, 0);
    int ok = s1 == s2 && strcmp(a, b) == 0 && topo && bits_ok;
    snprintf(msg, (size_t)max, "4 lutadores em 240 quadros: %s; soma %08X (2a rodada %08X); em cima da plataforma no quadro 100: %d; bits do ESPEC: %d",
             a, (unsigned)s1, (unsigned)s2, topo, bits_ok);
    return ok;
}

/* ------------------------------------------------------------------ LUTAPITEST (E4) */

/* o clipe de ataque do ator (o primeiro desses nomes; senão o 1º clipe) */
static int ClipeAtaque(int t)
{
    const PersIa *p = g_AtoresIa[t].p;
    static const char *const nomes[] = { "atirar", "atacar", "soco", "golpe", "attack", 0 };
    for (int k = 0; nomes[k]; k++)
        for (int c = 0; c < p->clipes_n; c++)
            if (p->clipes[c].nome && strcmp(p->clipes[c].nome, nomes[k]) == 0) return c;
    return 0;
}

/* a ponta do golpe: o osso que mais avança (o +z do ator, a frente dele) no quadro 6 (60 Hz) do clipe */
static int OssoPonta(int t, int c, float (*o)[12])
{
    Ator_Ossos(t, c, 3.0f, o);
    int melhor = 0;
    for (int k = 1; k < g_AtoresIa[t].p->ossos; k++)
        if (o[k][11] > o[melhor][11]) melhor = k;
    return melhor;
}

static u32 FnvBytes(u32 h, const void *d, int n)
{
    const unsigned char *b = (const unsigned char *)d;
    for (int k = 0; k < n; k++) h = (h ^ b[k]) * 16777619u;
    return h;
}

/* 2 lutadores com o corpo do ator t, frente a frente, sem a física (como o combate do script) */
static void DoisLutadores(int t, int x0, int x1)
{
    Lut_Ligar(0);
    s_n = 2;
    for (int i = 0; i < 2; i++) {
        Zerar(&s_l[i], i);
        s_l[i].origem = LUT_SCRIPT;
        s_l[i].fisica = 0;
        Lut_Corpo(i, t);
    }
    s_l[0].x = x0;
    s_l[0].lado = 1;
    s_l[1].x = x1;
    s_l[1].lado = -1;
}

int Lut_TesteApi(char *msg, int max)
{
    int t = -1;
    for (int k = 0; k < g_AtoresIaCount && k < ATORES_MAX && t < 0; k++)
        if (Ator_Valido(k)) t = k;
    if (t < 0) {
        snprintf(msg, (size_t)max, "o jogo nao tem atores (atores.json): o golpe no quadro exato precisa de um corpo com ossos");
        return -1;
    }
    static float o[PERS_MAX_OSSOS][12] __attribute__((aligned(16)));
    int c = ClipeAtaque(t), osso = OssoPonta(t, c, o);
    u32 hash[2] = { 0, 0 };
    int primeiro[2] = { -1, -1 }, exato = 1, ok_ent = 1;
    for (int r = 0; r < 2; r++) {
        DoisLutadores(t, -500, 500);
        Entidade *a = Ent_Pegar(s_l[0].ent), *b = Ent_Pegar(s_l[1].ent);
        if (!a || !b || !Ent_Hitbox(s_l[0].ent, "ponta", 0, 0, 0, 0.12f, 1) || !Ent_Hitbox(s_l[1].ent, "corpo", 0, 0, 0, 0.30f, 1)) {
            ok_ent = 0;
            break;
        }
        a->hb[0].osso = osso;
        /* onde a ponta fica no quadro 6: o corpo do alvo 0,35 m adiante dela, na mesma altura (0,35 < 0,12 + 0,30) */
        Lut_Clipe(0, c, 6);
        Lut_Passo(0);
        float p6[3];
        Ent_PosHitbox(s_l[0].ent, 0, p6);
        s_l[1].x = (int)((p6[0] + 0.35f) * 1000.0f);
        /* na mesma altura e na mesma profundidade da ponta (o alvo olha para -x: o d[0] dele vai para o z do mundo) */
        b->hb[0].d[1] = p6[1];
        b->hb[0].d[0] = p6[2];
        hash[r] = 2166136261u;
        for (int q = 0; q <= 12; q++) {
            Lut_Clipe(0, c, q);
            Lut_Passo(0);
            float p[3], alvo[3];
            Ent_PosHitbox(s_l[0].ent, 0, p);
            Ent_PosHitbox(s_l[1].ent, 0, alvo);
            hash[r] = FnvBytes(hash[r], p, sizeof p);
            float dx = p[0] - alvo[0], dy = p[1] - alvo[1], dz = p[2] - alvo[2];
            int ativo = q >= 6 && q <= 8; /* o golpe: startup 6, ativo 3 */
            if (ativo && dx * dx + dy * dy + dz * dz <= 0.42f * 0.42f && primeiro[r] < 0) primeiro[r] = q;
            if (q == 6) {
                /* a ponta é a do osso no quadro 6 do clipe (o tempo 3,0 nos clipes de 30 por segundo), virada e no lugar */
                Ator_Ossos(t, c, 3.0f, o);
                float lx = o[osso][3], ly = o[osso][7], lz = o[osso][11];
                float s = sinf(a->yaw), co = cosf(a->yaw);
                float esp[3] = { a->pos[0] + lx * co + lz * s, a->pos[1] + ly, a->pos[2] - lx * s + lz * co };
                exato &= memcmp(esp, p, sizeof esp) == 0;
            }
        }
    }
    /* o hitstop segura o quadro do clipe; sem o script dar o quadro, ele anda sozinho */
    int seg[5] = { 0 };
    if (ok_ent) {
        Lut_Clipe(0, c, 6);
        Lut_Passo(0);
        s_l[0].hitstop = 3;
        for (int k = 0; k < 4; k++) {
            Lut_Passo(0);
            seg[k] = s_l[0].quadro;
        }
        seg[4] = s_l[0].hitstop;
    }
    int hitstop_ok = seg[0] == 6 && seg[1] == 6 && seg[2] == 6 && seg[3] == 7 && seg[4] == 0;
    /* virar: o giro troca no mesmo quadro, sem a troca suave do clipe */
    int virou = 0;
    if (ok_ent) {
        s_l[0].lado = -1;
        Lut_Passo(0);
        const Entidade *a = Ent_Pegar(s_l[0].ent);
        virou = a && a->yaw == -1.5707963f && a->estado_antes == -1 && a->clipe_fixo == c;
    }
    /* o empurrão com a física da engine: 80 mm/quadro que o atrito (8) come no chão: anda 440 mm e para */
    int andou = 0, parou = 0;
    if (ok_ent) {
        s_l[1].fisica = 1;
        s_l[1].botoes = s_l[1].botoes_ant = 0;
        int x0 = s_l[1].x;
        Lut_Empurrar(1, 80, 0);
        for (int k = 0; k < 15; k++) Lut_Passo(0);
        andou = s_l[1].x - x0;
        parou = s_l[1].ex == 0;
    }
    Lut_Ligar(0);
    const char *nc = g_AtoresIa[t].p->clipes[c].nome;
    int ok = ok_ent && primeiro[0] == 6 && primeiro[1] == 6 && hash[0] == hash[1] && exato && hitstop_ok && virou && andou == 440 && parou;
    snprintf(msg, (size_t)max, "ator %s clipe %s osso %d: acertou no quadro %d e %d; ponta=osso %d; 2 rodadas iguais %d (%08X); hitstop %d%d%d%d; virou %d; empurrao %d mm parou %d",
             g_AtoresIa[t].nome ? g_AtoresIa[t].nome : "?", nc ? nc : "?", osso, primeiro[0], primeiro[1], exato, hash[0] == hash[1], (unsigned)hash[0],
             seg[0], seg[1], seg[2], seg[3], virou, andou, parou);
    return ok;
}

/* ------------------------------------------------------------------ E2: os lutadores na tela */

static int s_tela_quadros, s_tela_fora, s_tela_px, s_tela_py;

void Lut_ContarTela(const float *world_view, const float *view_screen)
{
    if (s_n <= 0) return;
    MATRIX id, ls;
    matrix_unit(id);
    create_local_screen(ls, id, (float *)world_view, (float *)view_screen);
    int fora = 0;
    for (int i = 0; i < s_n; i++) {
        if (!s_l[i].ativo) continue;
        for (int a = 0; a < 2; a++) {
            VECTOR v = { (float)s_l[i].x * 0.001f, (float)s_l[i].y * 0.001f + (a ? 1.9f : 0.0f), (float)s_l[i].z * 0.001f, 1.0f }, h;
            vector_apply(h, v, ls);
            if (h[3] <= 0.0f) {
                fora = 1;
                continue;
            }
            /* os pixels a partir do meio da tela (a escala da VU1, 2048) */
            int px = (int)fabsf(h[0] / h[3] * 2048.0f), py = (int)fabsf(h[1] / h[3] * 2048.0f);
            if (px > s_tela_px) s_tela_px = px;
            if (py > s_tela_py) s_tela_py = py;
            fora |= px > 320 || py > 224;
        }
    }
    s_tela_quadros++;
    s_tela_fora += fora;
}

void Lut_Tela(int *quadros, int *fora, int *pior_x, int *pior_y)
{
    *quadros = s_tela_quadros;
    *fora = s_tela_fora;
    *pior_x = s_tela_px;
    *pior_y = s_tela_py;
}

void Lut_TelaZerar(void) { s_tela_quadros = s_tela_fora = s_tela_px = s_tela_py = 0; }

/* ------------------------------------------------------------------ MULTITAP (E3, o build MULTITAP=sim) */

void Lut_MultitapAbrir(void)
{
#ifdef PS2_MULTITAP
    Lut_MultitapPorta();
    for (int slot = 1; slot < 4; slot++) Abrir(0, slot, slot);
#endif
}

int Lut_TesteMultitap(char *msg, int max)
{
#ifdef PS2_MULTITAP
    int ligado = mtapGetConnection(0) == 1, prontos = 0, est[4];
    for (int slot = 0; slot < 4; slot++) {
        est[slot] = slot == 0 || s_aberta[0][slot] ? padGetState(0, slot) : -1;
        prontos += est[slot] == PAD_STATE_STABLE || est[slot] == PAD_STATE_FINDCTP1;
    }
    snprintf(msg, (size_t)max, "multitap na porta 1: %s; entradas A a D prontas: %d de 4 (estados %d, %d, %d, %d)", ligado ? "achado" : "nao achado", prontos, est[0], est[1],
             est[2], est[3]);
    return ligado && prontos == 4 ? 1 : 0;
#else
    snprintf(msg, (size_t)max, "o build nao tem o multitap (MULTITAP=sim, o \"multitap\" do projeto)");
    return -1;
#endif
}
