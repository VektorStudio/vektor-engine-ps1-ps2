#include "ritmo.h"

#include <kernel.h>
#include <stdio.h>
#include <string.h>

void Ritmo_Zerar(Ritmo *r)
{
    memset(r, 0, sizeof *r);
    r->modo = RITMO_60;
}

int Ritmo_Registrar(Ritmo *r, u32 trabalho_us)
{
    r->ultimo_us = trabalho_us;
    r->soma_us += trabalho_us;
    if (trabalho_us > r->pior_us) r->pior_us = trabalho_us;
    if (trabalho_us > RITMO_ORCAMENTO_US) r->estouros++;
    /* cai para 30 assim que o limite da janela é atingido, sem esperar ela fechar */
    if (r->modo == RITMO_60 && r->estouros >= RITMO_ESTOUROS) {
        r->modo = RITMO_30;
        r->limpas = 0;
        r->trocas++;
    }
    if (++r->quadros < RITMO_JANELA) return r->modo;
    r->jan_media_us = r->soma_us / r->quadros;
    r->jan_pior_us = r->pior_us;
    r->jan_estouros = r->estouros;
    if (r->modo == RITMO_30) {
        if (r->estouros == 0) {
            if (++r->limpas >= RITMO_LIMPAS) {
                r->modo = RITMO_60;
                r->trocas++;
            }
        } else
            r->limpas = 0;
    }
    r->quadros = r->estouros = 0;
    r->soma_us = r->pior_us = 0;
    return r->modo;
}

/* ------------------------------------------------------------------ o contador de VSyncs */

static volatile u32 s_vsyncs;
static int s_vsync_ligado;

static s32 Vblank(s32 causa)
{
    (void)causa;
    s_vsyncs++;
    ExitHandler();
    return 0;
}

int Ritmo_IniciarVsync(void)
{
    if (s_vsync_ligado) return 1;
    if (AddIntcHandler(INTC_VBLANK_S, Vblank, -1) < 0) return 0;
    EnableIntc(INTC_VBLANK_S);
    s_vsync_ligado = 1;
    return 1;
}

u32 Ritmo_Vsyncs(void) { return s_vsyncs; }

void Ritmo_EsperarVsync(u32 alvo)
{
    /* o contador anda no começo de cada VSync (o mesmo momento em que o graph_wait_vsync volta) */
    while ((s32)(s_vsyncs - alvo) < 0) {
    }
}

/* ------------------------------------------------------------------ RITMOTEST */

int Ritmo_Teste(char *msg, int max)
{
    Ritmo r;
    Ritmo_Zerar(&r);
    int erros = 0;
    /* 1) uma janela inteira de 10 ms: fica em 60 */
    for (int i = 0; i < 60; i++) erros += Ritmo_Registrar(&r, 10000) != RITMO_60;
    int media1 = (int)r.jan_media_us;
    /* 2) 7 quadros de 14 ms não derrubam; o 8º derruba (no meio da janela) */
    int caiu_em = -1;
    for (int i = 0; i < 20; i++) {
        int m = Ritmo_Registrar(&r, i < 8 ? 14000 : 10000);
        if (m == RITMO_30 && caiu_em < 0) caiu_em = i + 1;
    }
    /* fecha a janela suja (40 quadros já contados nela: faltam 40) */
    for (int i = 0; i < 40; i++) Ritmo_Registrar(&r, 10000);
    int sujas = (int)r.jan_estouros;
    /* 3) 2 janelas limpas: continua em 30 */
    for (int i = 0; i < 120; i++) Ritmo_Registrar(&r, 10000);
    int depois_duas = r.modo;
    /* 4) uma janela com 1 estouro zera as limpas; depois 2 limpas ainda não voltam */
    for (int i = 0; i < 60; i++) Ritmo_Registrar(&r, i == 30 ? 13001 : 10000);
    for (int i = 0; i < 120; i++) Ritmo_Registrar(&r, 10000);
    int depois_suja = r.modo;
    /* 5) a 3ª limpa volta a 60, exatamente no último quadro dela */
    int voltou_em = -1;
    for (int i = 0; i < 60; i++)
        if (Ritmo_Registrar(&r, 13000) == RITMO_60 && voltou_em < 0) voltou_em = i + 1; /* 13 ms em ponto não é estouro */
    int ok = erros == 0 && media1 == 10000 && caiu_em == 8 && sujas == 8 && depois_duas == RITMO_30 && depois_suja == RITMO_30 &&
             voltou_em == 60 && r.trocas == 2;
    snprintf(msg, (size_t)max,
             "janela de 10 ms em 60 (media %d us); 8 quadros de 14 ms: caiu no %do; 2 janelas limpas: modo %d; janela com 1 estouro "
             "zera: modo %d; a 3a limpa volta a 60 no quadro %d dela; %u trocas",
             media1, caiu_em, depois_duas == RITMO_30 ? 30 : 60, depois_suja == RITMO_30 ? 30 : 60, voltou_em, (unsigned)r.trocas);
    return ok;
}
