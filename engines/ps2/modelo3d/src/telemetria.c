/* PRDS: a telemetria do jogo (ver telemetria.h). */
#include "telemetria.h"
#include "prds_agente.h"
#include <timer.h> /* cpu_ticks: o relógio do agente */

#include <kernel.h>
#include <stdio.h>
#include <string.h>

#ifndef JOGO_VERSAO
#define JOGO_VERSAO "" /* o Makefile passa o commit e a data (ES11) */
#endif

#define TICKS_MS 294912u     /* o relógio do EE: 294,912 MHz */
#define POS_CADA 6           /* a posição 10 vezes por segundo (a 60 quadros) */
#define LENTO_MS 20.0f
#define LENTO_INTERVALO 30   /* no máximo um "lento" a cada meio segundo */
#define QUEDA_M 1.5f
#define PRESO_QUADROS 90     /* 1,5 s pedindo para andar */
#define PRESO_M 0.10f
#define SALTO_M 3.0f

static TelemLog s_log;
static char s_sala[32];
static int s_tem_antes, s_ultimo_lento, s_caido, s_preso, s_pedindo;
static u32 s_ticks_antes;
static float s_ax, s_ay, s_az, s_px, s_pz; /* o quadro de antes; onde começou o pedido de andar */

static const char *Nome(const char *s)
{
    return s && *s ? s : "-";
}

/* ------------------------------------------------------------------ a volta à Central PRDS (ES16, pedido do usuário 19/11) */
#include <kernel.h>
#include <sifrpc.h>
#include <libpad.h>

#define VOLTA_QUADROS 120 /* SELECT + START seguros por 2 s */
static char s_central[160];
static int s_volta_auto = -1, s_volta_combo;
static TelemLog s_log_volta;

void Telem_CentralArg(int argc, char **argv, TelemLog log)
{
    s_log_volta = log;
    s_central[0] = 0;
    s_volta_auto = -1;
    for (int i = 1; i < argc; i++) {
        if (!argv[i]) continue;
        if (strncmp(argv[i], "CENTRAL=", 8) == 0) {
            strncpy(s_central, argv[i] + 8, sizeof s_central - 1);
            s_central[sizeof s_central - 1] = 0;
        } else if (strncmp(argv[i], "PRDS_VOLTA=", 11) == 0) {
            int q = 0;
            if (sscanf(argv[i] + 11, "%d", &q) == 1 && q > 0) s_volta_auto = q;
        }
    }
    if (s_central[0] && s_log_volta) s_log_volta("PS2ENGINE:CENTRALVOLTA aberto pela Central PRDS: SELECT + START por 2 s voltam ao menu dela");
}

int Telem_CentralQuadro(int quadro, u32 botoes)
{
    if (!s_central[0]) return 0;
    if ((botoes & (PAD_SELECT | PAD_START)) == (PAD_SELECT | PAD_START)) s_volta_combo++;
    else s_volta_combo = 0;
    int pedir = s_volta_combo >= VOLTA_QUADROS || (s_volta_auto > 0 && quadro >= s_volta_auto);
    if (!pedir) return 0;
    char l[220];
    snprintf(l, sizeof l, "PS2ENGINE:CENTRALVOLTA voltando a Central (%s) no quadro %d", s_volta_combo >= VOLTA_QUADROS ? "SELECT + START" : "o roteiro do gate", quadro);
    if (s_log_volta) s_log_volta(l);
    /* a BIOS carrega a Central de novo (o disco: cdrom0:\<o ID>;1); a Central zera o IOP e liga tudo do começo */
    static char volta[] = "VOLTOU";
    char *args[1] = { volta };
    SifExitRpc();
    LoadExecPS2(s_central, 1, args);
    return 1; /* só chega aqui se a BIOS recusou */
}

/* ------------------------------------------------------------------ a saída pela rede (ES16: aberto pela Central PRDS) */
#ifdef PS2_REDE
#include "rede.h"
#include <stdlib.h>
#include <ps2ips.h>

#define FILA_N 64
#define FILA_L 192
static int s_rede_ligada, s_rede_sock = -1, s_rede_porta, s_rede_mandadas, s_rede_perdidas;
static unsigned char s_rede_pc[4];
static char s_fila[FILA_N][FILA_L];
static int s_fila_ini, s_fila_fim;

static void Enfileirar(const char *s)
{
    int prox = (s_fila_fim + 1) % FILA_N;
    if (prox == s_fila_ini) { /* cheia: a mais nova se perde (a rede nunca segura o jogo) */
        s_rede_perdidas++;
        return;
    }
    strncpy(s_fila[s_fila_fim], s, FILA_L - 1);
    s_fila[s_fila_fim][FILA_L - 1] = 0;
    s_fila_fim = prox;
}

int Telem_RedeArg(int argc, char **argv)
{
    for (int i = 1; i < argc; i++) {
        const char *a = argv[i];
        int v[5];
        if (!a || strncmp(a, "PRDS=", 5) != 0) continue;
        if (sscanf(a + 5, "%d.%d.%d.%d:%d", &v[0], &v[1], &v[2], &v[3], &v[4]) != 5) return 0;
        for (int k = 0; k < 4; k++) s_rede_pc[k] = (unsigned char)v[k];
        s_rede_porta = v[4];
        RedeCfg c;
        Rede_CfgPadrao(&c); /* o DHCP; o endereço do PC só para o envio, nunca escrito no registro */
        memcpy(c.servidor, s_rede_pc, 4);
        c.porta = s_rede_porta;
        Rede_Ligar(&c);
        s_rede_ligada = 1;
        if (s_log) s_log("PRDS:REDE ligando a rede para mandar a telemetria ao PC (aberto pela Central PRDS)");
        return 1;
    }
    return 0;
}

void Telem_RedeQuadro(void)
{
    if (!s_rede_ligada || Rede_Estado() != REDE_PRONTA) return;
    if (s_rede_sock < 0) {
        s_rede_sock = socket(AF_INET, SOCK_DGRAM, IPPROTO_UDP);
        if (s_rede_sock < 0) {
            s_rede_ligada = 0;
            return;
        }
        if (s_log) s_log("PRDS:REDE pronta: as linhas PRDS vao tambem ao PC (UDP)");
    }
    struct sockaddr_in a;
    memset(&a, 0, sizeof a);
    a.sin_family = AF_INET;
    a.sin_port = htons((unsigned short)s_rede_porta);
    memcpy(&a.sin_addr, s_rede_pc, 4);
    /* no máximo 8 linhas por quadro: cada sendto é uma RPC ao IOP */
    for (int k = 0; k < 8 && s_fila_ini != s_fila_fim; k++) {
        const char *l = s_fila[s_fila_ini];
        if (sendto(s_rede_sock, l, strlen(l), 0, (struct sockaddr *)&a, sizeof a) > 0) s_rede_mandadas++;
        s_fila_ini = (s_fila_ini + 1) % FILA_N;
    }
}
#endif

static void Linha(const char *s)
{
    if (s_log) s_log(s);
#ifdef PS2_REDE
    if (s_rede_ligada) Enfileirar(s);
#endif
}

/* PRDS10 (04/12): o agente do jogo (prds_agente.h) manda as linhas dele pelo mesmo caminho da telemetria */
static void AgEnviar(const char *linha, int critica, void *ctx)
{
    (void)critica;
    (void)ctx;
    Linha(linha);
}

static uint32_t AgRelogio(void) { return cpu_ticks(); }

void Telem_Iniciar(TelemLog log)
{
    s_log = log;
    PrdsAg_Iniciar(AgEnviar, 0, AgRelogio, TICKS_MS);
    s_sala[0] = 0;
    s_tem_antes = 0;
    s_ultimo_lento = -LENTO_INTERVALO;
    s_caido = 0;
    s_preso = 0;
    s_pedindo = 0;
    s_ticks_antes = 0;
    /* ES11 (29/11): a versão do código (o commit e a data, do Makefile) no começo do relatório */
    if (s_log && JOGO_VERSAO[0]) {
        char l[96];
        snprintf(l, sizeof l, "PRDS:VERSAO %s", JOGO_VERSAO);
        s_log(l);
    }
}

void Telem_Quadro(const TelemQuadro *q)
{
    char l[192];
    const char *sala = Nome(q->sala);
    float ms = 0.0f;
    if (s_tem_antes) ms = (float)(q->ticks - s_ticks_antes) / (float)TICKS_MS;
    if (s_tem_antes) PrdsAg_Quadro((uint32_t)q->quadro, ms); /* PRDS10: o resumo do agente (PRDS:AG, a cada 60 quadros) */

    /* a troca de sala (e, nela, o salto não conta: a porta leva o jogador para outro lugar) */
    int trocou = s_tem_antes && strcmp(s_sala, sala) != 0;
    if (trocou) {
        /* ES15: carga= é o quadro da troca, que leva a carga da sala nova */
        snprintf(l, sizeof l, "PRDS:EVT q=%d tipo=sala sala=%s x=%.2f y=%.2f z=%.2f de=%s para=%s carga=%.1f", q->quadro, sala, (double)q->x,
                 (double)q->y, (double)q->z, s_sala, sala, (double)ms);
        Linha(l);
    }
    if (s_tem_antes && !trocou) {
        float dx = q->x - s_ax, dy = q->y - s_ay, dz = q->z - s_az;
        if (dx * dx + dy * dy + dz * dz > SALTO_M * SALTO_M) {
            snprintf(l, sizeof l, "PRDS:EVT q=%d tipo=salto sala=%s x=%.2f y=%.2f z=%.2f de_x=%.2f de_y=%.2f de_z=%.2f", q->quadro, sala,
                     (double)q->x, (double)q->y, (double)q->z, (double)s_ax, (double)s_ay, (double)s_az);
            Linha(l);
        }
    }
    if (s_tem_antes && ms > LENTO_MS && q->quadro - s_ultimo_lento >= LENTO_INTERVALO) {
        s_ultimo_lento = q->quadro;
        snprintf(l, sizeof l, "PRDS:EVT q=%d tipo=lento sala=%s x=%.2f y=%.2f z=%.2f ms=%.1f", q->quadro, sala, (double)q->x, (double)q->y,
                 (double)q->z, (double)ms);
        Linha(l);
    }
    /* a queda pelo piso: uma vez, até os pés voltarem para perto do chão */
    if (q->tem_chao) {
        if (!s_caido && q->y < q->chao_y - QUEDA_M) {
            s_caido = 1;
            snprintf(l, sizeof l, "PRDS:EVT q=%d tipo=queda sala=%s x=%.2f y=%.2f z=%.2f chao=%.2f", q->quadro, sala, (double)q->x,
                     (double)q->y, (double)q->z, (double)q->chao_y);
            Linha(l);
        } else if (s_caido && q->y >= q->chao_y - 0.5f) {
            s_caido = 0;
        }
    }
    /* preso: pedindo para andar e sem sair do lugar; uma vez, até andar de novo */
    if (q->quer_andar) {
        if (!s_pedindo) {
            s_pedindo = 1;
            s_px = q->x;
            s_pz = q->z;
            s_preso = 0;
        } else {
            float dx = q->x - s_px, dz = q->z - s_pz;
            int andou = dx * dx + dz * dz > PRESO_M * PRESO_M;
            if (andou) {
                s_pedindo = 1;
                s_px = q->x;
                s_pz = q->z;
                s_preso = 0;
            }
            s_pedindo++;
            if (!andou && !s_preso && s_pedindo > PRESO_QUADROS) {
                s_preso = 1;
                snprintf(l, sizeof l, "PRDS:EVT q=%d tipo=preso sala=%s x=%.2f y=%.2f z=%.2f segundos=%.1f", q->quadro, sala, (double)q->x,
                         (double)q->y, (double)q->z, (double)((float)s_pedindo / 60.0f));
                Linha(l);
            }
        }
    } else {
        s_pedindo = 0;
        s_preso = 0;
    }
    if (q->quadro % POS_CADA == 0) {
        snprintf(l, sizeof l, "PRDS:POS q=%d sala=%s x=%.2f y=%.2f z=%.2f cam=%.0f chao=%d ms=%.1f", q->quadro, sala, (double)q->x,
                 (double)q->y, (double)q->z, (double)(q->cam * 57.29578f), q->no_chao, (double)ms);
        Linha(l);
    }

    strncpy(s_sala, sala, sizeof s_sala - 1);
    s_sala[sizeof s_sala - 1] = 0;
    s_ax = q->x;
    s_ay = q->y;
    s_az = q->z;
    s_ticks_antes = q->ticks;
    s_tem_antes = 1;
}

/* ------------------------------------------------------------------ o autoteste */

static int s_t_pos, s_t_sala, s_t_lento, s_t_queda, s_t_preso, s_t_salto;

static void ContarTeste(const char *l)
{
    if (strncmp(l, "PRDS:POS ", 9) == 0) s_t_pos++;
    if (strstr(l, "tipo=sala ")) s_t_sala++;
    if (strstr(l, "tipo=lento ")) s_t_lento++;
    if (strstr(l, "tipo=queda ")) s_t_queda++;
    if (strstr(l, "tipo=preso ")) s_t_preso++;
    if (strstr(l, "tipo=salto ")) s_t_salto++;
}

int Telem_Teste(char *msg, int max)
{
    /* 600 quadros a 60 fps: anda em x (0..119), troca de sala no 120, fica preso de 200 a 400 (pedindo para andar sem sair
     * do lugar), tem um quadro de 40 ms no 450 e outro no 455 (só um "lento" conta: meio segundo entre eles), cai pelo
     * piso no 500 (2 m abaixo do chão) e salta 5 m no 550 */
    s_t_pos = s_t_sala = s_t_lento = s_t_queda = s_t_preso = s_t_salto = 0;
    TelemLog antes = s_log;
    Telem_Iniciar(ContarTeste);
    u32 t = 1000u;
    float x = 0.0f, y = 0.0f;
    for (int q = 0; q < 600; q++) {
        TelemQuadro f;
        memset(&f, 0, sizeof f);
        t += (q == 450 || q == 455) ? 40u * TICKS_MS : 16u * TICKS_MS;
        if (q < 120) x += 0.05f;
        if (q == 550) x += 5.0f;
        y = q >= 500 && q < 520 ? -2.0f : 0.0f;
        f.ticks = t;
        f.quadro = q;
        f.sala = q < 120 ? "rua" : "beco";
        f.x = x;
        f.y = y;
        f.z = 1.0f;
        f.no_chao = 1;
        f.tem_chao = 1;
        f.chao_y = 0.0f;
        f.quer_andar = q < 120 || (q >= 200 && q < 400);
        Telem_Quadro(&f);
    }
    Telem_Iniciar(antes);
    int ok = s_t_pos == 100 && s_t_sala == 1 && s_t_lento == 1 && s_t_queda == 1 && s_t_preso == 1 && s_t_salto == 1;
    snprintf(msg, (size_t)max, "600 quadros simulados: %d POS (100), sala %d (1), lento %d (1), queda %d (1), preso %d (1), salto %d (1)", s_t_pos,
             s_t_sala, s_t_lento, s_t_queda, s_t_preso, s_t_salto);
    return ok;
}
