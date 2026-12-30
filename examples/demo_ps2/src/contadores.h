/*
 * Os contadores de desempenho do EE (o F1 da fila do megaprompt, 10/11; docs/FILA_MEGAPROMPT_2026-11-10.md): o R5900 tem
 * dois contadores no COP0 (registrador 25): o PCR0 e o PCR1, e o PCCR que diz o que cada um conta e em que modos.
 * Instruções: mtps/mfps (o PCCR), mtpc/mfpc 0 e 1 (os contadores).
 *
 * O PCCR (a ordem dos campos do PCSX2, pcsx2/R5900.h): bit 1 EXL0, 2 K0, 3 S0, 4 U0, bits 5..9 o EVENT0; bit 11 EXL1,
 * 12 K1, 13 S1, 14 U1, bits 15..19 o EVENT1; bit 31 o CTE (liga os dois). Os eventos (o PCSX2, pcsx2/COP0.cpp, "PCR0 /
 * PCR1"): 1 ciclos do processador; 2 instrução simples / dupla emitida; 3 desvio emitido / desvio mal previsto; 4 erro
 * do BTAC / erro da TLB; 5 erro da ITLB / da DTLB; 6 erro de cache (dados / instrução, como o PCSX2 escreve; o manual do
 * EE põe o de instrução no PCR0 e o de dados no PCR1: a confirmar no console, docs/DIVIDAS_TECNICAS.md); 12 instrução
 * completada; 13 a mesma fora do delay slot; 14 do COP2 / do COP1 completada; 15 load / store completado; 16 nada.
 *
 * Nos emuladores: o PCSX2 conta só os eventos 1, 2, 3, 12, 13, 14 e 15 (as perdas de cache e de TLB ficam em 0); o Play!
 * pode não contar nada. O CONTADORESTEST diz o que o aparelho contou.
 *
 * Cuidado: um contador que passa de 2^31 gera a exceção de contador. Por isso só se conta dentro de uma janela curta (o
 * Cont_Comecar zera e liga; o Cont_Parar desliga e lê): a lógica de um quadro, antes do desenho. Os ciclos de 7,28 s enchem um contador.
 */
#ifndef PS2_CONTADORES_H
#define PS2_CONTADORES_H

#include <tamtypes.h>

enum {
    CONT_NADA = 0, CONT_CICLOS = 1, CONT_EMITIDA = 2, CONT_DESVIO = 3, CONT_BTAC_TLB = 4, CONT_ITLB_DTLB = 5,
    CONT_CACHE = 6, CONT_COMPLETADA = 12, CONT_COMPLETADA_SEM_BDS = 13, CONT_COP = 14, CONT_LOAD_STORE = 15, CONT_PARADO = 16,
};

/* o PCCR com os dois eventos, contando em todos os modos (usuário, supervisor, kernel e exceção) e o CTE ligado */
u32 Cont_Pccr(int evento0, int evento1);
/* zera os dois contadores e liga com os eventos dados */
void Cont_Comecar(int evento0, int evento1);
/* desliga (o CTE em 0) e lê os dois */
void Cont_Parar(u32 *pcr0, u32 *pcr1);
/* o que o PCCR tem agora (mfps) */
u32 Cont_LerPccr(void);
/* o último quadro medido (os ciclos da lógica do EE e as perdas de cache do evento 6), para o ps2.contadores() e o registro */
void Cont_Guardar(u32 ciclos, u32 cache);
void Cont_Ultimo(u32 *ciclos, u32 *cache);

/*
 * FR5 (21/11/2026, a pesquisa do kit da Sony, item 6, proposta 3): o rodízio. Cada quadro conta um par diferente, na
 * ordem: 0 os ciclos (PCR0) e as instruções completadas (PCR1); 1 os desvios emitidos e os mal previstos (o evento 3 nos
 * dois); 2 os loads e os stores completados (o evento 15 nos dois); 3 as perdas de cache (o evento 6 nos dois: um é o
 * de dados e o outro o de instrução, a DT-456). A cada 60 quadros de cada par (240 quadros) saem as médias. O
 * Cont_Guardar segue com os ciclos do par 0 e o cache do PCR1 do par 3, como antes.
 */
#define CONT_PARES 4
void Cont_RodizioComecar(void);
void Cont_RodizioParar(void);
/* as médias da última volta completa: [par][0] o PCR0 e [par][1] o PCR1 por quadro; devolve 1 se já houve uma volta */
int Cont_Medias(u32 media[CONT_PARES][2]);

/* CONTADORESTEST: o PCCR montado bit a bit; no aparelho, um laço conhecido com os ciclos (PCR0) comparados ao relógio
 * do EE (o Count do COP0, que também anda a cada ciclo) e as instruções completadas (PCR1) contra as do laço. Devolve 1
 * certo, 2 SKIP (o aparelho não conta: os dois em 0), 0 errado. */
int Cont_Teste(char *msg, int max);

#endif
