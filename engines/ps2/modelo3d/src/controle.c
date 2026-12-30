#include "controle.h"

#include <stdio.h>
#include <string.h>
#include <math.h>
#include <libpad.h>

/* ------------------------------------------------------------------ a vibração (a mistura com tempo) */

#define VIB_PEDIDOS 8
static struct {
    int pequeno, forca, grande; /* quadros que faltam do motor pequeno, a força e os quadros do grande */
    int total, sobe, desce;     /* F35: o envelope do grande (quadros): sobe de 0 à força, fica e desce a 0 no fim */
} s_vib[VIB_PEDIDOS];

static int s_vib_ligada = 1;

/* P00 item 1 (21/11, o porte do HL2): o controle nunca fica vibrando sem parar (aconteceu ao levar dano): cada disparo dura
 * no máximo 2 s, e o pedido de parar (tudo 0) ou a vibração desligada zeram todos os pedidos */
#define VIB_MAX_QUADROS 120
void Controle_VibrarParar(void) { memset(s_vib, 0, sizeof s_vib); }

void Controle_VibracaoLigada(int ligada)
{
    s_vib_ligada = ligada ? 1 : 0;
    if (!s_vib_ligada) Controle_VibrarParar();
}

void Controle_Vibrar(int quadros_pequeno, int forca_grande, int quadros_grande) { Controle_VibrarEnvelope(quadros_pequeno, forca_grande, quadros_grande, 0, 0); }

void Controle_VibrarEnvelope(int quadros_pequeno, int forca_grande, int quadros_grande, int sobe, int desce)
{
    if (!s_vib_ligada) return;
    if (quadros_pequeno <= 0 && (forca_grande <= 0 || quadros_grande <= 0)) {
        Controle_VibrarParar();
        return;
    }
    if (quadros_pequeno > VIB_MAX_QUADROS) quadros_pequeno = VIB_MAX_QUADROS;
    if (quadros_grande > VIB_MAX_QUADROS) quadros_grande = VIB_MAX_QUADROS;
    if (forca_grande < 0) forca_grande = 0;
    if (forca_grande > 255) forca_grande = 255;
    int k = 0;
    for (int i = 1; i < VIB_PEDIDOS; i++) /* um lugar livre ou o que acaba primeiro */
        if (s_vib[i].pequeno + s_vib[i].grande < s_vib[k].pequeno + s_vib[k].grande) k = i;
    s_vib[k].pequeno = quadros_pequeno > 0 ? quadros_pequeno : 0;
    s_vib[k].forca = forca_grande;
    s_vib[k].grande = s_vib[k].total = quadros_grande > 0 ? quadros_grande : 0;
    s_vib[k].sobe = sobe > 0 ? sobe : 0;
    s_vib[k].desce = desce > 0 ? desce : 0;
}

static void Controle_Motores(int *pequeno, int *grande)
{
    *pequeno = *grande = 0;
    for (int i = 0; i < VIB_PEDIDOS; i++) {
        if (s_vib[i].pequeno > 0) *pequeno = 1;
        if (s_vib[i].grande <= 0) continue;
        /* F35: a força pelo envelope (o tempo andado e o que falta, em quadros inteiros: sem float no laço) */
        int f = s_vib[i].forca, andou = s_vib[i].total - s_vib[i].grande;
        if (s_vib[i].sobe > 0 && andou < s_vib[i].sobe) f = f * (andou + 1) / (s_vib[i].sobe + 1);
        if (s_vib[i].desce > 0 && s_vib[i].grande <= s_vib[i].desce) {
            int d = s_vib[i].forca * s_vib[i].grande / (s_vib[i].desce + 1);
            if (d < f) f = d;
        }
        if (f > *grande) *grande = f;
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

/*
 * P29 (14/11/2026): a zona morta radial de um direcional (a mesma ideia do PS1, input_map.c). Antes cada eixo zerava sozinho
 * (o Eixo): na diagonal fraca um zerava e o outro não, e o andar colava nos eixos. Agora: dentro do círculo de raio 0,12
 * os dois zeram; fora, a força vai de 0 na borda a 1 no fim do curso, s = (|v| - 0,12) / 0,88, e cada eixo leva a sua parte
 * pelo eixo maior (v * s / max(|x|, |y|)): a direção fica a mesma e a diagonal toda inclinada continua 1 nos dois.
 */
#define CTRL_ZONA_MORTA 0.12f
static void Direcional(unsigned char h, unsigned char v, float *x, float *y)
{
    float fx = ((float)h - 127.5f) / 127.5f, fy = ((float)v - 127.5f) / 127.5f;
    fx = fx < -1.0f ? -1.0f : (fx > 1.0f ? 1.0f : fx);
    fy = fy < -1.0f ? -1.0f : (fy > 1.0f ? 1.0f : fy);
    float m = sqrtf(fx * fx + fy * fy);
    *x = *y = 0.0f;
    if (m <= CTRL_ZONA_MORTA) return;
    float s = (m - CTRL_ZONA_MORTA) / (1.0f - CTRL_ZONA_MORTA);
    if (s > 1.0f) s = 1.0f;
    float ax = fx < 0.0f ? -fx : fx, ay = fy < 0.0f ? -fy : fy, n = ax > ay ? ax : ay;
    *x = fx * s / n;
    *y = fy * s / n;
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
        /* o pedido terminou (o Pronto garante que não está ocupado): ligado só se deu certo (o B4 da revisão da bancada) */
        s_pressao = padGetReqState(0, 0) == PAD_RSTAT_COMPLETE;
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
        s_motores = padGetReqState(0, 0) == PAD_RSTAT_COMPLETE; /* o mesmo cuidado (B4) */
        s_etapa = C_PRONTA;
        break;
    }
}

/* recomeça a configuração (um controle trocado na porta chega sem o modo DualShock e sem o mapa dos motores) */
void Controle_Reconfigurar(void)
{
    s_etapa = C_ESPERA;
    s_quadros = 0;
    s_modo = s_pressao = s_motores = 0;
    s_mot_ant[0] = s_mot_ant[1] = -1;
}

static unsigned char s_cru[4] = { 128, 128, 128, 128 };
static int s_leu;

int Controle_Cru(unsigned char cru[4])
{
    memcpy(cru, s_cru, 4);
    return s_leu;
}

int Controle_Info(int *modo, int *pressao, int *motores)
{
    *modo = s_modo;
    *pressao = s_pressao;
    *motores = s_motores;
    return s_etapa == C_PRONTA;
}

int Controle_Passo(ControleEstado *e)
{
    memset(e, 0, sizeof *e);
    Configurar();
    VibrarPasso();
    struct padButtonStatus b;
    int st = padGetState(0, 0);
    s_leu = 0;
    if ((st != PAD_STATE_STABLE && st != PAD_STATE_FINDCTP1) || padRead(0, 0, &b) == 0) return 0;
    s_leu = 1;
    s_cru[0] = b.ljoy_h;
    s_cru[1] = b.ljoy_v;
    s_cru[2] = b.rjoy_h;
    s_cru[3] = b.rjoy_v;
    e->botoes = 0xFFFF ^ b.btns;
    Pressoes(&b, s_pressao, e->botoes, e->pressao);
    if (s_modo) {
        Direcional(b.ljoy_h, b.ljoy_v, &e->lx, &e->ly); /* P29: a zona morta por direcional, radial */
        Direcional(b.rjoy_h, b.rjoy_v, &e->rx, &e->ry);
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

int Controle_Teste(char *msg, int max)
{
    /* a mistura: o pequeno por 10, o grande a 100 por 30 e o grande a 200 por 5: nos quadros 0..4 (200 e pequeno), 5..9
     * (100 e pequeno), 10..29 (100 sem o pequeno), 30 em diante (nada) */
    memset(s_vib, 0, sizeof s_vib);
    Controle_Vibrar(10, 0, 0);
    Controle_Vibrar(0, 100, 30);
    Controle_Vibrar(0, 200, 5);
    int erros = 0;
    for (int q = 0; q < 40; q++) {
        int p, g;
        Controle_Motores(&p, &g);
        int ep = q < 10, eg = q < 5 ? 200 : (q < 30 ? 100 : 0);
        if (p != ep || g != eg) erros++;
        VibrarPasso();
    }
    /* P00 item 1 (21/11): o disparo longo para em 2 s; o pedido de parar zera tudo na hora */
    Controle_Vibrar(1000, 255, 1000);
    for (int q = 0; q < VIB_MAX_QUADROS; q++) VibrarPasso();
    int p2, g2;
    Controle_Motores(&p2, &g2);
    if (p2 || g2) erros++;
    Controle_Vibrar(60, 200, 60);
    Controle_Vibrar(0, 0, 0);
    Controle_Motores(&p2, &g2);
    if (p2 || g2) erros++;
    /* F35: o envelope de 255 por 40 quadros, subindo 9 e descendo 9: começa baixo, chega a 255, nunca sobe na descida,
     * termina baixo e zera depois */
    Controle_VibrarEnvelope(0, 255, 40, 9, 9);
    int ant = -1, pico = 0, subiu_na_descida = 0, primeiro = 0, ultimo = 0;
    for (int q = 0; q < 42; q++) {
        Controle_Motores(&p2, &g2);
        if (q == 0) primeiro = g2;
        if (q == 39) ultimo = g2;
        if (g2 > pico) pico = g2;
        if (q > 31 && ant >= 0 && g2 > ant) subiu_na_descida = 1;
        ant = g2;
        VibrarPasso();
    }
    if (primeiro > 40 || pico != 255 || ultimo > 40 || subiu_na_descida || g2 != 0) erros++;
    /* a pressão: com o modo, os 12 bytes na ordem; sem, 255 no apertado */
    struct padButtonStatus b;
    memset(&b, 0, sizeof b);
    unsigned char *pb = &b.right_p;
    for (int i = 0; i < CTRL_PRESSOES; i++) pb[i] = (unsigned char)(10 + i);
    unsigned char p[CTRL_PRESSOES];
    Pressoes(&b, 1, 0, p);
    for (int i = 0; i < CTRL_PRESSOES; i++)
        if (p[i] != 10 + i) erros++;
    Pressoes(&b, 0, PAD_CROSS | PAD_L2, p);
    for (int i = 0; i < CTRL_PRESSOES; i++)
        if (p[i] != ((i == CTRL_P_X || i == CTRL_P_L2) ? 255 : 0)) erros++;
    /* o eixo: 0 no meio (a zona morta), -1 e 1 nas pontas */
    if (Eixo(128) != 0.0f || Eixo(0) != -1.0f || Eixo(255) != 1.0f) erros++;
    /* P29: o direcional radial: o centro com ruído dá 0; a diagonal fraca (140, 160) não cola num eixo (pelo Eixo, o x
     * de 0,098 zerava); a diagonal igual sai igual; a toda inclinada dá 1 nos dois */
    {
        float x, y;
        Direcional(138, 120, &x, &y);
        if (x != 0.0f || y != 0.0f) erros++;
        Direcional(140, 160, &x, &y);
        if (!(x > 0.0f && y > x)) erros++;
        Direcional(150, 150, &x, &y);
        if (!(x > 0.0f && x == y)) erros++;
        Direcional(255, 255, &x, &y);
        if (x != 1.0f || y != 1.0f) erros++;
    }
    memset(s_vib, 0, sizeof s_vib);
    snprintf(msg, (size_t)max, "a vibracao misturada quadro a quadro e a pressao dos 12 botoes (com e sem o modo de pressao): %d erro(s)", erros);
    return erros == 0;
}

/* HE18 (22/11): a curva do analógico (a da mira da primeira pessoa): 0 até a zona morta, depois subindo sem pular nem
 * voltar até 1 no fim do curso; o meio do caminho útil (h = 199: |v| = 0,561) dá 0,5. Sai a força em h = 199. 1 = certo. */
int Controle_TesteCurva(float *meio)
{
    int erros = 0;
    float x, y, antes = 0.0f;
    for (int h = 128; h <= 255; h++) {
        Direcional((unsigned char)h, 128, &x, &y);
        if (x < antes || x > 1.0f) erros++;
        /* dentro da zona morta (o eixo X abaixo de 0,12 com o Y quase no meio: o v = 128 dá 0,004) a força é 0 */
        if (((float)h - 127.5f) / 127.5f < CTRL_ZONA_MORTA - 0.002f && x != 0.0f) erros++;
        antes = x;
    }
    if (antes < 0.999f) erros++;
    Direcional(199, 128, meio, &y);
    if (fabsf(*meio - 0.5f) > 0.01f) erros++;
    return erros == 0;
}

/* ------------------------------------------------------------------ a troca de botões e o controle solto (07/11) */

static u32 s_troca[16]; /* o bit físico k vale s_troca[k] (0 = ele mesmo) */
static int s_troca_pronta, s_estava_ok;

static int Bit(u32 b)
{
    if (b == 0 || (b & (b - 1)) != 0 || b > 0x8000u) return -1; /* um bit só, dos 16 do controle */
    int k = 0;
    while (!(b & 1u)) {
        b >>= 1;
        k++;
    }
    return k;
}

void Controle_TrocaPadrao(void)
{
    for (int k = 0; k < 16; k++) s_troca[k] = 1u << k;
    s_troca_pronta = 1;
}

int Controle_Trocar(u32 de, u32 para)
{
    int a = Bit(de), b = Bit(para);
    if (a < 0 || b < 0) return 0;
    if (!s_troca_pronta) Controle_TrocaPadrao();
    /* quem hoje dá "de" e quem dá "para" trocam */
    int qa = -1, qb = -1;
    for (int k = 0; k < 16; k++) {
        if (s_troca[k] == de) qa = k;
        if (s_troca[k] == para) qb = k;
    }
    if (qa < 0 || qb < 0) return 0;
    s_troca[qa] = para;
    s_troca[qb] = de;
    return 1;
}

u32 Controle_Mapear(u32 botoes)
{
    if (!s_troca_pronta) return botoes;
    u32 r = 0;
    for (int k = 0; k < 16; k++)
        if (botoes & (1u << k)) r |= s_troca[k];
    return r | (botoes & 0xFFFF0000u);
}

int Controle_Soltou(int ok)
{
    int soltou = s_estava_ok && !ok;
    s_estava_ok = ok;
    return soltou;
}

int Controle_TesteTroca(char *msg, int max)
{
    int ok = 1;
    const char *falhou = "";
    Controle_TrocaPadrao();
    if (Controle_Mapear(PAD_CROSS | PAD_UP) != (PAD_CROSS | PAD_UP)) ok = 0, falhou = "padrao";
    if (ok && !Controle_Trocar(PAD_CROSS, PAD_CIRCLE)) ok = 0, falhou = "troca recusada";
    if (ok && (Controle_Mapear(PAD_CROSS) != PAD_CIRCLE || Controle_Mapear(PAD_CIRCLE) != PAD_CROSS || Controle_Mapear(PAD_UP) != PAD_UP))
        ok = 0, falhou = "troca";
    if (ok && Controle_Trocar(PAD_CROSS | PAD_SQUARE, PAD_CIRCLE)) ok = 0, falhou = "aceitou dois bits";
    Controle_TrocaPadrao();
    if (ok && Controle_Mapear(PAD_CIRCLE) != PAD_CIRCLE) ok = 0, falhou = "volta ao padrao";
    /* o solto: sem controle desde o começo não conta; pronto e depois sem: 1 só uma vez */
    s_estava_ok = 0;
    int a = Controle_Soltou(0), b = Controle_Soltou(1), c = Controle_Soltou(0), d = Controle_Soltou(0);
    if (ok && (a || b || !c || d)) ok = 0, falhou = "controle solto";
    s_estava_ok = 0;
    if (msg) snprintf(msg, (size_t)max, "X com bola trocados e de volta; solto so na transicao%s%s", ok ? "" : " falhou: ", falhou);
    return ok;
}
