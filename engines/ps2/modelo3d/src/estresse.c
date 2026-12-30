#include "estresse.h"
#include "som.h"
#include "cartao.h"
#include "disco.h"
#include "controle.h"

#include <stdio.h>
#include <kernel.h>
#include <timer.h>
#include <graph.h>
#include <libpad.h>

#define TICKS_POR_US 295u /* 294,912 MHz */

typedef struct {
    int vezes, acima, pior_us;
} Medida;

static void Medir(Medida *m, u32 t0)
{
    int us = (int)((cpu_ticks() - t0) / TICKS_POR_US);
    m->vezes++;
    if (us > 500) m->acima++;
    if (us > m->pior_us) m->pior_us = us;
}

int Estresse_Sif(int no_disco, char *msg, int max)
{
    Medida som = { 0, 0, 0 }, pad = { 0, 0, 0 }, cartao = { 0, 0, 0 }, disco = { 0, 0, 0 };
    static unsigned char setor[2048] __attribute__((aligned(64)));
    for (int f = 0; f < 60; f++) {
        graph_wait_vsync();
        if (g_SonsCount > 0)
            for (int c = 0; c < 4; c++) { /* 4 sons por quadro: os canais do audsrv vão sendo trocados */
                u32 t0 = cpu_ticks();
                Som_Tocar((f * 4 + c) % g_SonsCount, 10);
                Medir(&som, t0);
            }
        {
            /* o controle com a vibração ligada (o motor grande mudando de força: um padSetActDirect por quadro) */
            Controle_Vibrar(1, 60 + (f % 4) * 40, 1);
            ControleEstado e;
            u32 t0 = cpu_ticks();
            Controle_Passo(&e);
            Medir(&pad, t0);
        }
        if (f % 15 == 0) {
            u32 t0 = cpu_ticks();
            Cartao_Livre();
            Medir(&cartao, t0);
        }
        if (no_disco) {
            u32 t0 = cpu_ticks();
            Disco_LerParte("ASSETS/PACOTE.BIN", 0, setor, 2048);
            Medir(&disco, t0);
        }
    }
    int pior = som.pior_us;
    if (pad.pior_us > pior) pior = pad.pior_us;
    if (cartao.pior_us > pior) pior = cartao.pior_us;
    if (disco.pior_us > pior) pior = disco.pior_us;
    snprintf(msg, (size_t)max, "60 quadros: som %d pedidos (%d acima de 0,5 ms, pior %d us), controle com vibracao %d (%d, %d us), cartao %d (%d, %d us), disco %d (%d, %d us)",
             som.vezes, som.acima, som.pior_us, pad.vezes, pad.acima, pad.pior_us, cartao.vezes, cartao.acima, cartao.pior_us, disco.vezes, disco.acima,
             disco.pior_us);
    return pior < 100000 && pad.vezes == 60 && cartao.vezes == 4;
}
