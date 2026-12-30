#include "controle.h"

#include <stdio.h>
#include <string.h>
#include <libpad.h>

/* ------------------------------------------------------------------ a vibração (a mistura com tempo) */

#define VIB_PEDIDOS 8
static struct {
    int pequeno, forca, grande; /* quadros que faltam do motor pequeno, a força e os quadros do grande */
} s_vib[VIB_PEDIDOS];

static int s_vib_ligada = 1;

void Controle_Vibrar(int quadros_pequeno, int forca_grande, int quadros_grande)
{
    if (!s_vib_ligada) return;
    if (forca_grande < 0) forca_grande = 0;
    if (forca_grande > 255) forca_grande = 255;
    int k = 0;
    for (int i = 1; i < VIB_PEDIDOS; i++) /* um lugar livre ou o que acaba primeiro */
        if (s_vib[i].pequeno + s_vib[i].grande < s_vib[k].pequeno + s_vib[k].grande) k = i;
    s_vib[k].pequeno = quadros_pequeno > 0 ? quadros_pequeno : 0;
    s_vib[k].forca = forca_grande;
    s_vib[k].grande = quadros_grande > 0 ? quadros_grande : 0;
}

static void Controle_Motores(int *pequeno, int *grande)
{
    *pequeno = *grande = 0;
    for (int i = 0; i < VIB_PEDIDOS; i++) {
        if (s_vib[i].pequeno > 0) *pequeno = 1;
        if (s_vib[i].grande > 0 && s_vib[i].forca > *grande) *grande = s_vib[i].forca;
    }
}

/* um quadro a menos em cada pedido */
static void VibrarPasso(void)
{
    for (int i = 0; i < VIB_PEDIDOS; i++) {
        if (s_vib[i].pequeno > 0) s_vib[i].pequeno--;
        if (s_vib[i].grande > 0) s_vib[i].grande--;
    }
}

/* ------------------------------------------------------------------ a leitura */

/* os 12 bytes de pressão do libpad, na ordem do ControleEstado; sem o modo de pressão, 255 no botão apertado */
static void Pressoes(const struct padButtonStatus *b, int com_pressao, u32 botoes, unsigned char *p)
{
    static const u32 bit[CTRL_PRESSOES] = { PAD_RIGHT, PAD_LEFT, PAD_UP, PAD_DOWN, PAD_TRIANGLE, PAD_CIRCLE, PAD_CROSS, PAD_SQUARE, PAD_L1, PAD_R1, PAD_L2, PAD_R2 };
    if (com_pressao) {
        const unsigned char v[CTRL_PRESSOES] = { b->right_p, b->left_p, b->up_p, b->down_p, b->triangle_p, b->circle_p, b->cross_p, b->square_p,
                                                 b->l1_p, b->r1_p, b->l2_p, b->r2_p };
        memcpy(p, v, CTRL_PRESSOES);
    } else
        for (int i = 0; i < CTRL_PRESSOES; i++) p[i] = (botoes & bit[i]) ? 255 : 0;
}

static float Eixo(unsigned char v)
{
    float f = ((float)v - 127.5f) / 127.5f;
    if (f > -0.12f && f < 0.12f) f = 0.0f; /* a zona morta do meio */
    return f < -1.0f ? -1.0f : (f > 1.0f ? 1.0f : f);
}

/* ------------------------------------------------------------------ a configuração (um passo por quadro) */

enum { C_ESPERA, C_MODO, C_MODO_ESPERA, C_PRESSAO_ESPERA, C_MOTORES, C_MOTORES_ESPERA, C_PRONTA };
static int s_etapa, s_quadros, s_modo, s_pressao, s_motores, s_mot_ant[2] = { -1, -1 };
static char s_act[6] __attribute__((aligned(64)));

static int Pronto(void)
{
    int st = padGetState(0, 0);
    return (st == PAD_STATE_STABLE || st == PAD_STATE_FINDCTP1) && padGetReqState(0, 0) != PAD_RSTAT_BUSY;
}

static void Configurar(void)
{
    if (s_etapa == C_PRONTA) return;
    if (++s_quadros > 240) { /* 4 s: fica com o que deu */
        s_etapa = C_PRONTA;
        return;
    }
    if (!Pronto()) return;
    switch (s_etapa) {
    case C_ESPERA:
        s_etapa = C_MODO;
        break;
    case C_MODO: {
        /* o controle tem o modo DualShock (o tipo 7 na tabela de modos)? */
        int n = padInfoMode(0, 0, PAD_MODETABLE, -1), tem = 0;
        for (int i = 0; i < n; i++)
            if (padInfoMode(0, 0, PAD_MODETABLE, i) == PAD_TYPE_DUALSHOCK) tem = 1;
        if (!tem) {
            s_etapa = C_PRONTA; /* digital: sem pressão e sem motores */
            break;
        }
        padSetMainMode(0, 0, PAD_MMODE_DUALSHOCK, PAD_MMODE_LOCK);
        s_etapa = C_MODO_ESPERA;
        break;
    }
    case C_MODO_ESPERA:
        s_modo = padInfoMode(0, 0, PAD_MODECURID, 0) == PAD_TYPE_DUALSHOCK;
        if (padInfoPressMode(0, 0) == 1) {
            padEnterPressMode(0, 0);
            s_etapa = C_PRESSAO_ESPERA;
        } else
            s_etapa = C_MOTORES;
        break;
    case C_PRESSAO_ESPERA:
        s_pressao = 1;
        s_etapa = C_MOTORES;
        break;
    case C_MOTORES:
        if (padInfoAct(0, 0, -1, 0) > 0) {
            /* o motor pequeno no byte 0 do padSetActDirect, o grande no 1; os outros desligados */
            s_act[0] = 0;
            s_act[1] = 1;
            memset(s_act + 2, 0xFF, 4);
            padSetActAlign(0, 0, s_act);
            s_etapa = C_MOTORES_ESPERA;
        } else
            s_etapa = C_PRONTA;
        break;
    case C_MOTORES_ESPERA:
        s_motores = 1;
        s_etapa = C_PRONTA;
        break;
    }
}

int Controle_Passo(ControleEstado *e)
{
    memset(e, 0, sizeof *e);
    Configurar();
    VibrarPasso();
    struct padButtonStatus b;
    int st = padGetState(0, 0);
    if ((st != PAD_STATE_STABLE && st != PAD_STATE_FINDCTP1) || padRead(0, 0, &b) == 0) return 0;
    e->botoes = 0xFFFF ^ b.btns;
    Pressoes(&b, s_pressao, e->botoes, e->pressao);
    if (s_modo) {
        e->lx = Eixo(b.ljoy_h);
        e->ly = Eixo(b.ljoy_v);
        e->rx = Eixo(b.rjoy_h);
        e->ry = Eixo(b.rjoy_v);
    }
    if (s_motores) {
        int p, g;
        Controle_Motores(&p, &g);
        if (p != s_mot_ant[0] || g != s_mot_ant[1]) { /* um pedido ao IOP só quando muda */
            s_act[0] = (char)p;
            s_act[1] = (char)g;
            memset(s_act + 2, 0, 4);
            padSetActDirect(0, 0, s_act);
            s_mot_ant[0] = p;
            s_mot_ant[1] = g;
        }
    }
    return 1;
}
