#include "fps.h"

#include <stdio.h>
#include <string.h>

#define TICKS_POR_SEGUNDO 294912000u /* o relógio do EE (cpu_ticks) */
#define TICKS_POR_US 295u

typedef struct {
    u32 antes;          /* o relógio na volta de antes (0 = ainda não) */
    u32 acumulado;      /* os ticks do segundo que está aberto */
    int quadros;        /* as voltas do segundo aberto */
    u32 pior;           /* a maior volta do segundo aberto, em ticks */
    int fps, pior_us;   /* o último segundo fechado */
    int ultimo_us;      /* a última volta */
    int fechou;         /* já fechou um segundo */
} Medida;

static Medida s_m;
#ifdef PS2_FPS
static int s_mostrar = 1;
#else
static int s_mostrar;
#endif

static int Passo(Medida *m, u32 agora)
{
    if (!m->antes) {
        m->antes = agora ? agora : 1u;
        return 0;
    }
    u32 d = agora - m->antes; /* o relógio de 32 bits dá a volta a cada 14,5 s: a subtração sem sinal continua certa */
    m->antes = agora;
    m->ultimo_us = (int)(d / TICKS_POR_US);
    m->acumulado += d;
    m->quadros++;
    if (d > m->pior) m->pior = d;
    if (m->acumulado < TICKS_POR_SEGUNDO) return 0;
    /* fecha o segundo: as voltas dele (o que passou do segundo vai para o próximo, sem perder tempo) */
    m->fps = m->quadros;
    m->pior_us = (int)(m->pior / TICKS_POR_US);
    m->acumulado -= TICKS_POR_SEGUNDO;
    m->quadros = 0;
    m->pior = 0;
    m->fechou = 1;
    return 1;
}

int Fps_Quadro(u32 ticks_agora) { return Passo(&s_m, ticks_agora); }

void Fps_Medida(int *fps, int *pior_us, int *ultimo_us)
{
    if (fps) *fps = s_m.fechou ? s_m.fps : 0;
    if (pior_us) *pior_us = s_m.fechou ? s_m.pior_us : 0;
    if (ultimo_us) *ultimo_us = s_m.ultimo_us;
}

int Fps_Texto(char *t, int max, int *r, int *g, int *b)
{
    if (!s_m.fechou) return 0;
    snprintf(t, (size_t)max, "FPS %d  %d ms", s_m.fps, (s_m.pior_us + 500) / 1000);
    if (s_m.fps >= 58) *r = 60, *g = 128, *b = 60;
    else if (s_m.fps >= 45) *r = 128, *g = 120, *b = 40;
    else *r = 128, *g = 40, *b = 40;
    return 1;
}

#define MED_QUADROS 30
static u32 s_med_quadro[MED_PARTES], s_med_soma[MED_PARTES];
static int s_med_us[MED_PARTES], s_med_n, s_med_mostrar;

void Fps_Medir(int parte, u32 ticks) { s_med_quadro[parte] += ticks; }

/* a conta sem sinal: o desenho pode passar por "negativo" antes do Fps_Medir dele, e no fim do quadro volta ao certo */
void Fps_MedirDentro(int parte, int dentro_de, u32 ticks)
{
    s_med_quadro[parte] += ticks;
    s_med_quadro[dentro_de] -= ticks;
}

int Fps_MedidorQuadro(void)
{
    for (int i = 0; i < MED_PARTES; i++) {
        s_med_soma[i] += s_med_quadro[i];
        s_med_quadro[i] = 0;
    }
    if (++s_med_n < MED_QUADROS) return 0;
    for (int i = 0; i < MED_PARTES; i++) {
        s_med_us[i] = (int)(s_med_soma[i] / (TICKS_POR_US * MED_QUADROS));
        s_med_soma[i] = 0;
    }
    s_med_n = 0;
    return 1;
}

void Fps_MedidorMedias(int us[MED_PARTES]) { memcpy(us, s_med_us, sizeof s_med_us); }

int Fps_MedidorTexto(char *t, int max)
{
    const int *u = s_med_us;
    /* em décimos de ms: "DES 4.1 SKIN 1.2 IA 0.3 LUA 0.8 SOM 0.1" */
    snprintf(t, (size_t)max, "DES %d.%d SKIN %d.%d IA %d.%d LUA %d.%d SOM %d.%d", u[0] / 1000, u[0] / 100 % 10, u[1] / 1000, u[1] / 100 % 10,
             u[2] / 1000, u[2] / 100 % 10, u[3] / 1000, u[3] / 100 % 10, u[4] / 1000, u[4] / 100 % 10);
    return 1;
}

void Fps_MedidorMostrar(int ligar) { s_med_mostrar = ligar ? 1 : 0; }
int Fps_MedidorMostrando(void) { return s_med_mostrar; }

void Fps_Mostrar(int ligar) { s_mostrar = ligar ? 1 : 0; }
int Fps_Mostrando(void) { return s_mostrar; }

int Fps_Teste(char *msg, int max)
{
    /* 60 voltas de 1/60 s fecham o 1º segundo com 60 quadros; depois 58 voltas de 1/60 s e uma de 40 ms (um quadro
     * perdido) fecham o 2º com 59 quadros e o pior de 40 ms; o relógio dando a volta no meio não muda a conta */
    Medida m;
    memset(&m, 0, sizeof m);
    u32 t = 0xFFFFFFFFu - 20u * (TICKS_POR_SEGUNDO / 60u);
    Passo(&m, t);
    int fechou1 = 0;
    for (int i = 0; i < 60; i++) fechou1 |= Passo(&m, t += TICKS_POR_SEGUNDO / 60u);
    int fps1 = m.fps, pior1 = m.pior_us;
    int fechou2 = 0;
    for (int i = 0; i < 58 && !fechou2; i++) fechou2 |= Passo(&m, t += TICKS_POR_SEGUNDO / 60u);
    fechou2 |= Passo(&m, t += TICKS_POR_SEGUNDO / 25u);
    int fps2 = m.fps, pior2 = m.pior_us, ultimo = m.ultimo_us;
    int ok = fechou1 && fps1 == 60 && pior1 >= 16600 && pior1 <= 16700 && fechou2 && fps2 == 59 && pior2 >= 39900 && pior2 <= 40100 &&
             ultimo >= 39900 && ultimo <= 40100;
    snprintf(msg, (size_t)max, "1o segundo %d quadros (pior %d us); 2o com um quadro perdido: %d quadros (pior %d us); o relogio deu a volta no meio",
             fps1, pior1, fps2, pior2);
    return ok;
}
