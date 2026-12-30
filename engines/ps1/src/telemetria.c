/* ES5 (29/11/2026): a telemetria do jogo no PS1 (ver telemetria.h), a mesma conta do telemetria.c do PS2 em inteiros. */
#include "telemetria.h"

#include <stdio.h>
#include <string.h>

#define POS_CADA 6           /* a posição 10 vezes por segundo (a 60 quadros) */
#define LENTO_INTERVALO 30   /* no máximo um "lento" a cada meio segundo */
#define QUEDA_MM 1500
#define PRESO_QUADROS 90     /* 1,5 s pedindo para andar */
#define PRESO_MM 100
#define SALTO_MM 3000

static TelemLog s_log;
static char s_sala[32];
static int32_t s_tem_antes, s_ultimo_lento, s_caido, s_preso, s_pedindo;
static int32_t s_ax, s_ay, s_az, s_px, s_pz; /* o quadro de antes; onde começou o pedido de andar */

static const char *Nome(const char *s)
{
    return s && *s ? s : "-";
}

/* mm -> "m.cc" (o sinal à parte: -0,50 m não pode virar 0.50) */
static void Metros(char *b, int n, int32_t mm)
{
    int32_t a = mm < 0 ? -mm : mm;
    snprintf(b, (size_t)n, "%s%d.%02d", mm < 0 ? "-" : "", (int)(a / 1000), (int)((a % 1000) / 10));
}

/* " sala=<sala> x=.. y=.. z=.." em b */
static void Lugar(char *b, int n, const char *sala, int32_t x, int32_t y, int32_t z)
{
    char sx[16], sy[16], sz[16];
    Metros(sx, (int)sizeof sx, x);
    Metros(sy, (int)sizeof sy, y);
    Metros(sz, (int)sizeof sz, z);
    snprintf(b, (size_t)n, "sala=%s x=%s y=%s z=%s", sala, sx, sy, sz);
}

static int32_t Quad(int32_t v) { return v * v; }

static void Linha(const char *s)
{
    if (s_log) s_log(s);
}

void Telem_Iniciar(TelemLog log)
{
    s_log = log;
    s_sala[0] = 0;
    s_tem_antes = 0;
    s_ultimo_lento = -LENTO_INTERVALO;
    s_caido = 0;
    s_preso = 0;
    s_pedindo = 0;
}

void Telem_Quadro(const TelemQuadro *q)
{
    char l[192], lugar[96], m1[16], m2[16], m3[16];
    const char *sala = Nome(q->sala);
    Lugar(lugar, (int)sizeof lugar, sala, q->x, q->y, q->z);

    /* a troca de sala (e, nela, o salto não conta: a porta leva o jogador para outro lugar) */
    int trocou = s_tem_antes && strcmp(s_sala, sala) != 0;
    if (trocou) {
        snprintf(l, sizeof l, "PRDS:EVT q=%d tipo=sala %s de=%s para=%s", (int)q->quadro, lugar, s_sala, sala);
        Linha(l);
    }
    /* (as distâncias em cm ao quadrado: em mm, 3 m ao quadrado já passa do int32 com folga pequena) */
    if (s_tem_antes && !trocou &&
        Quad((q->x - s_ax) / 10) + Quad((q->y - s_ay) / 10) + Quad((q->z - s_az) / 10) > Quad(SALTO_MM / 10)) {
        Metros(m1, (int)sizeof m1, s_ax);
        Metros(m2, (int)sizeof m2, s_ay);
        Metros(m3, (int)sizeof m3, s_az);
        snprintf(l, sizeof l, "PRDS:EVT q=%d tipo=salto %s de_x=%s de_y=%s de_z=%s", (int)q->quadro, lugar, m1, m2, m3);
        Linha(l);
    }
    if (s_tem_antes && q->ms10 > q->lento_ms10 && q->quadro - s_ultimo_lento >= LENTO_INTERVALO) {
        s_ultimo_lento = q->quadro;
        snprintf(l, sizeof l, "PRDS:EVT q=%d tipo=lento %s ms=%d.%d", (int)q->quadro, lugar, (int)(q->ms10 / 10), (int)(q->ms10 % 10));
        Linha(l);
    }
    /* a queda pelo piso: uma vez, até os pés voltarem para perto do chão */
    if (q->tem_chao) {
        if (!s_caido && q->y < q->chao_y - QUEDA_MM) {
            s_caido = 1;
            Metros(m1, (int)sizeof m1, q->chao_y);
            snprintf(l, sizeof l, "PRDS:EVT q=%d tipo=queda %s chao=%s", (int)q->quadro, lugar, m1);
            Linha(l);
        } else if (s_caido && q->y >= q->chao_y - 500) {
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
            int andou = Quad(q->x - s_px) + Quad(q->z - s_pz) > Quad(PRESO_MM);
            if (andou) {
                s_pedindo = 1;
                s_px = q->x;
                s_pz = q->z;
                s_preso = 0;
            }
            s_pedindo++;
            if (!andou && !s_preso && s_pedindo > PRESO_QUADROS) {
                s_preso = 1;
                snprintf(l, sizeof l, "PRDS:EVT q=%d tipo=preso %s segundos=%d.%d", (int)q->quadro, lugar, (int)(s_pedindo / 60),
                         (int)((s_pedindo % 60) / 6));
                Linha(l);
            }
        }
    } else {
        s_pedindo = 0;
        s_preso = 0;
    }
    if (q->quadro % POS_CADA == 0) {
        snprintf(l, sizeof l, "PRDS:POS q=%d %s cam=%d chao=%d ms=%d.%d", (int)q->quadro, lugar, (int)q->cam, (int)q->no_chao,
                 (int)(q->ms10 / 10), (int)(q->ms10 % 10));
        Linha(l);
    }

    strncpy(s_sala, sala, sizeof s_sala - 1);
    s_sala[sizeof s_sala - 1] = 0;
    s_ax = q->x;
    s_ay = q->y;
    s_az = q->z;
    s_tem_antes = 1;
}

/* ------------------------------------------------------------------ o autoteste */

static int s_t_pos, s_t_sala, s_t_lento, s_t_queda, s_t_preso, s_t_salto, s_t_neg;

static void ContarTeste(const char *l)
{
    if (strncmp(l, "PRDS:POS ", 9) == 0) s_t_pos++;
    if (strstr(l, "tipo=sala ")) s_t_sala++;
    if (strstr(l, "tipo=lento ")) s_t_lento++;
    if (strstr(l, "tipo=queda ")) s_t_queda++;
    if (strstr(l, "tipo=preso ")) s_t_preso++;
    if (strstr(l, "tipo=salto ")) s_t_salto++;
    if (strstr(l, "tipo=queda ") && strstr(l, " y=-2.00 ")) s_t_neg++; /* o sinal do metro */
}

int Telem_Teste(char *msg, int max)
{
    /* 600 quadros a 60 fps, como o do PS2: anda em x (0..119), troca de sala no 120, fica preso de 200 a 400, quadros de
     * 40 ms no 450 e no 455 (um "lento" só), cai 2 m pelo piso no 500 e salta 5 m no 550 */
    s_t_pos = s_t_sala = s_t_lento = s_t_queda = s_t_preso = s_t_salto = s_t_neg = 0;
    TelemLog antes = s_log;
    Telem_Iniciar(ContarTeste);
    int32_t x = 0, y = 0;
    for (int32_t q = 0; q < 600; q++) {
        TelemQuadro f;
        memset(&f, 0, sizeof f);
        f.ms10 = (q == 450 || q == 455) ? 400 : 167;
        f.lento_ms10 = 200;
        if (q < 120) x += 50;
        if (q == 550) x += 5000;
        y = q >= 500 && q < 520 ? -2000 : 0;
        f.quadro = q;
        f.sala = q < 120 ? "rua" : "beco";
        f.x = x;
        f.y = y;
        f.z = 1000;
        f.no_chao = 1;
        f.tem_chao = 1;
        f.chao_y = 0;
        f.quer_andar = q < 120 || (q >= 200 && q < 400);
        Telem_Quadro(&f);
    }
    Telem_Iniciar(antes);
    int ok = s_t_pos == 100 && s_t_sala == 1 && s_t_lento == 1 && s_t_queda == 1 && s_t_preso == 1 && s_t_salto == 1 && s_t_neg == 1;
    snprintf(msg, (size_t)max, "600 quadros simulados: %d POS (100), sala %d (1), lento %d (1), queda %d (1, y negativo %d), preso %d (1), salto %d (1)",
             s_t_pos, s_t_sala, s_t_lento, s_t_queda, s_t_neg, s_t_preso, s_t_salto);
    return ok;
}
