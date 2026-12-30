/*
 * FITA: gravar e repetir uma partida (ideia do playtest do PSoXide; código próprio). Só nos builds de fita:
 *
 * - PS1_RECORD (junto com PS1_HOTRELOAD, o PCDrv): grava, a cada volta do laço do jogo, o controle (os 8 bytes do
 *   PADTYPE) e quantos VSyncs passaram. Começa no primeiro quadro do laço (a tela de início): a abertura não pode
 *   ser pulada nos builds de fita, então a fita sempre parte do mesmo ponto. Ao parar (o Studio escreve "parar" em
 *   FITA.TXT na pasta do PC, ou a fita enche), grava FITA.BIN na pasta do PC com um resumo do estado do jogo no fim.
 * - PS1_REPLAY: lê \FITA.BIN;1 do CD e entrega o controle e os VSyncs gravados, quadro a quadro: a lógica do jogo
 *   (que anda pelos VSyncs) fica igual. No último quadro, confere o resumo do estado (REPLAYTEST) e imprime o custo
 *   de cada quadro (PS1ENGINE:VBL) para o gráfico (tools/verify/vblank_chart.py).
 *
 * Arquivo: "PS1FITA1", u32 quadros, u32 quadro final, u32 resumo do estado; depois 12 bytes por quadro (8 do
 * controle, VSyncs, 3 de folga). Ver docs/GRAVAR_E_REPETIR.md.
 *
 * P2 (30/10), a fita 2: "PS1FITA2" com os mesmos 24 bytes de cabeçalho (o spare = quantos trechos) e trechos de 12
 * bytes: o controle e os VSyncs iguais por N quadros num registro só (N nos bytes 10 e 11, que a fita 1 deixa em zero:
 * 0 vale 1 quadro, então a fita 1 se lê do mesmo jeito). A gravação escreve na pasta do PC aos pedaços de TAPE_RUN_BUF
 * trechos (sem limite de quadros); a repetição com o PCDrv ligado lê do PC aos pedaços (a partida inteira); sem ele, o
 * FITA.BIN do CD inteiro (até TAPE_MAX_FRAMES trechos).
 */
#ifndef TAPE_H
#define TAPE_H

#include <stdint.h>
#include <stdbool.h>
#include <psxpad.h>

#define TAPE_MAGIC "PS1FITA1"
#define TAPE_MAGIC2 "PS1FITA2" /* P2: em trechos */
#define TAPE_MAX_FRAMES 512u /* os trechos da fita lida do CD (6 KB; a partida inteira vem do PC aos pedaços) */
#define TAPE_RUN_BUF 512u     /* P2: os trechos de cada pedaço gravado ou lido do PC (6 KB) */

typedef struct TapeFrame {
    uint8_t pad[8];  /* stat, tipo, botões (2), analógicos (4) */
    uint8_t vblanks; /* VSyncs desde a volta anterior do laço */
    uint8_t spare[3];
} TapeFrame;

typedef struct TapeHeader {
    char magic[8];
    uint32_t frames;
    uint32_t end_frame;
    uint32_t end_hash; /* resumo do estado do jogo no fim da gravação */
    uint32_t spare;
} TapeHeader;

/* 0 = sem fita, 1 = gravando, 2 = repetindo */
int Tape_Mode(void);

/* Começo: na repetição, lê a fita do CD. Devolve os quadros dela (0 = sem fita) */
uint32_t Tape_Init(void);

/*
 * Uma volta do laço: grava (o controle efetivo e os VSyncs) ou repete (devolve o controle da fita e troca *vblanks
 * pelos gravados). Devolve o controle que o jogo usa neste quadro.
 */
const PADTYPE *Tape_Pad(const PADTYPE *effective, uint32_t *vblanks);

/* Quadro atual da fita (voltas do laço desde o começo) */
uint32_t Tape_Frame(void);

/* Gravação: termina e grava FITA.BIN na pasta do PC com o resumo do estado. Bytes gravados ou -1 */
int Tape_Stop(uint32_t state_hash);

/* Repetição: o quadro final e o resumo gravados (para o REPLAYTEST) */
uint32_t Tape_EndFrame(void);
uint32_t Tape_EndHash(void);
uint32_t Tape_Frames(void);
/* P2: 1 = a repetição lê a fita do PC aos pedaços (o PCDrv); 0 = do CD */
uint32_t Tape_FromPc(void);

/* Resumo do estado do jogo (FNV-1a de 32 bits sobre os números que importam) */
uint32_t Tape_Hash(const uint32_t *values, uint32_t count);

/*
 * O modo demonstração (item 58, 4b), em todos os builds: uma fita gravada (o mesmo formato) posta no disco como
 * DEMO.BIN. Com a tela de início parada, o jogo a toca: o controle e os VSyncs de cada quadro vêm dela.
 */
#define DEMO_MAX_FRAMES 3600u /* 60 s a 60 quadros por segundo: 43 KB de RAM */

/* Lê o DEMO.BIN do disco no começo. Devolve os quadros dele (0 = sem demonstração). */
uint32_t Demo_Load(void);
/* Começa a tocar do quadro 0. */
void Demo_Begin(void);
/* O controle do próximo quadro (e troca *vblanks pelos gravados); NULL = a fita acabou. */
const PADTYPE *Demo_Pad(uint32_t *vblanks);
/* Quadros já tocados, o quadro final e o resumo do estado gravados (o DEMOTEST compara). */
uint32_t Demo_Frame(void);
uint32_t Demo_EndFrame(void);
uint32_t Demo_EndHash(void);

#endif
