/*
 * A tela de crash na TV (item 10 da fila do documento mestre, 8.8). Quando a CPU do EE dá uma exceção de erro (TLB,
 * endereço, barramento, instrução reservada, overflow, trap, break), o tratador de nível 1 da libeedebug do ps2sdk
 * (AFL-2.0, com os 32 registradores de 128 bits salvos) chama o Crash_Mostrar, que:
 *   1. para todos os canais de DMA (o STR de cada CHCR), reseta a VIF1, a VU1 (o FBRST da COP2) e o GIF;
 *   2. aponta o GS para a tela (FRAME e DISPFB por registrador) e desenha pelo FIFO do GIF (sem DMA, sem o kernel), com a
 *      fonte de 1 bit embutida (crash_fonte.c): a causa (do Cause), o EPC, o ErrorEPC, o ra, o BadVAddr (e se está
 *      desalinhado a 16), o Status, o D1_TADR e o D2_TADR e os 32 registradores de 128 bits;
 *   3. fica parado (o console precisa ser desligado).
 * A Syscall (8) não é interceptada: é como o jogo chama o kernel. Antes do reset da VU1, o TPC dela (onde parou) é lido
 * pela VU0 (DT-101) e aparece com o nome da entrada do microprograma. Crash_Panico faz o mesmo para um erro achado pelo próprio jogo
 * (o PS2_TriggerSoftwarePanic do documento): o Doutor pode chamar quando Doutor_Panico(1) estiver ligado.
 */
#ifndef PS2_CRASH_H
#define PS2_CRASH_H

#include <tamtypes.h>
#include <draw.h>

/* Guarda a tela onde a crash é desenhada e o zbuffer, e instala os tratadores (não com o ps2gdb: ele tem os dele).
 * Devolve quantas causas ficaram com o tratador. */
int Crash_Iniciar(const framebuffer_t *tela, const zbuffer_t *z);
/* A VU1 na tela de crash (DT-101, pelo VU User's Manual: os registradores da VU1 ficam na memória da VU0 em 0x4000..,
 * o TPC em 0x43A0, lido pela VU0 em modo macro com o VILWR). O VPU-STAT (o registrador de controle 29 da COP2). */
u32 Crash_VpuStat(void);
/* O TPC da VU1 (onde ela parou; só vale com a VU1 e o GIF parados). */
u32 Crash_LerTpcVu1(void);
/* O x de um qword da memória da VU0 lido pela VU0 em modo macro (VILWR; os 16 bits de baixo): 0x000..0x0FF é a memória
 * de verdade, 0x400..0x43F os registradores da VU1. */
u32 Crash_LerVu0(u32 qword);
/* Para a VU1 pelo Force Break se ela estiver rodando: 0 = já estava parada, 1 = parou, -1 = não parou. */
int Crash_PararVu1(void);
/* A função que dá o nome da entrada do microprograma de um TPC (o vu1.c registra; NULL no desenho sem a VU1). */
void Crash_EntradasVu1(const char *(*nome)(u32 tpc, u32 *desl));
/* O nome curto da causa (o ExcCode do registrador Cause). */
const char *Crash_Causa(int codigo);
/* O erro achado pelo jogo: a tela de crash com o motivo, e para. */
void Crash_Panico(const char *motivo) __attribute__((noreturn));

/* DB3 (21/11/2026): a asserção. No build de teste, a condição falsa abre a tela de crash com o arquivo, a linha e a
 * condição; na entrega (PS2_ENTREGA) some sem custo. */
#define CRASH_STR2(x) #x
#define CRASH_STR(x) CRASH_STR2(x)
#ifdef PS2_ENTREGA
#define AFIRMA(c) ((void)0)
#else
#define AFIRMA(c) ((c) ? (void)0 : Crash_Panico("AFIRMA " __FILE__ ":" CRASH_STR(__LINE__) " " #c))
#endif
/* EF4: um aviso de duas linhas no meio da tela que não para o jogo (o disco usa na tampa aberta) */
void Crash_Aviso(const char *linha1, const char *linha2);

/* P39 (13/11/2026): as esperas de DMA do caminho do quadro com prazo. A dma_channel_wait(canal, 0) da ps2sdk espera
 * para sempre; o Esperar_Dma espera até ESPERAR_DMA_LIMITE_US e, se o canal não parar, mostra a tela de crash com o
 * canal, o lugar e o CHCR, MADR, QWC e TADR. Só no caminho do quadro (a carga e os autotestes ficam como estão). */
#define ESPERAR_DMA_LIMITE_US 83416u /* 5 quadros NTSC (5 x 16683 us); o pior visto no percurso fica no PERCURSO_DMA */
/* canal: 0 VIF0, 1 VIF1, 2 GIF, 3 fromIPU, 4 toIPU (os DMA_CHANNEL_* da ps2sdk); onde: o nome do lugar */
void Esperar_Dma(int canal, const char *onde);
/* a espera num CHCR qualquer (o teste usa um de mentira): 0 = parou, -1 = passou do prazo */
int Esperar_DmaEm(volatile const u32 *chcr, u32 limite_us);
/* a maior espera de verdade (em us) desde o último zerar */
u32 Esperar_DmaPiorUs(int zerar);
/* DMAESPERA: um canal preso (de mentira) desiste no prazo e o livre volta; o diagnóstico tem os 4 registradores. */
int Esperar_DmaTeste(char *msg, int max);
/* CRASHTEST: os tratadores instalados nas causas de erro; e a tela de crash de uma exceção de mentira (endereço
 * desalinhado) desenhada na tela de trás e lida de volta (as letras acesas), sem parar o jogo. 1 = OK. */
int Crash_Teste(const framebuffer_t *tela, const zbuffer_t *z, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int), char *msg, int max);

#endif
